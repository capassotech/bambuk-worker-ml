using BambukWorkerML.Interfaces;
using BambukWorkerML.Infrastructure.MercadoLibre;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace BambukWorkerML.Infrastructure.MercadoLibre.Ventas;

public partial class MercadoLibreVentasService(
    HttpClient httpClient,
    IOptions<MercadoLibreSettings> settings,
    IMercadoLibreTokenProvider tokenProvider,
    ILogger<MercadoLibreVentasService> logger) : IMercadoLibreVentasService
{
    private readonly MercadoLibreSettings _settings = settings.Value;

    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    private Task<string> ObtenerTokenAsync(int idCuenta, CancellationToken ct) =>
        tokenProvider.ObtenerTokenAsync(idCuenta, ct);
}
