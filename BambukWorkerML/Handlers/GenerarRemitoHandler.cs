using BambukWorkerML.Domain.Dtos.MercadoLibre.Pedidos;
using BambukWorkerML.Infrastructure.Pedidos;
using BambukWorkerML.Persistence.Entities;
using System.Text.Json;

namespace BambukWorkerML.Handlers;

/// <summary>
/// Desempaqueta el payload de un job de tipo GenerarRemito y ejecuta GenerarRemitoMLService.
/// </summary>
public class GenerarRemitoHandler(
    GenerarRemitoMLService remitoService,
    ILogger<GenerarRemitoHandler> logger)
{
    public async Task<List<GenerarRemitoMLResultado>> EjecutarAsync(Job job, CancellationToken ct)
    {
        var payload = JsonSerializer.Deserialize<GenerarRemitoJobPayload>(job.Payload)
            ?? throw new InvalidOperationException($"No se pudo deserializar el payload del job {job.Id}.");

        logger.LogInformation(
            "Handler GenerarRemito: job {JobId}, usuario {Usuario}, {Count} venta(s)",
            job.Id, payload.UsuarioLogueado, payload.Requests.Count);

        return await remitoService.GenerarAsync(
            payload.Requests,
            payload.IdUsuario,
            payload.UsuarioLogueado,
            ct);
    }
}

public class GenerarRemitoJobPayload
{
    public List<ProcesarPedidoMLRequest> Requests { get; set; } = [];
    public int IdUsuario { get; set; }
    public string UsuarioLogueado { get; set; } = string.Empty;
}
