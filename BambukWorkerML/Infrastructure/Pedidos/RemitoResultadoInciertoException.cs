using BambukWorkerML.Domain.Dtos.MercadoLibre.Pedidos;
using BambukWorkerML.Infrastructure.Andretich;

namespace BambukWorkerML.Infrastructure.Pedidos;

/// <summary>
/// La llamada a Andretich falló de una forma en la que no se puede saber si Paljet llegó a crear el remito
/// (timeout, 5xx, conexión cortada después de enviar).
/// </summary>
public class RemitoResultadoInciertoException(
    List<ProcesarPedidoMLRequest> requests,
    List<GenerarRemitoMLResultado> resultadosPrevios,
    Exception inner)
    : Exception("No se pudo confirmar si el remito se generó en Paljet.", inner)
{
    public List<ProcesarPedidoMLRequest> Requests { get; } = requests;
    public List<GenerarRemitoMLResultado> ResultadosPrevios { get; } = [.. resultadosPrevios];
}

/// <summary>Clasifica los errores de la llamada a Andretich según si el remito pudo haberse creado igual.</summary>
public static class ClasificadorErrorRemito
{
    public static bool EsResultadoIncierto(Exception ex) => ex switch
    {
        AndretichHttpException http => http.EsResultadoIncierto,
        OperationCanceledException => true,
        HttpRequestException req => req.HttpRequestError is not (
            HttpRequestError.NameResolutionError or
            HttpRequestError.ConnectionError or
            HttpRequestError.SecureConnectionError or
            HttpRequestError.ProxyTunnelError),
        System.Text.Json.JsonException => true,
        _ => false
    };

    public static bool EsErrorAndretichIncierto(string? error) =>
        !string.IsNullOrEmpty(error) &&
        (error.Contains("HttpClient.Timeout", StringComparison.OrdinalIgnoreCase) ||
         error.Contains("task was canceled", StringComparison.OrdinalIgnoreCase) ||
         error.Contains("request was canceled", StringComparison.OrdinalIgnoreCase));
}
