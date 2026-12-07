using System.Text;
using System.Text.Json;

namespace BambukWorkerML.Infrastructure.MercadoLibre.Ventas;

public partial class MercadoLibreVentasService
{
    public async Task<bool> AgregarNotaVentaAsync(long ventaMeliId, int idCuenta, string nota, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(nota))
            return false;

        try
        {
            var token = await ObtenerTokenAsync(idCuenta, cancellationToken);

            using var req = new HttpRequestMessage(HttpMethod.Post, $"orders/{ventaMeliId}/notes")
            {
                Content = new StringContent(JsonSerializer.Serialize(new { note = nota }), Encoding.UTF8, "application/json")
            };
            req.Headers.Add("Authorization", $"Bearer {token}");

            using var resp = await httpClient.SendAsync(req, cancellationToken);
            if (resp.IsSuccessStatusCode)
            {
                logger.LogInformation("Nota '{Nota}' agregada a la venta ML {VentaMeliId}", nota, ventaMeliId);
                return true;
            }

            var body = await resp.Content.ReadAsStringAsync(cancellationToken);
            logger.LogWarning("No se pudo agregar la nota '{Nota}' a la venta ML {VentaMeliId}. Status: {Status}. Respuesta: {Body}",
                nota, ventaMeliId, (int)resp.StatusCode, body);
            return false;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Error agregando la nota '{Nota}' a la venta ML {VentaMeliId}", nota, ventaMeliId);
            return false;
        }
    }
}
