using BambukWorkerML.Domain.Dtos.MercadoLibre.Pedidos;
using BambukWorkerML.Interfaces;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System.Text;

namespace BambukWorkerML.Infrastructure.Pedidos;

public class ProcesarPedidoMLService(
    ISqlConnectionFactory connectionFactory,
    IAndretichService andretichService,
    IMercadoLibreVentasService ventasService,
    IConfiguration configuration,
    ILogger<ProcesarPedidoMLService> logger)
{
    private static readonly Dictionary<int, int> _accountMap = new()
    {
        { 1, 6956 },
        { 2, 6957 },
        { 3, 7234 },
        { 5, 8413 }
    };

    public async Task<List<ProcesarPedidoMLResultado>> ProcesarAsync(
        List<ProcesarPedidoMLRequest> requests,
        int idUsuario,
        string usuarioLogueado,
        CancellationToken cancellationToken = default)
    {
        var ventaMeliIds = requests.Select(r => r.VentaDetalle.VentaMeliId.ToString()).Distinct().ToList();

        var idsAProcesar = await ObtenerVentasNoProcesadasAsync(ventaMeliIds, cancellationToken);
        if (idsAProcesar.Count == 0)
            return [new ProcesarPedidoMLResultado { Error = "Todas las ventas ya fueron procesadas previamente." }];

        requests = requests.Where(r => idsAProcesar.Contains(r.VentaDetalle.VentaMeliId.ToString())).ToList();

        if (!await IntentarRegistrarProcesoAsync(idsAProcesar, idUsuario, cancellationToken))
            return [new ProcesarPedidoMLResultado { Error = "La venta ya se está procesando." }];

        bool exitoso = false;
        try
        {
            if (configuration.GetValue<bool>("Workers:DryRun"))
            {
                logger.LogWarning("[DRY RUN] Se omite la llamada a Andretich para pedido. Ventas: {Ventas}",
                    string.Join(", ", ventaMeliIds));
                exitoso = true;
                return ventaMeliIds.Select(id => new ProcesarPedidoMLResultado
                {
                    EstadoProceso = "[DRY RUN] No se llamó a Andretich"
                }).ToList();
            }

            var articulosDistintos = requests
                .SelectMany(r => r.Pedido.oDetalleCompra.Select(d => d.CodArt))
                .Distinct()
                .Count();
            logger.LogInformation(
                "Procesando pedido ML: {LineasDetalle} líneas de detalle, {ArticulosDistintos} artículos distintos",
                requests.Sum(r => r.Pedido.oDetalleCompra.Count), articulosDistintos);

            var pedidos = CrearPedidos(requests);
            logger.LogInformation("CrearPedidos generó {CantidadPedidos} sub-pedido(s) para enviar a Andretich", pedidos.Count);
            if (pedidos.Count == 0)
                return [new ProcesarPedidoMLResultado { Error = "El pedido debe incluir al menos un ítem en oDetalleCompra." }];

            var resultados = await ProcesarPedidosEnAndretichAsync(pedidos, requests, idUsuario, usuarioLogueado, cancellationToken);
            exitoso = true;
            return resultados;
        }
        finally
        {
            var estado = exitoso ? "Completado" : "Fallido";
            await MarcarProcesoComoFinalizadoAsync(ventaMeliIds, estado, cancellationToken);
        }
    }

    private async Task<List<string>> ObtenerVentasNoProcesadasAsync(List<string> ventaMeliIds, CancellationToken ct)
    {
        using var conn = connectionFactory.Create();
        await conn.OpenAsync(ct);

        var inParams = string.Join(",", ventaMeliIds.Select((_, i) => $"@id{i}"));
        var query = $@"
            SELECT v.VentaMeliId FROM Ventas_MercadoLibre v
            INNER JOIN Pedidos p ON v.Id = p.VentaId
            INNER JOIN TiposProcesamiento tp ON p.TipoProcesamientoId = tp.Id
            WHERE v.VentaMeliId IN ({inParams}) AND tp.Nombre = 'PALJET'";

        using var cmd = new SqlCommand(query, conn);
        for (int i = 0; i < ventaMeliIds.Count; i++)
            cmd.Parameters.AddWithValue($"@id{i}", ventaMeliIds[i]);

        var procesadas = new List<string>();
        using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            procesadas.Add(reader["VentaMeliId"].ToString()!);

        return ventaMeliIds.Except(procesadas).ToList();
    }

    private async Task<bool> IntentarRegistrarProcesoAsync(List<string> ids, int usuarioId, CancellationToken ct)
    {
        using var conn = connectionFactory.Create();
        await conn.OpenAsync(ct);
        using var transaction = conn.BeginTransaction();
        try
        {
            foreach (var id in ids)
            {
                using var checkCmd = new SqlCommand(
                    "SELECT COUNT(*) FROM ProcesosEnCurso WHERE Id = @Id AND Accion = @Accion AND Estado = 'EnProceso'",
                    conn, transaction);
                checkCmd.Parameters.AddWithValue("@Id", id);
                checkCmd.Parameters.AddWithValue("@Accion", "ProcesarPedidoVentaML");
                if ((int)await checkCmd.ExecuteScalarAsync(ct) > 0)
                {
                    transaction.Rollback();
                    return false;
                }

                using var insertCmd = new SqlCommand(@"
                    INSERT INTO ProcesosEnCurso (Id, FechaInicio, Accion, UsuarioId, Estado)
                    VALUES (@Id, @FechaInicio, @Accion, @UsuarioId, 'EnProceso')",
                    conn, transaction);
                insertCmd.Parameters.AddWithValue("@Id", id);
                insertCmd.Parameters.AddWithValue("@FechaInicio", DateTime.Now);
                insertCmd.Parameters.AddWithValue("@Accion", "ProcesarPedidoVentaML");
                insertCmd.Parameters.AddWithValue("@UsuarioId", usuarioId);
                await insertCmd.ExecuteNonQueryAsync(ct);
            }

            transaction.Commit();
            return true;
        }
        catch
        {
            transaction.Rollback();
            throw;
        }
    }

    private async Task MarcarProcesoComoFinalizadoAsync(List<string> ids, string estadoFinal, CancellationToken ct)
    {
        foreach (var id in ids)
        {
            try
            {
                using var conn = connectionFactory.Create();
                await conn.OpenAsync(ct);
                using var cmd = new SqlCommand(@"
                    UPDATE ProcesosEnCurso SET Estado = @Estado
                    WHERE Id = @Id AND Accion = @Accion AND Estado = 'EnProceso'", conn);
                cmd.Parameters.AddWithValue("@Id", id);
                cmd.Parameters.AddWithValue("@Accion", "ProcesarPedidoVentaML");
                cmd.Parameters.AddWithValue("@Estado", estadoFinal);
                await cmd.ExecuteNonQueryAsync(ct);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "No se pudo marcar proceso como {Estado} para venta {Id}", estadoFinal, id);
            }
        }
    }

    private static List<PedidoMLDto> CrearPedidos(List<ProcesarPedidoMLRequest> requests)
    {
        const int limiteItems = 25;
        var erp = PaljetErpNormalizer.Normalizar(requests[0].Pedido.Erp);
        var total = requests.Sum(r => r.VentaDetalle.MontoTotal);
        var oCompraOriginal = requests[0].Pedido.oCompra;

        var detalles = requests
            .SelectMany(r => r.Pedido.oDetalleCompra.Select(d => new DetalleCompraMLDto
            {
                IdProducto = 0,
                CodArt = d.CodArt,
                Cantidad = d.Cantidad,
                Total = d.Cantidad * d.Total,
                Descripcion = d.Descripcion,
                CodProdPL = d.CodProdPL,
                VentaMeliId = r.VentaDetalle.VentaMeliId,
                NickName = r.VentaDetalle.CompradorNicknameMeli
            }))
            .ToList();

        var grupos = detalles
            .Select((item, index) => new { item, index })
            .GroupBy(x => x.index / limiteItems)
            .Select(g => g.Select(x => x.item).ToList())
            .ToList();

        var pedidos = new List<PedidoMLDto>();
        foreach (var grupo in grupos)
        {
            pedidos.Add(new PedidoMLDto
            {
                oCompra = new CompraMLDto
                {
                    IdCliente = oCompraOriginal.IdCliente,
                    ClienteML = oCompraOriginal.ClienteML,
                    BillingInfo = oCompraOriginal.BillingInfo,
                    PackId = oCompraOriginal.PackId,
                    Estado = oCompraOriginal.Estado,
                    Total = total,
                    Contacto = oCompraOriginal.Contacto,
                    Telefono = oCompraOriginal.Telefono,
                    Direccion = oCompraOriginal.Direccion,
                    Transporte = oCompraOriginal.Transporte,
                    Fecha = oCompraOriginal.Fecha,
                    IdUsuario = oCompraOriginal.IdUsuario,
                    TotalProducto = oCompraOriginal.TotalProducto,
                    IdDistrito = oCompraOriginal.IdDistrito,
                    Observacion = oCompraOriginal.Observacion,
                    IdDomicilioPaljet = oCompraOriginal.IdDomicilioPaljet,
                    EsNuevoDomicilio = oCompraOriginal.EsNuevoDomicilio,
                    EsUnificada = oCompraOriginal.EsUnificada,
                    TieneVentasRelacionadas = oCompraOriginal.TieneVentasRelacionadas
                },
                Erp = erp,
                oDetalleCompra = grupo,
                IdPedido = 0
            });
        }

        return pedidos;
    }

    private async Task<List<ProcesarPedidoMLResultado>> ProcesarPedidosEnAndretichAsync(
        List<PedidoMLDto> pedidos,
        List<ProcesarPedidoMLRequest> requests,
        int idUsuario,
        string usuarioLogueado,
        CancellationToken ct)
    {
        if (!_accountMap.TryGetValue(requests[0].CuentaId, out var accountId))
            throw new ArgumentException($"Cuenta {requests[0].CuentaId} no válida.");

        var resultados = new List<ProcesarPedidoMLResultado>();
        var algunPedidoGenerado = false;

        for (var i = 0; i < pedidos.Count; i++)
        {
            var pedido = pedidos[i];
            logger.LogInformation("Enviando sub-pedido {Indice}/{Total} a Andretich ({CantidadItems} ítems)",
                i + 1, pedidos.Count, pedido.oDetalleCompra.Count);

            List<AndretichProcesarPedidoMLResponse>? resultList;
            try
            {
                resultList = await andretichService.ProcesarPedidosMLAsync([pedido], usuarioLogueado, accountId, ct);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error al enviar sub-pedido {Indice}/{Total} a Andretich", i + 1, pedidos.Count);
                resultados.Add(new ProcesarPedidoMLResultado { Error = $"Error al procesar sub-pedido {i + 1}/{pedidos.Count} en Andretich: {ex.Message}" });
                continue;
            }

            if (resultList == null || resultList.Count == 0)
            {
                resultados.Add(new ProcesarPedidoMLResultado { Error = $"Andretich no devolvió resultado para el sub-pedido {i + 1}/{pedidos.Count}." });
                continue;
            }

            foreach (var result in resultList)
            {
                string? nroPedido = null;
                int? pedidoId = null;
                var erroresPost = new List<string>();

                try
                {
                    if (result.Error != null)
                    {
                        resultados.Add(new ProcesarPedidoMLResultado { Error = result.Error });
                        continue;
                    }

                    pedidoId = result.CprId;
                    nroPedido = result.NroPedido;
                    algunPedidoGenerado = true;

                    foreach (var req in requests)
                    {
                        try
                        {
                            var skusOriginales = req.Pedido.oDetalleCompra
                                .Select(d => d.CodArt?.Trim())
                                .Where(s => !string.IsNullOrEmpty(s))
                                .Distinct()
                                .Select(s => s!)
                                .ToList();

                            await GuardarDetalleVentaAsync(
                                req.VentaDetalle, pedidoId, nroPedido,
                                result.SkusProcesados ?? [], skusOriginales,
                                result.MapeoCompuestos ?? [], usuarioLogueado, req.SellerId, ct);
                        }
                        catch (Exception ex)
                        {
                            erroresPost.Add($"Error al guardar detalle de venta: {ex.Message}");
                            logger.LogError(ex, "Error al guardar detalle venta ML {VentaId}", req.VentaDetalle.VentaMeliId);
                        }

                        try
                        {
                            await RegistrarMovimientoAsync(idUsuario, nroPedido, req.Pedido.oCompra.EsUnificada, ct);
                        }
                        catch (Exception ex)
                        {
                            erroresPost.Add($"Error al registrar auditoría: {ex.Message}");
                            logger.LogError(ex, "Error al registrar auditoría pedido ML {NroPedido}", nroPedido);
                        }
                    }

                    resultados.Add(erroresPost.Count > 0
                        ? new ProcesarPedidoMLResultado
                        {
                            NroPedido = nroPedido,
                            EstadoProceso = "Generado con errores posteriores",
                            Errores = erroresPost,
                            Advertencia = "El pedido fue creado exitosamente, pero ocurrieron errores en el post-procesamiento"
                        }
                        : new ProcesarPedidoMLResultado { NroPedido = nroPedido, EstadoProceso = "Completado" });
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Error crítico en post-procesamiento pedido ML {NroPedido}", nroPedido);
                    resultados.Add(!string.IsNullOrEmpty(nroPedido)
                        ? new ProcesarPedidoMLResultado
                        {
                            NroPedido = nroPedido,
                            EstadoProceso = "Generado con errores críticos",
                            Error = $"Error crítico durante post-procesamiento: {ex.Message}",
                            Advertencia = "El pedido fue creado exitosamente, pero el proceso posterior falló completamente"
                        }
                        : new ProcesarPedidoMLResultado { Error = $"Error general en procesamiento: {ex.Message}" });
                }
            }
        }

        if (algunPedidoGenerado)
        {
            foreach (var req in requests.DistinctBy(r => r.VentaDetalle.VentaMeliId))
                await ventasService.AgregarNotaVentaAsync(req.VentaDetalle.VentaMeliId, req.CuentaId, "NP", ct);
        }

        return resultados;
    }

    private async Task GuardarDetalleVentaAsync(
        VentaDetalleMLDto venta,
        int? pedidoId,
        string? nroPedido,
        List<string> skusProcesados,
        List<string> skusOriginales,
        Dictionary<string, List<string>> mapeoCompuestos,
        string usuarioLogueado,
        long sellerId,
        CancellationToken ct)
    {
        var diferenciaSkus = skusOriginales.Where(s => !mapeoCompuestos.ContainsKey(s)).ToList();

        var sb = new StringBuilder();
        foreach (var sku in skusOriginales)
        {
            if (mapeoCompuestos.TryGetValue(sku, out var procesados) && procesados.Count > 0)
                sb.AppendLine(procesados.Count > 1
                    ? $"{sku} se procesó como {string.Join(", ", procesados)} (compuesto)"
                    : $"{sku} se procesó como {procesados[0]}");
            else
                sb.AppendLine($"{sku} no fue procesado");
        }

        var detalle = sb.ToString().Trim();

        using var conn = connectionFactory.Create();
        await conn.OpenAsync(ct);
        using var transaction = conn.BeginTransaction();
        try
        {
            int ventaDbId;
            using (var cmd = new SqlCommand("SELECT Id FROM Ventas_MercadoLibre WHERE VentaMeliId = @VentaMeliId", conn, transaction))
            {
                cmd.Parameters.AddWithValue("@VentaMeliId", venta.VentaMeliId);
                var existing = await cmd.ExecuteScalarAsync(ct);
                if (existing != null)
                {
                    ventaDbId = Convert.ToInt32(existing);
                }
                else
                {
                    using var insertCmd = new SqlCommand(@"
                        INSERT INTO Ventas_MercadoLibre (VentaMeliId, VendedorIdMeli, FechaVenta, CompradorIdMeli, CompradorNicknameMeli, MontoTotal, EstadoVentaMeli, SkusOriginales)
                        OUTPUT INSERTED.Id
                        VALUES (@VentaMeliId, @VendedorIdMeli, @FechaVenta, @CompradorIdMeli, @CompradorNicknameMeli, @MontoTotal, @EstadoVentaMeli, @SkusOriginales)",
                        conn, transaction);
                    insertCmd.Parameters.AddWithValue("@VentaMeliId", venta.VentaMeliId);
                    insertCmd.Parameters.AddWithValue("@VendedorIdMeli", (object?)(sellerId > 0 ? sellerId : DBNull.Value));
                    insertCmd.Parameters.AddWithValue("@FechaVenta", DateTime.Parse(venta.FechaVenta));
                    insertCmd.Parameters.AddWithValue("@CompradorIdMeli", venta.CompradorIdMeli);
                    insertCmd.Parameters.AddWithValue("@CompradorNicknameMeli", (object?)venta.CompradorNicknameMeli ?? DBNull.Value);
                    insertCmd.Parameters.AddWithValue("@MontoTotal", venta.MontoTotal);
                    insertCmd.Parameters.AddWithValue("@EstadoVentaMeli", (object?)venta.EstadoVentaMeli ?? DBNull.Value);
                    insertCmd.Parameters.AddWithValue("@SkusOriginales", string.Join(",", skusOriginales));
                    ventaDbId = Convert.ToInt32(await insertCmd.ExecuteScalarAsync(ct));
                }
            }

            int tipoProcesamientoId;
            using (var cmd = new SqlCommand("SELECT Id FROM TiposProcesamiento WHERE Nombre = 'PALJET' AND Activo = 1", conn, transaction))
            {
                var result = await cmd.ExecuteScalarAsync(ct)
                    ?? throw new InvalidOperationException("Tipo de procesamiento 'PALJET' no encontrado o inactivo.");
                tipoProcesamientoId = (int)result;
            }

            int pedidoDbId;
            using (var cmd = new SqlCommand(@"
                INSERT INTO Pedidos (VentaId, TipoProcesamientoId, NroPedido, UsuarioCreacion, Observaciones)
                OUTPUT INSERTED.Id
                VALUES (@VentaId, @TipoProcesamientoId, @NroPedido, @UsuarioCreacion, @Observaciones)",
                conn, transaction))
            {
                cmd.Parameters.AddWithValue("@VentaId", ventaDbId);
                cmd.Parameters.AddWithValue("@TipoProcesamientoId", tipoProcesamientoId);
                cmd.Parameters.AddWithValue("@NroPedido", (object?)nroPedido ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@UsuarioCreacion", usuarioLogueado);
                cmd.Parameters.AddWithValue("@Observaciones", pedidoId.HasValue ? (object)$"PedidoId Paljet: {pedidoId.Value}" : DBNull.Value);
                pedidoDbId = (int)await cmd.ExecuteScalarAsync(ct)!;
            }

            using (var cmd = new SqlCommand(@"
                INSERT INTO Pedidos_Procesamiento_Paljet (PedidoId, SkusProcesados, DiferenciaSkus, DetalleSkuCompuestos)
                VALUES (@PedidoId, @SkusProcesados, @DiferenciaSkus, @DetalleSkuCompuestos)",
                conn, transaction))
            {
                cmd.Parameters.AddWithValue("@PedidoId", pedidoDbId);
                cmd.Parameters.AddWithValue("@SkusProcesados", string.Join(",", skusProcesados));
                cmd.Parameters.AddWithValue("@DiferenciaSkus", string.Join(",", diferenciaSkus));
                cmd.Parameters.AddWithValue("@DetalleSkuCompuestos", detalle);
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

    private async Task RegistrarMovimientoAsync(int idUsuario, string? nroPedido, bool esUnificada, CancellationToken ct)
    {
        var mensaje = esUnificada
            ? $"Procesó pedido unificado ML: {nroPedido}"
            : $"Procesó pedido ML: {nroPedido}";

        using var conn = connectionFactory.Create();
        await conn.OpenAsync(ct);
        using var cmd = new SqlCommand(
            "INSERT INTO Movimientos (Fecha, Movimiento, IdUsuario) VALUES (@Fecha, @Movimiento, @IdUsuario)", conn);
        cmd.Parameters.AddWithValue("@Fecha", DateTime.Now);
        cmd.Parameters.AddWithValue("@Movimiento", mensaje);
        cmd.Parameters.AddWithValue("@IdUsuario", idUsuario);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
