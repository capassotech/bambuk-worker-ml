using System.Text;
using System.Text.Json;

namespace BambukWorkerML.Services;

public class BambukApiNotifier(HttpClient httpClient, ILogger<BambukApiNotifier> logger)
{
    public async Task NotificarJobCompletadoAsync(Guid jobId, string tipo, string ventaMeliId, object resultado, CancellationToken ct = default)
    {
        var payload = new
        {
            jobId,
            tipo,
            ventaMeliId,
            resultado
        };

        var json = JsonSerializer.Serialize(payload, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        var content = new StringContent(json, Encoding.UTF8, "application/json");

        try
        {
            var response = await httpClient.PostAsync("/internal/job-completado", content, ct);
            response.EnsureSuccessStatusCode();
            logger.LogInformation("Notificación enviada a bambuk-api para job {JobId}", jobId);
        }
        catch (Exception ex)
        {
            // No tirar excepción — el job ya completó, la notificación es best-effort
            logger.LogWarning(ex, "No se pudo notificar a bambuk-api para job {JobId}. El resultado ya está en la BD.", jobId);
        }
    }
}
