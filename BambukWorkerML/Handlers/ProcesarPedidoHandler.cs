using BambukWorkerML.Domain.Dtos.MercadoLibre.Pedidos;
using BambukWorkerML.Infrastructure.Pedidos;
using BambukWorkerML.Persistence.Entities;
using System.Text.Json;

namespace BambukWorkerML.Handlers;

public class ProcesarPedidoHandler(
    ProcesarPedidoMLService pedidoService,
    ILogger<ProcesarPedidoHandler> logger)
{
    public async Task<List<ProcesarPedidoMLResultado>> EjecutarAsync(Job job, CancellationToken ct)
    {
        var payload = JsonSerializer.Deserialize<ProcesarPedidoJobPayload>(job.Payload)
            ?? throw new InvalidOperationException($"No se pudo deserializar el payload del job {job.Id}.");

        logger.LogInformation(
            "Handler ProcesarPedido: job {JobId}, usuario {Usuario}, {Count} venta(s)",
            job.Id, payload.UsuarioLogueado, payload.Requests.Count);

        return await pedidoService.ProcesarAsync(
            payload.Requests,
            payload.IdUsuario,
            payload.UsuarioLogueado,
            ct);
    }
}

public class ProcesarPedidoJobPayload
{
    public List<ProcesarPedidoMLRequest> Requests { get; set; } = [];
    public int IdUsuario { get; set; }
    public string UsuarioLogueado { get; set; } = string.Empty;
}
