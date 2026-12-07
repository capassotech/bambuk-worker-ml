using System.Net;

namespace BambukWorkerML.Infrastructure.Andretich;

/// <summary>Respuesta no exitosa de ServiciosAndretichAPI, con el código HTTP para poder clasificar el error.</summary>
public class AndretichHttpException(string url, HttpStatusCode statusCode, string? body)
    : Exception($"ServiciosAndretichAPI respondió {(int)statusCode} ({statusCode}) en {url}. {body}")
{
    public HttpStatusCode StatusCode { get; } = statusCode;

    /// <summary>
    /// 5xx: el error ocurrió del lado de Andretich o de un proxy (timeout de gateway, caída a mitad del proceso):
    /// no se puede saber si el remito llegó a crearse en Paljet.
    /// </summary>
    public bool EsResultadoIncierto => (int)StatusCode >= 500;
}
