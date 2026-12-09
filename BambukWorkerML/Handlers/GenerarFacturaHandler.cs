using BambukWorkerML.Domain.Dtos.MercadoLibre.Facturas;
using BambukWorkerML.Infrastructure.Facturas;
using BambukWorkerML.Persistence.Entities;
using System.Text.Json;

namespace BambukWorkerML.Handlers;

public class GenerarFacturaHandler(
    GenerarFacturaMLService facturaService,
    ILogger<GenerarFacturaHandler> logger)
{
    public async Task<GenerarFacturaMLResultado> EjecutarAsync(Job job, CancellationToken ct)
    {
        var payload = JsonSerializer.Deserialize<GenerarFacturaJobPayload>(job.Payload)
            ?? throw new InvalidOperationException($"No se pudo deserializar el payload del job {job.Id}.");

        logger.LogInformation(
            "Handler GenerarFactura: job {JobId}, usuario {Usuario}, venta {VentaMeliId}",
            job.Id, payload.UsuarioLogueado, payload.VentaMeliId);

        return await facturaService.GenerarAsync(
            payload.VentaMeliId,
            payload.IdCuenta,
            payload.IdUsuario,
            payload.UsuarioLogueado,
            payload.ClienteNombre,
            ct);
    }
}

public class GenerarFacturaJobPayload
{
    public long VentaMeliId { get; set; }
    public int IdCuenta { get; set; }
    public int IdUsuario { get; set; }
    public string UsuarioLogueado { get; set; } = string.Empty;
    public string ClienteNombre { get; set; } = string.Empty;
}
