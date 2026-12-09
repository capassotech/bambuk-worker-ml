using BambukWorkerML.Handlers;
using BambukWorkerML.Persistence.Entities;
using BambukWorkerML.Services;

namespace BambukWorkerML.Workers;

public class PedidosWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<PedidosWorker> logger) : BackgroundService
{
    private static readonly TimeSpan PollingInterval = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("PedidosWorker iniciado");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcesarProximoJobAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error inesperado en PedidosWorker");
                await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);
            }
        }

        logger.LogInformation("PedidosWorker detenido");
    }

    private async Task ProcesarProximoJobAsync(CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var claimService = scope.ServiceProvider.GetRequiredService<JobClaimService>();
        var notifier = scope.ServiceProvider.GetRequiredService<BambukApiNotifier>();

        var job = await claimService.ClaimAsync(JobTipo.ProcesarPedido, ct);

        if (job is null)
        {
            await Task.Delay(PollingInterval, ct);
            return;
        }

        logger.LogInformation("Procesando job {JobId} - ProcesarPedido para venta {VentaMeliId}", job.Id, job.VentaMeliId);

        try
        {
            var handler = scope.ServiceProvider.GetRequiredService<ProcesarPedidoHandler>();
            var resultados = await handler.EjecutarAsync(job, ct);

            await claimService.CompletarAsync(job.Id, ct);

            await notifier.NotificarJobCompletadoAsync(job.Id, job.Tipo, job.VentaMeliId, job.UsuarioId, resultados, ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error procesando job {JobId}", job.Id);
            await claimService.FallarAsync(job.Id, ex.Message, ct);
        }
    }
}
