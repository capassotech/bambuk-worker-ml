using BambukWorkerML.Domain.Dtos.MercadoLibre.Facturas;
using BambukWorkerML.Domain.Dtos.MercadoLibre.Pedidos;
using BambukWorkerML.Domain.Dtos.MercadoLibre.Ventas;
using BambukWorkerML.Domain.Dtos.PaljetErp;
using BambukWorkerML.Domain.Dtos.Productos;
using BambukWorkerML.Interfaces;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace BambukWorkerML.Infrastructure.Facturas;

public class GenerarFacturaMLService(
    ISqlConnectionFactory connectionFactory,
    IAndretichService andretichService,
    IMercadoLibreVentasService ventasService,
    IConfiguration configuration,
    ILogger<GenerarFacturaMLService> logger)
{
    public async Task<GenerarFacturaMLResultado> GenerarAsync(
        long ventaMeliId,
        int idCuenta,
        int idUsuario,
        string usuarioLogueado,
        string clienteNombre,
        CancellationToken cancellationToken = default)
    {
        var ventaMeliIdStr = ventaMeliId.ToString();

        var errorValidacion = await ValidarVentaFacturableAsync(ventaMeliIdStr, cancellationToken);
        if (errorValidacion is not null)
            return new GenerarFacturaMLResultado { VentaMeliId = ventaMeliIdStr, Error = errorValidacion };

        if (!await IntentarRegistrarProcesoAsync(ventaMeliIdStr, idUsuario, cancellationToken))
            return new GenerarFacturaMLResultado { VentaMeliId = ventaMeliIdStr, Error = "La venta ya se está procesando." };

        bool exitoso = false;
        string? nroFactura = null;

        try
        {
            errorValidacion = await ValidarVentaFacturableAsync(ventaMeliIdStr, cancellationToken);
            if (errorValidacion is not null)
                return new GenerarFacturaMLResultado { VentaMeliId = ventaMeliIdStr, Error = errorValidacion };

            if (configuration.GetValue<bool>("Workers:DryRun"))
            {
                logger.LogWarning("[DRY RUN] Se omite la llamada a Andretich para factura. Venta: {VentaMeliId}", ventaMeliIdStr);
                exitoso = true;
                return new GenerarFacturaMLResultado
                {
                    VentaMeliId = ventaMeliIdStr,
                    EstadoProceso = "[DRY RUN] No se llamó a Andretich"
                };
            }

            var venta = await ventasService.ObtenerVentaAsync(ventaMeliId, idCuenta, cancellationToken);
            if (venta == null)
                return new GenerarFacturaMLResultado
                {
                    VentaMeliId = ventaMeliIdStr,
                    Error = "No se encontraron los datos de la venta en Mercado Libre."
                };

            var montoTotal = await ObtenerMontoTotalRegistradoAsync(ventaMeliIdStr, cancellationToken) ?? venta.TotalAmount;
            var billing = await ventasService.ObtenerBillingInfoAsync(ventaMeliId, idCuenta, cancellationToken);
            var items = venta.OrderItems;
            var envio = await ventasService.ObtenerEnvioDespachoAsync(ventaMeliId, idCuenta, cancellationToken);
            var costoBaseEnvio = (envio?.ShippingOption?.Cost ?? 0) > 0 ? envio!.ShippingOption!.Cost : 0;
            var cuponDescuento = await ventasService.ObtenerDescuentoCuponVentaAsync(ventaMeliId, idCuenta, cancellationToken);

            var esFacturaA = false;

            logger.LogInformation(
                "Venta {VentaMeliId} → {N} ítem(s) de ML. Cupón: {Cupon}. Costo envío: {Envio}",
                ventaMeliId, items.Count, cuponDescuento, costoBaseEnvio);

            var (detalle, impuestos) = await ResolverDetalleAsync(items, esFacturaA, cuponDescuento, montoTotal, cancellationToken);

            logger.LogInformation(
                "Venta {VentaMeliId} → detalle resuelto: {NLineas} línea(s). Monto total detalle: {Monto}",
                ventaMeliId, detalle.Count, detalle.Sum(d => d.PrVta * d.Cant));

            var paljetRequest = ConstruirRequestPaljet(ventaMeliId, billing, detalle, impuestos, idCuenta, esFacturaA, usuarioLogueado, clienteNombre, costoBaseEnvio);

            var paljetResponse = await andretichService.GenerarFacturaMLAsync(paljetRequest, cancellationToken)
                ?? throw new InvalidOperationException("Sin respuesta de ServiciosAndretichAPI al generar factura.");

            if (!string.IsNullOrWhiteSpace(paljetResponse.Error))
                return new GenerarFacturaMLResultado
                {
                    VentaMeliId = ventaMeliIdStr,
                    Error = $"Paljet ERP respondió con error: {paljetResponse.Error}"
                };

            nroFactura = paljetResponse.NroCpr?.ToString();
            var erroresPost = new List<string>();

            try
            {
                await GuardarFacturaAsync(venta, ventaMeliIdStr, paljetResponse.CprId, nroFactura, usuarioLogueado, cancellationToken);
            }
            catch (Exception ex)
            {
                erroresPost.Add($"Error al guardar factura en BD: {ex.Message}");
                logger.LogError(ex, "Error al guardar factura ML {VentaMeliId}", ventaMeliId);
            }

            try
            {
                await RegistrarMovimientoAsync(idUsuario, nroFactura, cancellationToken);
            }
            catch (Exception ex)
            {
                erroresPost.Add($"Error al registrar auditoría: {ex.Message}");
                logger.LogError(ex, "Error al registrar auditoría factura ML {NroFactura}", nroFactura);
            }

            await ventasService.AgregarNotaVentaAsync(ventaMeliId, idCuenta, $"F {nroFactura}", cancellationToken);

            exitoso = true;

            return erroresPost.Count > 0
                ? new GenerarFacturaMLResultado
                {
                    VentaMeliId = ventaMeliIdStr,
                    NroFactura = nroFactura,
                    EstadoProceso = "Generado con errores posteriores",
                    Errores = erroresPost,
                    Advertencia = "La factura fue creada en Paljet, pero ocurrieron errores en el post-procesamiento."
                }
                : new GenerarFacturaMLResultado
                {
                    VentaMeliId = ventaMeliIdStr,
                    NroFactura = nroFactura,
                    EstadoProceso = "Completado"
                };
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error crítico al generar factura ML {VentaMeliId}", ventaMeliId);
            return !string.IsNullOrEmpty(nroFactura)
                ? new GenerarFacturaMLResultado
                {
                    VentaMeliId = ventaMeliIdStr,
                    NroFactura = nroFactura,
                    EstadoProceso = "Generado con errores críticos",
                    Error = $"Error crítico durante post-procesamiento: {ex.Message}",
                    Advertencia = "La factura fue creada en Paljet, pero el proceso posterior falló."
                }
                : new GenerarFacturaMLResultado
                {
                    VentaMeliId = ventaMeliIdStr,
                    Error = $"Error al generar factura: {ex.Message}"
                };
        }
        finally
        {
            var estado = exitoso ? "Completado" : "Fallido";
            await MarcarProcesoComoFinalizadoAsync(ventaMeliIdStr, estado, cancellationToken);
        }
    }

    public const string MensajeVentaConFactura = "La venta ya tiene una factura generada.";
    public const string MensajeVentaConRemito = "La venta ya tiene un remito generado. No se puede generar una factura.";

    private async Task<string?> ValidarVentaFacturableAsync(string ventaMeliId, CancellationToken ct)
    {
        if (await VentaTieneFacturaAsync(ventaMeliId, ct)) return MensajeVentaConFactura;
        if (await VentaTieneRemitoAsync(ventaMeliId, ct)) return MensajeVentaConRemito;
        return null;
    }

    private async Task<bool> VentaTieneFacturaAsync(string ventaMeliId, CancellationToken ct)
    {
        using var conn = connectionFactory.Create();
        await conn.OpenAsync(ct);
        using var cmd = new SqlCommand(@"
            SELECT COUNT(*) FROM Ventas_MercadoLibre v
            INNER JOIN Facturas f ON v.Id = f.VentaId
            WHERE v.VentaMeliId = @VentaMeliId", conn);
        cmd.Parameters.AddWithValue("@VentaMeliId", ventaMeliId);
        return (int)await cmd.ExecuteScalarAsync(ct)! > 0;
    }

    private async Task<bool> VentaTieneRemitoAsync(string ventaMeliId, CancellationToken ct)
    {
        using var conn = connectionFactory.Create();
        await conn.OpenAsync(ct);
        using var cmd = new SqlCommand(@"
            SELECT COUNT(*) FROM Ventas_MercadoLibre v
            INNER JOIN Remitos r ON v.Id = r.VentaId
            WHERE v.VentaMeliId = @VentaMeliId", conn);
        cmd.Parameters.AddWithValue("@VentaMeliId", ventaMeliId);
        return (int)await cmd.ExecuteScalarAsync(ct)! > 0;
    }

    private async Task<bool> IntentarRegistrarProcesoAsync(string ventaMeliId, int usuarioId, CancellationToken ct)
    {
        using var conn = connectionFactory.Create();
        await conn.OpenAsync(ct);
        using var transaction = conn.BeginTransaction();
        try
        {
            using var checkCmd = new SqlCommand(
                "SELECT COUNT(*) FROM ProcesosEnCurso WHERE Id = @Id AND Accion = @Accion AND Estado = 'EnProceso'",
                conn, transaction);
            checkCmd.Parameters.AddWithValue("@Id", ventaMeliId);
            checkCmd.Parameters.AddWithValue("@Accion", "GenerarFacturaVentaML");
            if ((int)await checkCmd.ExecuteScalarAsync(ct) > 0)
            {
                transaction.Rollback();
                return false;
            }

            using var insertCmd = new SqlCommand(@"
                INSERT INTO ProcesosEnCurso (Id, FechaInicio, Accion, UsuarioId, Estado)
                VALUES (@Id, @FechaInicio, @Accion, @UsuarioId, 'EnProceso')",
                conn, transaction);
            insertCmd.Parameters.AddWithValue("@Id", ventaMeliId);
            insertCmd.Parameters.AddWithValue("@FechaInicio", DateTime.Now);
            insertCmd.Parameters.AddWithValue("@Accion", "GenerarFacturaVentaML");
            insertCmd.Parameters.AddWithValue("@UsuarioId", usuarioId);
            await insertCmd.ExecuteNonQueryAsync(ct);

            transaction.Commit();
            return true;
        }
        catch
        {
            transaction.Rollback();
            throw;
        }
    }

    private async Task MarcarProcesoComoFinalizadoAsync(string ventaMeliId, string estadoFinal, CancellationToken ct)
    {
        try
        {
            using var conn = connectionFactory.Create();
            await conn.OpenAsync(ct);
            using var cmd = new SqlCommand(@"
                UPDATE ProcesosEnCurso SET Estado = @Estado
                WHERE Id = @Id AND Accion = @Accion AND Estado = 'EnProceso'",
                conn);
            cmd.Parameters.AddWithValue("@Id", ventaMeliId);
            cmd.Parameters.AddWithValue("@Accion", "GenerarFacturaVentaML");
            cmd.Parameters.AddWithValue("@Estado", estadoFinal);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "No se pudo marcar proceso como {Estado} para venta {VentaMeliId}", estadoFinal, ventaMeliId);
        }
    }

    private async Task<decimal?> ObtenerMontoTotalRegistradoAsync(string ventaMeliId, CancellationToken ct)
    {
        using var conn = connectionFactory.Create();
        await conn.OpenAsync(ct);
        using var cmd = new SqlCommand(
            "SELECT MontoTotal FROM Ventas_MercadoLibre WHERE VentaMeliId = @VentaMeliId", conn);
        cmd.Parameters.AddWithValue("@VentaMeliId", ventaMeliId);
        var result = await cmd.ExecuteScalarAsync(ct);
        return result is null or DBNull ? null : Convert.ToDecimal(result);
    }

    private async Task<(List<PaljetFacturaDetalleDto> Detalle, List<PaljetFacturaImpuestoDto> Impuestos)> ResolverDetalleAsync(
        List<VentaMLOrderItemDto> items, bool esFacturaA, decimal cuponDescuento, decimal montoTotalML, CancellationToken ct)
    {
        var detalle = new List<PaljetFacturaDetalleDto>();

        foreach (var item in items)
        {
            var sku = item.Item?.SellerSku;
            if (string.IsNullOrWhiteSpace(sku)) continue;

            int? artId = await ObtenerArtIdDesdeBDAsync(sku, ct);
            string? descripcion = await ObtenerDescripcionDesdeBDAsync(sku, ct) ?? item.Item?.Title;

            var datosPaljet = await andretichService.GetProductoPaljetAsync(sku, ct);
            if (datosPaljet != null)
            {
                artId ??= datosPaljet.ArtId;
                descripcion ??= datosPaljet.CalcDesc ?? datosPaljet.Descripcion;
                logger.LogInformation("SKU {Sku} → ArtId Paljet: {ArtId}", sku, datosPaljet.ArtId);
            }
            else
            {
                logger.LogWarning("SKU {Sku} no encontrado en Paljet.", sku);
            }

            if (artId == null)
            {
                logger.LogWarning("No se pudo resolver ArtId Paljet para SKU {Sku}", sku);
                continue;
            }

            var componentes = await andretichService.GetComponentesKitAsync(artId.Value, ct);
            if (componentes.Count > 0)
            {
                logger.LogInformation(
                    "SKU {Sku} (ArtId {ArtId}) es un kit. Explotando {N} componente(s).",
                    sku, artId, componentes.Count);

                var mlUnitPrice = esFacturaA ? Math.Round(item.UnitPrice / 1.21m, 2) : item.UnitPrice;
                var totalPaljet = componentes.Sum(c => c.PrecioUnitario * (c.Cant > 0 ? c.Cant : 1));

                foreach (var comp in componentes)
                {
                    var cantComp = comp.Cant > 0 ? item.Quantity * comp.Cant : item.Quantity;
                    var prVtaComp = totalPaljet > 0
                        ? Math.Round(mlUnitPrice * comp.PrecioUnitario / totalPaljet, 2)
                        : 0m;

                    detalle.Add(new PaljetFacturaDetalleDto
                    {
                        ArtId = comp.ArtIdDet,
                        CodArticulo = comp.CodArt ?? comp.ArtIdDet.ToString(),
                        Descripcion = comp.Descripcion,
                        Cant = cantComp,
                        PrVta = prVtaComp,
                        PrVtaOrig = prVtaComp,
                        PrFinal = prVtaComp,
                        PrFinalOrig = prVtaComp,
                        PrMinVta = prVtaComp
                    });
                }
                continue;
            }

            var prVta = esFacturaA ? Math.Round(item.UnitPrice / 1.21m, 2) : item.UnitPrice;

            detalle.Add(new PaljetFacturaDetalleDto
            {
                ArtId = artId.Value,
                CodArticulo = sku,
                Descripcion = descripcion,
                Cant = item.Quantity,
                PrVta = prVta,
                PrVtaOrig = prVta,
                PrFinal = prVta,
                PrFinalOrig = prVta,
                PrMinVta = prVta
            });
        }

        if (cuponDescuento > 0 && detalle.Count > 0)
        {
            var totalSinCupon = detalle.Sum(d => d.PrVta * d.Cant);
            if (totalSinCupon > 0)
            {
                foreach (var d in detalle)
                {
                    var proporcion = (d.PrVta * d.Cant) / totalSinCupon;
                    var descuentoPorUnidad = Math.Round(cuponDescuento * proporcion / d.Cant, 2);
                    var prVtaConDescuento = Math.Round(d.PrVta - descuentoPorUnidad, 2);
                    d.PrVta = prVtaConDescuento;
                    d.PrVtaOrig = prVtaConDescuento;
                    d.PrFinal = prVtaConDescuento;
                    d.PrFinalOrig = prVtaConDescuento;
                    d.PrMinVta = prVtaConDescuento;
                }
            }
        }

        var baseImponible = Math.Round(montoTotalML / (esFacturaA ? 1m : 1.21m), 2);
        var montoConIva = esFacturaA ? Math.Round(montoTotalML * 1.21m, 2) : montoTotalML;
        var impuestos = new List<PaljetFacturaImpuestoDto>
        {
            new() { ImpId = 1, BaseImponible = baseImponible, MontoImp = Math.Round(montoConIva - baseImponible, 2) }
        };

        return (detalle, impuestos);
    }

    private async Task<int?> ObtenerArtIdDesdeBDAsync(string sku, CancellationToken ct)
    {
        using var conn = connectionFactory.Create();
        await conn.OpenAsync(ct);
        using var cmd = new SqlCommand(
            "SELECT TOP 1 IdErp FROM Productos WHERE SkuPropio = @Sku OR SkuMarca = @Sku", conn);
        cmd.Parameters.AddWithValue("@Sku", sku);
        var result = await cmd.ExecuteScalarAsync(ct);
        return result is null or DBNull ? null : int.TryParse(result.ToString(), out var id) ? id : null;
    }

    private async Task<string?> ObtenerDescripcionDesdeBDAsync(string sku, CancellationToken ct)
    {
        using var conn = connectionFactory.Create();
        await conn.OpenAsync(ct);
        using var cmd = new SqlCommand(
            "SELECT TOP 1 COALESCE(CalcDesc, Nombre) FROM Productos WHERE SkuPropio = @Sku OR SkuMarca = @Sku", conn);
        cmd.Parameters.AddWithValue("@Sku", sku);
        var result = await cmd.ExecuteScalarAsync(ct);
        return result is null or DBNull ? null : result.ToString();
    }

    private static void ObtenerTalonarioYPuntoVenta(int idCuenta, bool esFacturaA, out int talId, out int ptoVta, out int ctaId)
    {
        switch (idCuenta)
        {
            case 3:
                talId = esFacturaA ? 437 : 438;
                ptoVta = 126;
                ctaId = 239;
                break;
            case 5:
                talId = esFacturaA ? 512 : 513;
                ptoVta = 138;
                ctaId = 268;
                break;
            default:
                talId = esFacturaA ? 437 : 438;
                ptoVta = 126;
                ctaId = 239;
                break;
        }
    }

    private static PaljetFacturaRequestDto ConstruirRequestPaljet(
        long ventaMeliId,
        BillingInfoMLDto? billing,
        List<PaljetFacturaDetalleDto> detalle,
        List<PaljetFacturaImpuestoDto> impuestos,
        int idCuenta,
        bool esFacturaA,
        string usuarioLogueado,
        string clienteNombre,
        decimal costoBaseEnvio)
    {
        var ahora = DateTime.Now;
        var billingInfo = billing?.Buyer?.BillingInfo;
        var direccion = billingInfo?.Address;

        var razonSocial = esFacturaA
            ? $"{billingInfo?.Name} {billingInfo?.LastName}".Trim()
            : "CONSUMIDOR FINAL VTA ON LINE";

        var domicilio = !string.IsNullOrWhiteSpace(direccion?.StreetName)
            ? $"{direccion.StreetName} {direccion.StreetNumber}".Trim()
            : "NO ESPECIFICADO";

        ObtenerTalonarioYPuntoVenta(idCuenta, esFacturaA, out int talId, out int ptoVta, out int ctaId);

        var dni = billingInfo?.Identification?.Number?.Replace("-", string.Empty).Trim() ?? string.Empty;
        var cuit = !string.IsNullOrWhiteSpace(dni) ? $"20{dni}2" : "20111111112";

        var monto = Math.Round(impuestos.Sum(i => i.BaseImponible + i.MontoImp), 2);

        return new PaljetFacturaRequestDto
        {
            Anulado = false,
            CliId = 1,
            CondVtaId = 40,
            CprClasifId = 0,
            Cuit = cuit,
            IdentificationType = "CUIT",
            Domicilio = domicilio,
            DtoRgoCondVta = true,
            EscalaId = 0,
            FechaEmision = ahora.ToString("yyyy-MM-dd"),
            FechaEntrega = ahora.ToString("yyyy-MM-dd"),
            FechaGeneracion = ahora.ToString("yyyy-MM-dd"),
            FechaHoraAlta = ahora.ToString("yyyy-MM-dd"),
            LocalidadId = 0,
            Monto = monto,
            Nota = $"Venta MercadoLibre #{ventaMeliId} - Generado por: {usuarioLogueado} - Cliente que realizó la venta: {clienteNombre}",
            Observacion = string.Empty,
            PorcDtoRgo = 0,
            PtoVta = ptoVta,
            RazonSocial = razonSocial,
            TalId = talId,
            Detalle = detalle,
            Impuestos = impuestos,
            Valores =
            [
                new PaljetFacturaValorDto
                {
                    CtaId = ctaId,
                    Fecha = ahora.ToString("yyyy-MM-ddTHH:mm:ss.fff"),
                    MonedaId = 1,
                    Monto = monto,
                    NroDepBco = 45821,
                    ValTipoId = 6
                }
            ]
        };
    }

    private async Task GuardarFacturaAsync(
        VentaMLDto venta,
        string ventaMeliId,
        long? cprId,
        string? nroFactura,
        string usuarioLogueado,
        CancellationToken ct)
    {
        using var conn = connectionFactory.Create();
        await conn.OpenAsync(ct);
        using var transaction = conn.BeginTransaction();
        try
        {
            int ventaDbId;
            using (var cmd = new SqlCommand("SELECT Id FROM Ventas_MercadoLibre WHERE VentaMeliId = @VentaMeliId", conn, transaction))
            {
                cmd.Parameters.AddWithValue("@VentaMeliId", ventaMeliId);
                var existente = await cmd.ExecuteScalarAsync(ct);
                ventaDbId = existente != null
                    ? Convert.ToInt32(existente)
                    : await RegistrarVentaAsync(venta, ventaMeliId, conn, transaction, ct);
            }

            using (var cmd = new SqlCommand(@"
                INSERT INTO Facturas (VentaId, NroFactura, UsuarioCreacion, Observaciones, FechaProcesamiento)
                VALUES (@VentaId, @NroFactura, @UsuarioCreacion, @Observaciones, @FechaProcesamiento)",
                conn, transaction))
            {
                cmd.Parameters.AddWithValue("@VentaId", ventaDbId);
                cmd.Parameters.AddWithValue("@NroFactura", (object?)nroFactura ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@UsuarioCreacion", usuarioLogueado);
                cmd.Parameters.AddWithValue("@Observaciones", cprId.HasValue ? (object)$"FacturaId Paljet: {cprId.Value}" : DBNull.Value);
                cmd.Parameters.AddWithValue("@FechaProcesamiento", DateTime.Now);
                await cmd.ExecuteNonQueryAsync(ct);
            }

            transaction.Commit();
        }
        catch
        {
            transaction.Rollback();
            throw;
        }
    }

    private static async Task<int> RegistrarVentaAsync(
        VentaMLDto venta, string ventaMeliId, SqlConnection conn, SqlTransaction transaction, CancellationToken ct)
    {
        var skusOriginales = venta.OrderItems
            .Select(i => i.Item?.SellerSku)
            .Where(sku => !string.IsNullOrWhiteSpace(sku))
            .Distinct();
        var fechaVenta = DateTime.TryParse(venta.DateCreated, out var fecha) ? fecha : DateTime.Now;
        var vendedorId = venta.EnvioDetalle?.SenderId ?? 0;

        using var cmd = new SqlCommand(@"
            INSERT INTO Ventas_MercadoLibre (VentaMeliId, VendedorIdMeli, FechaVenta, CompradorIdMeli, CompradorNicknameMeli, MontoTotal, EstadoVentaMeli, SkusOriginales)
            OUTPUT INSERTED.Id
            VALUES (@VentaMeliId, @VendedorIdMeli, @FechaVenta, @CompradorIdMeli, @CompradorNicknameMeli, @MontoTotal, @EstadoVentaMeli, @SkusOriginales)",
            conn, transaction);
        cmd.Parameters.AddWithValue("@VentaMeliId", ventaMeliId);
        cmd.Parameters.AddWithValue("@VendedorIdMeli", vendedorId > 0 ? (object)vendedorId : DBNull.Value);
        cmd.Parameters.AddWithValue("@FechaVenta", fechaVenta);
        cmd.Parameters.AddWithValue("@CompradorIdMeli", venta.Buyer?.Id ?? 0);
        cmd.Parameters.AddWithValue("@CompradorNicknameMeli", (object?)venta.Buyer?.Nickname ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@MontoTotal", venta.TotalAmount);
        cmd.Parameters.AddWithValue("@EstadoVentaMeli", (object?)venta.Status ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@SkusOriginales", string.Join(",", skusOriginales));
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
    }

    private async Task RegistrarMovimientoAsync(int idUsuario, string? nroFactura, CancellationToken ct)
    {
        using var conn = connectionFactory.Create();
        await conn.OpenAsync(ct);
        using var cmd = new SqlCommand(
            "INSERT INTO Movimientos (Fecha, Movimiento, IdUsuario) VALUES (@Fecha, @Movimiento, @IdUsuario)", conn);
        cmd.Parameters.AddWithValue("@Fecha", DateTime.Now);
        cmd.Parameters.AddWithValue("@Movimiento", $"Generó factura ML: {nroFactura}");
        cmd.Parameters.AddWithValue("@IdUsuario", idUsuario);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
