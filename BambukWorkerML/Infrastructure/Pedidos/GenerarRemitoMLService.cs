using BambukWorkerML.Domain.Common;
using BambukWorkerML.Domain.Dtos.MercadoLibre.Documentos;
using BambukWorkerML.Domain.Dtos.MercadoLibre.Pedidos;
using BambukWorkerML.Interfaces;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System.Text;

namespace BambukWorkerML.Infrastructure.Pedidos;

public class GenerarRemitoMLService(
    ISqlConnectionFactory connectionFactory,
    IAndretichService andretichService,
    IMercadoLibreVentasService ventasService,
    IConfiguration configuration,
    ILogger<GenerarRemitoMLService> logger)
{
    private static readonly Dictionary<int, int> _accountMap = new()
    {
        { 1, 6956 },
        { 2, 6957 },
        { 3, 7234 },
        { 5, 8413 }
    };

    public const string MensajeYaProcesadas = "Todas las ventas ya fueron procesadas previamente.";
    public const string MensajeVentaConFactura = "La venta ya tiene una factura generada. No se puede generar un remito.";
    public const string EstadoIncierto = "Incierto";
    public const string PrefijoResultadoIncierto = "Resultado incierto:";
    public const string PrefijoPendienteVerificacion = "Pendiente de verificación en Paljet:";
    public const string EstadoProcesoRemitoExistente = "Remito existente asociado";

    private const string ErrorGuardarDetalle = "Error al guardar detalle de remito";

    private static readonly TimeSpan EsperaVerificacionIncierto = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan VencimientoEnProceso = TimeSpan.FromMinutes(30);

    private sealed record ResultadoBloqueo(string? Error, HashSet<string> IdsAVerificar);
    private sealed record ResultadoVerificacion(
        List<GenerarRemitoMLResultado> Resultados,
        List<ProcesarPedidoMLRequest> RequestsAGenerar,
        HashSet<string> IdsSinVerificar);

    public async Task<List<GenerarRemitoMLResultado>> GenerarAsync(
        List<ProcesarPedidoMLRequest> requests,
        int idUsuario,
        string usuarioLogueado,
        CancellationToken cancellationToken = default)
    {
        requests = await DepurarVentasAProcesarAsync(requests, cancellationToken);

        if (requests.Count == 0)
            return [new GenerarRemitoMLResultado { Error = MensajeYaProcesadas }];

        (requests, var resultadosOmitidos) = await SepararVentasConFacturaAsync(requests, cancellationToken);

        if (requests.Count == 0)
            return resultadosOmitidos;

        var requestsCanceladas = requests.Where(r => EstadoVentaML.EsCancelada(r.VentaDetalle.EstadoVentaMeli)).ToList();
        resultadosOmitidos.AddRange(requestsCanceladas
            .Select(r => new GenerarRemitoMLResultado
            {
                VentaMeliId = r.VentaDetalle.VentaMeliId.ToString(),
                Error = EstadoVentaML.MensajeVentaCancelada
            }));

        if (requestsCanceladas.Count > 0)
            requests = requests.Except(requestsCanceladas).ToList();

        var carritosIncompletos = await VerificarCarritosCompletosAsync(requests, cancellationToken);
        if (carritosIncompletos.Count > 0)
        {
            resultadosOmitidos.AddRange(carritosIncompletos.Select(c => c.Resultado));
            requests = requests.Except(carritosIncompletos.Select(c => c.Request)).ToList();
        }

        if (requests.Count == 0)
            return resultadosOmitidos;

        var idsBloqueo = requests
            .SelectMany(r => r.VentaDetalle.ObtenerIdsGrupo())
            .Distinct()
            .OrderBy(id => id)
            .Select(id => id.ToString())
            .ToList();

        var bloqueo = await IntentarRegistrarProcesoAsync(idsBloqueo, idUsuario, cancellationToken);
        if (bloqueo.Error is not null)
            return [.. resultadosOmitidos, new GenerarRemitoMLResultado { Error = bloqueo.Error }];

        bool exitoso = false;
        var idsInciertos = new HashSet<string>();
        var resultadosAsociados = new List<GenerarRemitoMLResultado>();
        try
        {
            requests = await DepurarVentasAProcesarAsync(requests, cancellationToken);
            if (requests.Count == 0)
            {
                exitoso = true;
                return [.. resultadosOmitidos, new GenerarRemitoMLResultado { Error = MensajeYaProcesadas }];
            }

            (requests, var conFacturaTrasBloqueo) = await SepararVentasConFacturaAsync(requests, cancellationToken);
            resultadosOmitidos.AddRange(conFacturaTrasBloqueo);
            if (requests.Count == 0)
            {
                exitoso = true;
                return resultadosOmitidos;
            }

            if (!_accountMap.TryGetValue(requests[0].CuentaId, out var accountId))
                throw new ArgumentException($"Cuenta {requests[0].CuentaId} no válida.");

            var pedidos = await PrepararPedidosConBillingAsync(requests, cancellationToken);

            if (bloqueo.IdsAVerificar.Count > 0)
            {
                var verificacion = await VerificarRemitosPreviosAsync(requests, bloqueo.IdsAVerificar, accountId, idUsuario, usuarioLogueado);
                resultadosAsociados = verificacion.Resultados;
                idsInciertos.UnionWith(verificacion.IdsSinVerificar);
                requests = verificacion.RequestsAGenerar;
                pedidos = requests.Select(r => r.Pedido).ToList();

                if (requests.Count == 0)
                {
                    exitoso = true;
                    return [.. resultadosOmitidos, .. resultadosAsociados];
                }
            }

            try
            {
                var resultados = await EnviarYProcesarRemitosAsync(pedidos, requests, idUsuario, usuarioLogueado, accountId);
                resultados = [.. resultadosAsociados, .. resultados];
                exitoso = true;

                foreach (var sinRegistrar in resultados.Where(r =>
                             r.NroRemito is not null && r.Errores?.Any(e => e.StartsWith(ErrorGuardarDetalle)) == true))
                {
                    var req = requests.FirstOrDefault(x => x.VentaDetalle.VentaMeliId.ToString() == sinRegistrar.VentaMeliId);
                    if (req is not null)
                        idsInciertos.UnionWith(req.VentaDetalle.ObtenerIdsGrupo().Select(id => id.ToString()));
                    logger.LogError("Remito {NroRemito} de la venta {VentaMeliId} creado en Paljet pero no registrado en Bambuk; la venta queda bloqueada.",
                        sinRegistrar.NroRemito, sinRegistrar.VentaMeliId);
                }

                return [.. resultadosOmitidos, .. resultados];
            }
            catch (RemitoResultadoInciertoException ex)
            {
                idsInciertos.UnionWith(ex.Requests.SelectMany(r => r.VentaDetalle.ObtenerIdsGrupo()).Select(id => id.ToString()));
                exitoso = true;
                logger.LogError(ex.InnerException,
                    "Resultado incierto al generar remito(s) para la(s) venta(s) {Ventas}. Se verificarán en Paljet en el próximo intento.",
                    string.Join(",", ex.Requests.Select(r => r.VentaDetalle.VentaMeliId)));

                return
                [
                    .. resultadosOmitidos,
                    .. resultadosAsociados,
                    .. ex.ResultadosPrevios,
                    .. ex.Requests.Select(r => new GenerarRemitoMLResultado
                    {
                        VentaMeliId = r.VentaDetalle.VentaMeliId.ToString(),
                        Error = $"{PrefijoResultadoIncierto} no se pudo confirmar si el remito de la venta {r.VentaDetalle.VentaMeliId} " +
                                $"se generó en Paljet ({ex.InnerException?.Message}). El sistema lo verificará automáticamente en " +
                                "Paljet en los próximos minutos: si el remito existe se asociará a la venta y, si no, se generará."
                    })
                ];
            }
        }
        finally
        {
            var estado = exitoso ? "Completado" : "Fallido";
            await MarcarProcesoComoFinalizadoAsync(idsBloqueo.Where(id => !idsInciertos.Contains(id)).ToList(), estado, CancellationToken.None);
            if (idsInciertos.Count > 0)
                await MarcarProcesoComoFinalizadoAsync(idsInciertos.ToList(), EstadoIncierto, CancellationToken.None);
        }
    }

    private async Task<ResultadoVerificacion> VerificarRemitosPreviosAsync(
        List<ProcesarPedidoMLRequest> requests,
        HashSet<string> idsAVerificar,
        int accountId,
        int idUsuario,
        string usuarioLogueado)
    {
        var ct = CancellationToken.None;
        var resultados = new List<GenerarRemitoMLResultado>();
        var aGenerar = new List<ProcesarPedidoMLRequest>();
        var sinVerificar = new HashSet<string>();

        foreach (var req in requests)
        {
            var grupo = req.VentaDetalle.ObtenerIdsGrupo().Select(id => id.ToString()).ToList();
            if (!grupo.Any(idsAVerificar.Contains))
            {
                aGenerar.Add(req);
                continue;
            }

            var ventaMeliId = req.VentaDetalle.VentaMeliId;
            var esFull = string.Equals(req.Pedido.oCompra.TipoEntrega, "FULL", StringComparison.OrdinalIgnoreCase);

            AndretichRemitoMLExistenteResponse busqueda;
            try
            {
                busqueda = await andretichService.BuscarRemitoMLExistenteAsync(
                    accountId, esFull ? 57 : 0, req.Pedido.oCompra.Shipment, ventaMeliId, ct);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "No se pudo verificar en Paljet si la venta {VentaMeliId} ya tiene remito; se reintentará.", ventaMeliId);
                sinVerificar.UnionWith(grupo);
                resultados.Add(new GenerarRemitoMLResultado
                {
                    VentaMeliId = ventaMeliId.ToString(),
                    Error = $"{PrefijoPendienteVerificacion} no se pudo consultar Paljet para verificar si la venta {ventaMeliId} " +
                            "ya tiene remito. Se reintentará automáticamente."
                });
                continue;
            }

            if (!busqueda.Existe || busqueda.CprId is null || busqueda.NroCpr is null)
            {
                logger.LogInformation("Venta {VentaMeliId} verificada en Paljet: no tiene remito, se genera.", ventaMeliId);
                aGenerar.Add(req);
                continue;
            }

            var resultado = await AsociarRemitoExistenteAsync(
                req, busqueda.CprId.Value, busqueda.NroCpr.Value.ToString(), busqueda.Comprobante, idUsuario, usuarioLogueado, ct);
            if (resultado.RemitoExistente)
                resultados.Add(resultado);
            else
            {
                sinVerificar.UnionWith(grupo);
                resultados.Add(resultado);
            }
        }

        return new ResultadoVerificacion(resultados, aGenerar, sinVerificar);
    }

    private async Task<GenerarRemitoMLResultado> AsociarRemitoExistenteAsync(
        ProcesarPedidoMLRequest req,
        int cprId,
        string nroRemito,
        ComprobanteDto? comprobante,
        int idUsuario,
        string usuarioLogueado,
        CancellationToken ct)
    {
        var ventaMeliId = req.VentaDetalle.VentaMeliId;

        comprobante ??= await ObtenerComprobanteSeguroAsync(cprId, ct);
        if (comprobante is not null && string.IsNullOrEmpty(comprobante.PdfUrl))
            comprobante.PdfUrl = $"/api/v1/mercadolibre/comprobantes/{comprobante.CprId}/pdf";

        var skusOriginales = req.Pedido.oDetalleCompra
            .Select(d => d.CodArt?.Trim())
            .Where(s => !string.IsNullOrEmpty(s))
            .Distinct()
            .Select(s => s!)
            .ToList();
        var skusEnRemito = comprobante?.Detalle?
            .Select(d => d.CodArt?.Trim())
            .Where(s => !string.IsNullOrEmpty(s))
            .Distinct()
            .Select(s => s!)
            .ToList() ?? [];

        try
        {
            await GuardarDetalleRemitoAsync(req.VentaDetalle, cprId, nroRemito, skusEnRemito, skusOriginales, [], usuarioLogueado, req.SellerId, ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo asociar el remito existente {NroRemito} a la venta {VentaMeliId}.", nroRemito, ventaMeliId);
            return new GenerarRemitoMLResultado
            {
                VentaMeliId = ventaMeliId.ToString(),
                Error = $"{PrefijoPendienteVerificacion} la venta {ventaMeliId} ya tiene el remito {nroRemito} en Paljet, pero no se " +
                        "pudo asociar en Bambuk. Se reintentará automáticamente."
            };
        }

        try
        {
            await RegistrarMovimientoTextoAsync(idUsuario, $"Asoció remito ML existente en Paljet: {nroRemito} (venta {ventaMeliId})", ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "No se pudo registrar la auditoría de la asociación del remito {NroRemito}.", nroRemito);
        }

        try
        {
            await ventasService.AgregarNotaVentaAsync(ventaMeliId, req.CuentaId, $"R {nroRemito}", ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "No se pudo agregar la nota del remito {NroRemito} en la venta {VentaMeliId}.", nroRemito, ventaMeliId);
        }

        logger.LogWarning("Venta {VentaMeliId}: ya tenía el remito {NroRemito} (CPR_ID {CprId}) en Paljet; se asoció sin generar uno nuevo.",
            ventaMeliId, nroRemito, cprId);

        return CrearResultadoRemitoExistente(ventaMeliId.ToString(), nroRemito, comprobante);
    }

    private static GenerarRemitoMLResultado CrearResultadoRemitoExistente(string? ventaMeliId, string? nroRemito, ComprobanteDto? comprobante) => new()
    {
        VentaMeliId = ventaMeliId,
        NroRemito = nroRemito,
        EstadoProceso = EstadoProcesoRemitoExistente,
        RemitoExistente = true,
        Comprobante = comprobante,
        Advertencia = $"La venta {ventaMeliId} ya tenía el remito {nroRemito} en Paljet (generado en un intento anterior). " +
                      "Se asoció a la venta y no se generó un remito nuevo."
    };

    private async Task<ComprobanteDto?> ObtenerComprobanteSeguroAsync(long cprId, CancellationToken ct)
    {
        try
        {
            var comprobante = await andretichService.GetComprobanteAsync(cprId, ct);
            if (comprobante is not null)
                comprobante.PdfUrl = $"/api/v1/mercadolibre/comprobantes/{comprobante.CprId}/pdf";
            return comprobante;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "No se pudo obtener el comprobante {CprId} de Paljet.", cprId);
            return null;
        }
    }

    private async Task<List<(ProcesarPedidoMLRequest Request, GenerarRemitoMLResultado Resultado)>> VerificarCarritosCompletosAsync(
        List<ProcesarPedidoMLRequest> requests, CancellationToken ct)
    {
        var incompletos = new List<(ProcesarPedidoMLRequest, GenerarRemitoMLResultado)>();

        foreach (var req in requests)
        {
            if (req.Pedido.oCompra.PackId is not long packId || packId <= 0)
                continue;

            var ventaMeliId = req.VentaDetalle.VentaMeliId;
            string motivo;
            try
            {
                var ordenesML = await ventasService.ObtenerOrdenesCarritoAsync(packId, req.CuentaId, ct);
                var faltantes = ControlCarritoRemitoML.OrdenesFaltantesEnCarrito(ordenesML, req.VentaDetalle.ObtenerIdsGrupo());
                if (faltantes.Count == 0)
                    continue;

                motivo = $"Mercado Libre informa en el carrito {packId} la(s) orden(es) {string.Join(", ", faltantes)}, " +
                         $"que no están incluidas en la venta {ventaMeliId}.";
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                logger.LogWarning(ex, "No se pudo consultar el carrito {PackId} de la venta {VentaMeliId} en Mercado Libre.", packId, ventaMeliId);
                motivo = $"no se pudo consultar en Mercado Libre el carrito {packId} para confirmar que la venta {ventaMeliId} " +
                         $"esté completa ({ex.Message}).";
            }

            logger.LogWarning("Venta {VentaMeliId}: no se genera el remito, carrito {PackId} incompleto. {Motivo}", ventaMeliId, packId, motivo);
            incompletos.Add((req, new GenerarRemitoMLResultado
            {
                VentaMeliId = ventaMeliId.ToString(),
                Error = $"{ControlCarritoRemitoML.PrefijoCarritoIncompleto} {motivo} No se generó el remito para no emitirlo " +
                        "con artículos faltantes. Volver a intentar en unos minutos, con la venta actualizada."
            }));
        }

        return incompletos;
    }

    private async Task<List<ProcesarPedidoMLRequest>> DepurarVentasAProcesarAsync(
        List<ProcesarPedidoMLRequest> requests, CancellationToken ct)
    {
        var idsVistos = new HashSet<long>();
        var sinRepetir = new List<ProcesarPedidoMLRequest>();
        foreach (var req in requests)
        {
            var grupo = req.VentaDetalle.ObtenerIdsGrupo();
            if (grupo.Any(idsVistos.Contains))
            {
                logger.LogWarning("Venta {VentaMeliId} omitida: su carrito ya está incluido en el lote.", req.VentaDetalle.VentaMeliId);
                continue;
            }
            idsVistos.UnionWith(grupo);
            sinRepetir.Add(req);
        }

        var conRemito = (await ObtenerVentasConRemitosAsync(idsVistos.Select(id => id.ToString()).ToList(), ct)).ToHashSet();
        if (conRemito.Count == 0)
            return sinRepetir;

        var resultado = new List<ProcesarPedidoMLRequest>();
        foreach (var req in sinRepetir)
        {
            var conRemitoDelGrupo = req.VentaDetalle.ObtenerIdsGrupo().Where(id => conRemito.Contains(id.ToString())).ToList();
            if (conRemitoDelGrupo.Count > 0)
            {
                logger.LogWarning("Venta {VentaMeliId} omitida: el carrito ya tiene remito en la(s) orden(es) {Ordenes}.",
                    req.VentaDetalle.VentaMeliId, string.Join(",", conRemitoDelGrupo));
                continue;
            }
            resultado.Add(req);
        }

        return resultado;
    }

    private async Task<List<string>> ObtenerVentasConRemitosAsync(List<string> ventaMeliIds, CancellationToken ct)
    {
        if (ventaMeliIds.Count == 0) return [];

        await using var conn = connectionFactory.Create();
        await conn.OpenAsync(ct);

        var conRemito = new List<string>();
        var inParams = string.Join(",", ventaMeliIds.Select((_, i) => $"@id{i}"));
        var query = $@"
            SELECT DISTINCT v.VentaMeliId
            FROM Ventas_MercadoLibre v
            INNER JOIN Remitos r ON v.Id = r.VentaId
            WHERE v.VentaMeliId IN ({inParams})";

        using var cmd = conn.CreateCommand();
        cmd.CommandText = query;
        for (int i = 0; i < ventaMeliIds.Count; i++)
        {
            var p = cmd.CreateParameter();
            p.ParameterName = $"@id{i}";
            p.Value = ventaMeliIds[i];
            cmd.Parameters.Add(p);
        }

        using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            conRemito.Add(reader["VentaMeliId"].ToString()!);

        return conRemito;
    }

    private async Task<(List<ProcesarPedidoMLRequest> Restantes, List<GenerarRemitoMLResultado> Rechazadas)> SepararVentasConFacturaAsync(
        List<ProcesarPedidoMLRequest> requests, CancellationToken ct)
    {
        var ids = requests
            .SelectMany(r => r.VentaDetalle.ObtenerIdsGrupo())
            .Distinct()
            .Select(id => id.ToString())
            .ToList();

        var conFactura = (await ObtenerVentasConFacturaAsync(ids, ct)).ToHashSet();
        if (conFactura.Count == 0)
            return (requests, []);

        var restantes = new List<ProcesarPedidoMLRequest>();
        var rechazadas = new List<GenerarRemitoMLResultado>();
        foreach (var req in requests)
        {
            var conFacturaDelGrupo = req.VentaDetalle.ObtenerIdsGrupo().Where(id => conFactura.Contains(id.ToString())).ToList();
            if (conFacturaDelGrupo.Count == 0)
            {
                restantes.Add(req);
                continue;
            }

            logger.LogWarning(
                "Venta {VentaMeliId} rechazada para remito: el carrito ya tiene factura en la(s) orden(es) {Ordenes}.",
                req.VentaDetalle.VentaMeliId, string.Join(",", conFacturaDelGrupo));
            rechazadas.Add(new GenerarRemitoMLResultado
            {
                VentaMeliId = req.VentaDetalle.VentaMeliId.ToString(),
                Error = MensajeVentaConFactura
            });
        }

        return (restantes, rechazadas);
    }

    private async Task<List<string>> ObtenerVentasConFacturaAsync(List<string> ventaMeliIds, CancellationToken ct)
    {
        if (ventaMeliIds.Count == 0) return [];

        await using var conn = connectionFactory.Create();
        await conn.OpenAsync(ct);

        var conFactura = new List<string>();
        var inParams = string.Join(",", ventaMeliIds.Select((_, i) => $"@id{i}"));

        using var cmd = conn.CreateCommand();
        cmd.CommandText = $@"
            SELECT DISTINCT v.VentaMeliId
            FROM Ventas_MercadoLibre v
            INNER JOIN Facturas f ON v.Id = f.VentaId
            WHERE v.VentaMeliId IN ({inParams})";
        for (int i = 0; i < ventaMeliIds.Count; i++)
        {
            var p = cmd.CreateParameter();
            p.ParameterName = $"@id{i}";
            p.Value = ventaMeliIds[i];
            cmd.Parameters.Add(p);
        }

        using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            conFactura.Add(reader["VentaMeliId"].ToString()!);

        return conFactura;
    }

    private async Task<ResultadoBloqueo> IntentarRegistrarProcesoAsync(List<string> ids, int usuarioId, CancellationToken ct)
    {
        await using var sqlConn = connectionFactory.Create();
        await sqlConn.OpenAsync(ct);
        using var transaction = (SqlTransaction)await sqlConn.BeginTransactionAsync(ct);
        var idsAVerificar = new HashSet<string>();

        try
        {
            foreach (var id in ids)
            {
                string? estadoActual = null;
                DateTime fechaInicio = default;

                using (var checkCmd = new SqlCommand(
                    // UPDLOCK + HOLDLOCK: mantiene el rango bloqueado hasta el commit para que dos procesos
                    // concurrentes no vean "0" a la vez e inserten ambos el bloqueo.
                    @"SELECT TOP 1 Estado, FechaInicio FROM ProcesosEnCurso WITH (UPDLOCK, HOLDLOCK)
                      WHERE Id = @Id AND Accion = @Accion AND Estado IN ('EnProceso', @Incierto)
                      ORDER BY FechaInicio DESC",
                    sqlConn, transaction))
                {
                    checkCmd.Parameters.AddWithValue("@Id", id);
                    checkCmd.Parameters.AddWithValue("@Accion", "ProcesarRemitoVentaML");
                    checkCmd.Parameters.AddWithValue("@Incierto", EstadoIncierto);

                    using var reader = await checkCmd.ExecuteReaderAsync(ct);
                    if (await reader.ReadAsync(ct))
                    {
                        estadoActual = reader.GetString(0);
                        fechaInicio = reader.GetDateTime(1);
                    }
                }

                if (estadoActual is not null)
                {
                    var antiguedad = DateTime.Now - fechaInicio;
                    var esIncierto = estadoActual == EstadoIncierto;

                    if (esIncierto && antiguedad < EsperaVerificacionIncierto)
                    {
                        await transaction.RollbackAsync(ct);
                        return new ResultadoBloqueo(
                            $"{PrefijoPendienteVerificacion} un intento anterior de la venta {id} no pudo confirmar si el remito se " +
                            "generó. El sistema lo verificará automáticamente en Paljet en unos minutos; no hace falta hacer nada.",
                            []);
                    }

                    if (!esIncierto && antiguedad < VencimientoEnProceso)
                    {
                        await transaction.RollbackAsync(ct);
                        return new ResultadoBloqueo("La venta ya se está procesando.", []);
                    }

                    using (var updCmd = new SqlCommand(@"
                        UPDATE ProcesosEnCurso SET Estado = 'Verificado'
                        WHERE Id = @Id AND Accion = @Accion AND Estado IN ('EnProceso', @Incierto)",
                        sqlConn, transaction))
                    {
                        updCmd.Parameters.AddWithValue("@Id", id);
                        updCmd.Parameters.AddWithValue("@Accion", "ProcesarRemitoVentaML");
                        updCmd.Parameters.AddWithValue("@Incierto", EstadoIncierto);
                        await updCmd.ExecuteNonQueryAsync(ct);
                    }

                    idsAVerificar.Add(id);
                    logger.LogInformation("Venta {Id}: intento anterior '{Estado}' de hace {Minutos:N0} min; se verificará en Paljet.",
                        id, estadoActual, antiguedad.TotalMinutes);
                }

                using var insertCmd = new SqlCommand(@"
                    INSERT INTO ProcesosEnCurso (Id, FechaInicio, Accion, UsuarioId, Estado)
                    VALUES (@Id, @FechaInicio, @Accion, @UsuarioId, 'EnProceso')",
                    sqlConn, transaction);
                insertCmd.Parameters.AddWithValue("@Id", id);
                insertCmd.Parameters.AddWithValue("@FechaInicio", DateTime.Now);
                insertCmd.Parameters.AddWithValue("@Accion", "ProcesarRemitoVentaML");
                insertCmd.Parameters.AddWithValue("@UsuarioId", usuarioId);
                await insertCmd.ExecuteNonQueryAsync(ct);
            }

            await transaction.CommitAsync(ct);
            return new ResultadoBloqueo(null, idsAVerificar);
        }
        catch
        {
            await transaction.RollbackAsync(ct);
            throw;
        }
    }

    private async Task MarcarProcesoComoFinalizadoAsync(List<string> ids, string estadoFinal, CancellationToken ct)
    {
        await using var sqlConn = connectionFactory.Create();
        await sqlConn.OpenAsync(ct);

        foreach (var id in ids)
        {
            using var cmd = new SqlCommand(@"
                UPDATE ProcesosEnCurso
                SET Estado = @Estado
                WHERE Id = @Id AND Accion = @Accion AND Estado = 'EnProceso'",
                sqlConn);
            cmd.Parameters.AddWithValue("@Id", id);
            cmd.Parameters.AddWithValue("@Accion", "ProcesarRemitoVentaML");
            cmd.Parameters.AddWithValue("@Estado", estadoFinal);
            await cmd.ExecuteNonQueryAsync(ct);
        }
    }

    private async Task<List<PedidoMLDto>> PrepararPedidosConBillingAsync(List<ProcesarPedidoMLRequest> requests, CancellationToken ct)
    {
        var pedidos = new List<PedidoMLDto>();

        foreach (var req in requests)
        {
            var billing = await ventasService.ObtenerBillingInfoAsync(req.VentaDetalle.VentaMeliId, req.CuentaId, ct);
            req.Pedido.oCompra.BillingInfo = billing;
            if (req.Pedido.oCompra.BillingInfo != null)
                req.Pedido.oCompra.BillingInfo.VentaMeliId = req.VentaDetalle.VentaMeliId;

            await CompletarDatosEnvioAsync(req, ct);

            req.Pedido.IdPedido = await ObtenerPedidoIdAsync(req.VentaDetalle.VentaMeliId, ct) ?? 0;
            req.Pedido.Erp = PaljetErpNormalizer.Normalizar(req.Pedido.Erp);
            req.Pedido.oCompra.Fecha = NormalizarFechaParaAndretich(req.Pedido.oCompra.Fecha);

            pedidos.Add(req.Pedido);
        }

        return pedidos;
    }

    private async Task CompletarDatosEnvioAsync(ProcesarPedidoMLRequest req, CancellationToken ct)
    {
        try
        {
            var envio = await ventasService.ObtenerEnvioDespachoAsync(req.VentaDetalle.VentaMeliId, req.CuentaId, ct);
            if (envio == null) return;

            req.Pedido.oCompra.MetodoEnvio = envio.ShippingOption?.Name ?? envio.TrackingMethod;
            req.Pedido.oCompra.TipoEntrega = TraducirTipoLogistico(envio.LogisticType, envio.Tags);
            req.Pedido.oCompra.Shipment = envio.Id?.ToString();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "No se pudo obtener el envío de la venta {VentaMeliId}", req.VentaDetalle.VentaMeliId);
        }
    }

    private static string? TraducirTipoLogistico(string? logisticType, List<string>? tags)
    {
        if (string.IsNullOrWhiteSpace(logisticType)) return null;

        return logisticType.ToLowerInvariant() switch
        {
            "fulfillment" => "FULL",
            "self_service" => tags != null && tags.Contains("turbo") ? "Turbo" : "Flex",
            "cross_docking" => "Colecta",
            "xd_drop_off" => "Places",
            "drop_off" => "Correo y Puntos de Despacho",
            "default" => "Acordar con el comprador",
            "custom" => "Envío propio",
            "dropshipping" => "Dropshipping",
            _ => logisticType
        };
    }

    private static string NormalizarFechaParaAndretich(string? fecha)
    {
        if (string.IsNullOrWhiteSpace(fecha))
            return DateTime.Now.ToString("dd/MM/yyyy, HH:mm");

        if (DateTime.TryParse(fecha, out var dt))
            return dt.ToString("dd/MM/yyyy, HH:mm");

        return fecha;
    }

    private async Task<int?> ObtenerPedidoIdAsync(long ventaMeliId, CancellationToken ct)
    {
        await using var conn = connectionFactory.Create();
        await conn.OpenAsync(ct);

        using var cmd = new SqlCommand(@"
            SELECT p.Observaciones
            FROM Ventas_MercadoLibre v
            INNER JOIN Pedidos p ON v.Id = p.VentaId
            INNER JOIN TiposProcesamiento tp ON p.TipoProcesamientoId = tp.Id
            WHERE v.VentaMeliId = @VentaMeliId AND tp.Nombre = 'PALJET'",
            conn);
        cmd.Parameters.AddWithValue("@VentaMeliId", ventaMeliId);

        var paljetIds = new List<int>();
        using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var obs = reader["Observaciones"]?.ToString();
            if (!string.IsNullOrEmpty(obs))
            {
                var match = System.Text.RegularExpressions.Regex.Match(obs, @"PedidoId Paljet:\s*(\d+)");
                if (match.Success && int.TryParse(match.Groups[1].Value, out var cprId))
                    paljetIds.Add(cprId);
            }
        }

        logger.LogInformation("ObtenerPedidoIdAsync VentaMeliId={VentaMeliId} → PaljetIds=[{Ids}]",
            ventaMeliId, string.Join(",", paljetIds));

        return paljetIds.Distinct().Count() == 1 ? paljetIds[0] : null;
    }

    private async Task<List<GenerarRemitoMLResultado>> EnviarYProcesarRemitosAsync(
        List<PedidoMLDto> pedidos,
        List<ProcesarPedidoMLRequest> requests,
        int idUsuario,
        string usuarioLogueado,
        int accountId)
    {
        // CancellationToken.None a partir de acá: cancelar una llamada en vuelo a Andretich/Paljet
        // puede dejar un remito creado en Paljet sin registrar en Bambuk.
        var ct = CancellationToken.None;

        if (configuration.GetValue<bool>("Workers:DryRun"))
        {
            logger.LogWarning("[DRY RUN] Se omite la llamada a Andretich. Ventas que se habrían procesado: {Ventas}",
                string.Join(", ", requests.Select(r => r.VentaDetalle.VentaMeliId)));
            return requests.Select(r => new GenerarRemitoMLResultado
            {
                VentaMeliId = r.VentaDetalle.VentaMeliId.ToString(),
                EstadoProceso = "[DRY RUN] No se llamó a Andretich"
            }).ToList();
        }

        var pedidosFull = pedidos.Where(p => string.Equals(p.oCompra.TipoEntrega, "FULL", StringComparison.OrdinalIgnoreCase)).ToList();
        var pedidosResto = pedidos.Where(p => !string.Equals(p.oCompra.TipoEntrega, "FULL", StringComparison.OrdinalIgnoreCase)).ToList();

        var resultados = new List<GenerarRemitoMLResultado>();
        var requestsInciertas = new List<ProcesarPedidoMLRequest>();
        string? primerErrorIncierto = null;

        foreach (var (lote, puntoVenta, etiqueta) in new[] { (pedidosFull, 57, " FULL"), (pedidosResto, 0, "") })
        {
            if (lote.Count == 0) continue;

            List<AndretichGenerarRemitoMLResponse> respuesta;
            try
            {
                respuesta = await andretichService.GenerarRemitosMLAsync(lote, usuarioLogueado, accountId, puntoVenta, ct)
                    ?? throw new InvalidOperationException($"Error al generar remitos{etiqueta} en Andretich.");
            }
            catch (Exception ex) when (ClasificadorErrorRemito.EsResultadoIncierto(ex))
            {
                var requestsDelLote = requests.Where(r => lote.Contains(r.Pedido)).ToList();
                throw new RemitoResultadoInciertoException([.. requestsInciertas, .. requestsDelLote], resultados, ex);
            }

            var respuestasInciertas = respuesta.Where(r => ClasificadorErrorRemito.EsErrorAndretichIncierto(r.Error)).ToList();
            foreach (var r in respuestasInciertas)
            {
                primerErrorIncierto ??= r.Error;
                var req = requests.FirstOrDefault(x => x.VentaDetalle.VentaMeliId == r.VentaMeliId);
                if (req is not null)
                    requestsInciertas.Add(req);
            }

            resultados.AddRange(await ProcesarRespuestasAndretichAsync(
                respuesta.Except(respuestasInciertas).ToList(), requests, idUsuario, usuarioLogueado, ct));
        }

        if (requestsInciertas.Count > 0)
            throw new RemitoResultadoInciertoException(requestsInciertas, resultados, new Exception(primerErrorIncierto));

        return resultados;
    }

    private async Task<List<GenerarRemitoMLResultado>> ProcesarRespuestasAndretichAsync(
        List<AndretichGenerarRemitoMLResponse> resultList,
        List<ProcesarPedidoMLRequest> requests,
        int idUsuario,
        string usuarioLogueado,
        CancellationToken ct)
    {
        logger.LogInformation("Andretich devolvió {Count} resultado(s)", resultList.Count);
        for (var idx = 0; idx < resultList.Count; idx++)
        {
            var r = resultList[idx];
            logger.LogInformation(
                "[{Idx}] VentaMeliId={VentaMeliId} NroPedido={NroPedido} CprId={CprId} Error={Error} SkusProcesados=[{Skus}] MapeoCompuestos={Mapeo}",
                idx, r.VentaMeliId, r.NroPedido, r.CprId, r.Error,
                string.Join(",", r.SkusProcesados ?? []),
                r.MapeoCompuestos == null ? "null" : string.Join(";", r.MapeoCompuestos.Select(kv => $"{kv.Key}:[{string.Join(",", kv.Value)}]")));
        }

        var resultados = new List<GenerarRemitoMLResultado>();

        foreach (var result in resultList)
        {
            string? nroRemito = null;
            int? remitoId = null;
            var ventaMeliIdStr = result.VentaMeliId?.ToString();
            var erroresPost = new List<string>();

            try
            {
                if (result.Error != null)
                {
                    resultados.Add(new GenerarRemitoMLResultado { VentaMeliId = ventaMeliIdStr, Error = result.Error });
                    continue;
                }

                nroRemito = result.NroPedido;
                remitoId = result.CprId;

                var req = requests.FirstOrDefault(r => r.VentaDetalle.VentaMeliId == result.VentaMeliId);
                if (req == null)
                {
                    resultados.Add(new GenerarRemitoMLResultado
                    {
                        VentaMeliId = ventaMeliIdStr,
                        NroRemito = nroRemito,
                        EstadoProceso = "Generado con errores críticos",
                        Error = "No se encontraron los datos de venta o pedido relacionados",
                        Advertencia = "El remito fue creado exitosamente, pero no se pudieron procesar los datos relacionados"
                    });
                    continue;
                }

                var skusOriginales = req.Pedido.oDetalleCompra
                    .Select(d => d.CodArt?.Trim())
                    .Where(s => !string.IsNullOrEmpty(s))
                    .Distinct()
                    .Select(s => s!)
                    .ToList();

                try
                {
                    await GuardarDetalleRemitoAsync(
                        req.VentaDetalle, remitoId, nroRemito,
                        result.SkusProcesados ?? [], skusOriginales,
                        result.MapeoCompuestos ?? [], usuarioLogueado, req.SellerId, ct);
                }
                catch (Exception ex)
                {
                    erroresPost.Add($"{ErrorGuardarDetalle}: {ex.Message}");
                    logger.LogError(ex, "Error al guardar detalle remito ML {VentaId}", result.VentaMeliId);
                }

                try
                {
                    await RegistrarMovimientoAsync(idUsuario, nroRemito, req.Pedido.oCompra.EsUnificada, ct);
                }
                catch (Exception ex)
                {
                    erroresPost.Add($"Error al registrar auditoría: {ex.Message}");
                    logger.LogError(ex, "Error al registrar auditoría remito ML {NroRemito}", nroRemito);
                }

                await ventasService.AgregarNotaVentaAsync(req.VentaDetalle.VentaMeliId, req.CuentaId, $"R {nroRemito}", ct);

                if (result.RemitoExistente && erroresPost.Count == 0)
                {
                    logger.LogWarning("Andretich devolvió el remito existente {NroRemito} para la venta {VentaMeliId} (no se creó uno nuevo en Paljet).",
                        nroRemito, result.VentaMeliId);
                    var comprobante = remitoId.HasValue ? await ObtenerComprobanteSeguroAsync(remitoId.Value, ct) : null;
                    resultados.Add(CrearResultadoRemitoExistente(ventaMeliIdStr, nroRemito, comprobante));
                    continue;
                }

                resultados.Add(erroresPost.Count > 0
                    ? new GenerarRemitoMLResultado
                    {
                        VentaMeliId = ventaMeliIdStr,
                        NroRemito = nroRemito,
                        EstadoProceso = "Generado con errores posteriores",
                        Errores = erroresPost,
                        Advertencia = "El remito fue creado exitosamente, pero ocurrieron errores en el post-procesamiento"
                    }
                    : new GenerarRemitoMLResultado
                    {
                        VentaMeliId = ventaMeliIdStr,
                        NroRemito = nroRemito,
                        EstadoProceso = "Completado"
                    });
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error crítico en post-procesamiento remito ML {NroRemito}. StackTrace: {Stack}", nroRemito, ex.StackTrace);
                resultados.Add(!string.IsNullOrEmpty(nroRemito)
                    ? new GenerarRemitoMLResultado
                    {
                        VentaMeliId = ventaMeliIdStr,
                        NroRemito = nroRemito,
                        EstadoProceso = "Generado con errores críticos",
                        Error = $"Error crítico durante post-procesamiento: {ex.Message}",
                        Advertencia = "El remito fue creado exitosamente, pero el proceso posterior falló completamente"
                    }
                    : new GenerarRemitoMLResultado
                    {
                        VentaMeliId = ventaMeliIdStr,
                        Error = $"Error general en procesamiento: {ex.Message}"
                    });
            }
        }

        return resultados;
    }

    private async Task GuardarDetalleRemitoAsync(
        VentaDetalleMLDto venta,
        int? remitoId,
        string? nroRemito,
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

        await using var sqlConn = connectionFactory.Create();
        await sqlConn.OpenAsync(ct);

        using var transaction = sqlConn.BeginTransaction();
        try
        {
            int ventaDbId;
            using (var cmd = new SqlCommand("SELECT Id FROM Ventas_MercadoLibre WHERE VentaMeliId = @VentaMeliId", sqlConn, transaction))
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
                        sqlConn, transaction);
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
            using (var cmd = new SqlCommand("SELECT Id FROM TiposProcesamiento WHERE Nombre = 'PALJET' AND Activo = 1", sqlConn, transaction))
            {
                var result = await cmd.ExecuteScalarAsync(ct)
                    ?? throw new InvalidOperationException("Tipo de procesamiento 'PALJET' no encontrado o inactivo.");
                tipoProcesamientoId = (int)result;
            }

            var guardarOrdenes = await ColumnaOrdenesMLExisteAsync(sqlConn, transaction, ct);

            int remitoDbId;
            using (var cmd = new SqlCommand(guardarOrdenes
                ? @"INSERT INTO Remitos (VentaId, TipoProcesamientoId, NroRemito, UsuarioCreacion, Observaciones, OrdenesML)
                    OUTPUT INSERTED.Id
                    VALUES (@VentaId, @TipoProcesamientoId, @NroRemito, @UsuarioCreacion, @Observaciones, @OrdenesML)"
                : @"INSERT INTO Remitos (VentaId, TipoProcesamientoId, NroRemito, UsuarioCreacion, Observaciones)
                    OUTPUT INSERTED.Id
                    VALUES (@VentaId, @TipoProcesamientoId, @NroRemito, @UsuarioCreacion, @Observaciones)",
                sqlConn, transaction))
            {
                cmd.Parameters.AddWithValue("@VentaId", ventaDbId);
                cmd.Parameters.AddWithValue("@TipoProcesamientoId", tipoProcesamientoId);
                cmd.Parameters.AddWithValue("@NroRemito", (object?)nroRemito ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@UsuarioCreacion", usuarioLogueado);
                cmd.Parameters.AddWithValue("@Observaciones", remitoId.HasValue ? $"RemitoId Paljet: {remitoId.Value}" : DBNull.Value);
                if (guardarOrdenes)
                    cmd.Parameters.AddWithValue("@OrdenesML", ControlCarritoRemitoML.SerializarOrdenes(venta.ObtenerIdsGrupo()));
                remitoDbId = (int)await cmd.ExecuteScalarAsync(ct)!;
            }

            using (var cmd = new SqlCommand(@"
                INSERT INTO Remitos_Procesamiento_Paljet (RemitoId, SkusProcesados, DiferenciaSkus, DetalleSkuCompuestos)
                VALUES (@RemitoId, @SkusProcesados, @DiferenciaSkus, @DetalleSkuCompuestos)",
                sqlConn, transaction))
            {
                cmd.Parameters.AddWithValue("@RemitoId", remitoDbId);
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

    // Solo se cachea el "sí": si la columna todavía no existe se vuelve a consultar en cada intento,
    // así el cambio toma efecto apenas se corre el script sin reiniciar el worker.
    private static volatile bool _columnaOrdenesMLExiste;

    private static async Task<bool> ColumnaOrdenesMLExisteAsync(SqlConnection conn, SqlTransaction? transaction, CancellationToken ct)
    {
        if (_columnaOrdenesMLExiste)
            return true;

        using var cmd = new SqlCommand("SELECT COL_LENGTH('dbo.Remitos', 'OrdenesML')", conn, transaction);
        var resultado = await cmd.ExecuteScalarAsync(ct);
        _columnaOrdenesMLExiste = resultado is not null and not DBNull;
        return _columnaOrdenesMLExiste;
    }

    private Task RegistrarMovimientoAsync(int idUsuario, string? nroRemito, bool esUnificada, CancellationToken ct) =>
        RegistrarMovimientoTextoAsync(
            idUsuario,
            esUnificada ? $"Generó remito unificado ML: {nroRemito}" : $"Generó remito ML: {nroRemito}",
            ct);

    private async Task RegistrarMovimientoTextoAsync(int idUsuario, string mensaje, CancellationToken ct)
    {
        await using var sqlConn = connectionFactory.Create();
        await sqlConn.OpenAsync(ct);

        using var cmd = new SqlCommand(
            "INSERT INTO Movimientos (Fecha, Movimiento, IdUsuario) VALUES (@Fecha, @Movimiento, @IdUsuario)",
            sqlConn);
        cmd.Parameters.AddWithValue("@Fecha", DateTime.Now);
        cmd.Parameters.AddWithValue("@Movimiento", mensaje);
        cmd.Parameters.AddWithValue("@IdUsuario", idUsuario);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
