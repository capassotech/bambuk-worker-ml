using BambukWorkerML.Handlers;
using BambukWorkerML.Persistence.Entities;
using BambukWorkerML.Services;

namespace BambukWorkerML.Workers;

public class RemitosWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<RemitosWorker> logger) : BackgroundService
{
    private static readonly TimeSpan PollingInterval = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("RemitosWorker iniciado");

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
                logger.LogError(ex, "Error inesperado en RemitosWorker");
                await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);
            }
        }

        logger.LogInformation("RemitosWorker detenido");
    }

    private async Task ProcesarProximoJobAsync(CancellationToken ct)
    {
        // Scope por job para que el DbContext no acumule estado entre iteraciones
        await using var scope = scopeFactory.CreateAsyncScope();
        var claimService = scope.ServiceProvider.GetRequiredService<JobClaimService>();
        var notifier = scope.ServiceProvider.GetRequiredService<BambukApiNotifier>();

        var job = await claimService.ClaimAsync(JobTipo.GenerarRemito, ct);

        if (job is null)
        {
            await Task.Delay(PollingInterval, ct);
            return;
        }

        logger.LogInformation("Procesando job {JobId} - GenerarRemito para venta {VentaMeliId}", job.Id, job.VentaMeliId);

        try
        {
            var handler = scope.ServiceProvider.GetRequiredService<GenerarRemitoHandler>();
            var resultados = await handler.EjecutarAsync(job, ct);

            await claimService.CompletarAsync(job.Id, ct);

            await notifier.NotificarJobCompletadoAsync(job.Id, job.Tipo, job.VentaMeliId!, resultados, ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error procesando job {JobId}", job.Id);
            await claimService.FallarAsync(job.Id, ex.Message, ct);
        }
    }
}
