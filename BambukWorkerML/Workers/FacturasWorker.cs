using BambukWorkerML.Persistence.Entities;
using BambukWorkerML.Services;

namespace BambukWorkerML.Workers;

public class FacturasWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<FacturasWorker> logger) : BackgroundService
{
    private static readonly TimeSpan PollingInterval = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("FacturasWorker iniciado");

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
                logger.LogError(ex, "Error inesperado en FacturasWorker");
                await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);
            }
        }

        logger.LogInformation("FacturasWorker detenido");
    }

    private async Task ProcesarProximoJobAsync(CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var claimService = scope.ServiceProvider.GetRequiredService<JobClaimService>();

        var job = await claimService.ClaimAsync(JobTipo.GenerarFactura, ct);

        if (job is null)
        {
            await Task.Delay(PollingInterval, ct);
            return;
        }

        logger.LogInformation("Procesando job {JobId} - GenerarFactura para venta {VentaMeliId}", job.Id, job.VentaMeliId);

        try
        {
            await claimService.CompletarAsync(job.Id, ct);
        }
        catch (Exception ex)
        {
            await claimService.FallarAsync(job.Id, ex.Message, ct);
        }
    }
}
