namespace BambukWorkerML.Infrastructure;

/// <summary>
/// HTTP client hacia ServiciosAndretichAPI (façade de Paljet ERP).
/// Se configura en Program.cs con la base URL y credenciales Basic Auth.
/// </summary>
public class ServiciosAndretichClient(HttpClient httpClient, ILogger<ServiciosAndretichClient> logger)
{
    // TODO: agregar métodos a medida que se implementen los handlers
    // Ejemplo:
    // public Task<GenerarRemitoResponse> GenerarRemitoAsync(GenerarRemitoRequest request, CancellationToken ct) { ... }
    // public Task<GenerarFacturaResponse> GenerarFacturaAsync(GenerarFacturaRequest request, CancellationToken ct) { ... }
}
