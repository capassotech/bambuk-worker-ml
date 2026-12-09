using System.Text.Json;
using System.Text.Json.Serialization;

namespace BambukWorkerML.Infrastructure.MercadoLibre.Ventas;

public partial class MercadoLibreVentasService
{
    public async Task<List<long>> ObtenerOrdenesCarritoAsync(long packId, int idCuenta, CancellationToken ct = default)
    {
        var token = await ObtenerTokenAsync(idCuenta, ct);

        using var req = new HttpRequestMessage(HttpMethod.Get, $"packs/{packId}");
        req.Headers.Add("Authorization", $"Bearer {token}");
        using var resp = await httpClient.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode)
            throw new HttpRequestException(
                $"Mercado Libre respondió {(int)resp.StatusCode} al consultar el carrito {packId}.", null, resp.StatusCode);

        var json = await resp.Content.ReadAsStringAsync(ct);
        var pack = JsonSerializer.Deserialize<MlPackRaw>(json, _jsonOptions);
        var ordenes = pack?.Orders?.Select(o => o.Id ?? 0).Where(id => id > 0).Distinct().ToList() ?? [];

        if (ordenes.Count == 0)
            throw new InvalidOperationException($"Mercado Libre no devolvió las órdenes del carrito {packId}.");

        return ordenes;
    }

    private sealed class MlPackRaw
    {
        [JsonPropertyName("id")] public long? Id { get; set; }
        [JsonPropertyName("orders")] public List<MlPackOrderRaw>? Orders { get; set; }
    }

    private sealed class MlPackOrderRaw
    {
        [JsonPropertyName("id")] public long? Id { get; set; }
    }
}
