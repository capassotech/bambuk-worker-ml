using BambukWorkerML.Infrastructure.MercadoLibre.Models;
using System.Text.Json;

namespace BambukWorkerML.Infrastructure.MercadoLibre.Ventas;

public partial class MercadoLibreVentasService
{
    public async Task<decimal> ObtenerDescuentoCuponVentaAsync(long ventaMeliId, int idCuenta, CancellationToken ct = default)
    {
        try
        {
            var token = await ObtenerTokenAsync(idCuenta, ct);
            using var req = new HttpRequestMessage(HttpMethod.Get, $"orders/{ventaMeliId}/discounts");
            req.Headers.Add("Authorization", $"Bearer {token}");
            var resp = await httpClient.SendAsync(req, ct);

            if (!resp.IsSuccessStatusCode)
            {
                logger.LogInformation("[Descuentos] Venta {VentaMeliId} — el endpoint de descuentos devolvió {StatusCode}, se asume cupón = 0",
                    ventaMeliId, (int)resp.StatusCode);
                return 0m;
            }

            var json = await resp.Content.ReadAsStringAsync(ct);
            var discounts = JsonSerializer.Deserialize<MlDiscountsResponse>(json, _jsonOptions);

            return discounts?.Details?
                .Where(d => string.Equals(d.Type, "coupon", StringComparison.OrdinalIgnoreCase))
                .SelectMany(d => d.Items ?? [])
                .Sum(i => i.Amounts?.Seller ?? 0m) ?? 0m;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "[Descuentos] Error al obtener descuentos para venta {VentaMeliId}", ventaMeliId);
            return 0m;
        }
    }
}
