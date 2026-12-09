using BambukWorkerML.Domain.Dtos.MercadoLibre.Ventas;
using BambukWorkerML.Infrastructure.MercadoLibre.Models;
using System.Text.Json;

namespace BambukWorkerML.Infrastructure.MercadoLibre.Ventas;

public partial class MercadoLibreVentasService
{
    public async Task<VentaMLDto?> ObtenerVentaAsync(long ventaMeliId, int idCuenta, CancellationToken ct = default)
    {
        var token = await ObtenerTokenAsync(idCuenta, ct);
        using var req = new HttpRequestMessage(HttpMethod.Get, $"orders/{ventaMeliId}");
        req.Headers.Add("Authorization", $"Bearer {token}");
        var resp = await httpClient.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return null;

        var json = await resp.Content.ReadAsStringAsync(ct);
        var raw = JsonSerializer.Deserialize<MlOrderRaw>(json, _jsonOptions);
        if (raw is null) return null;

        return new VentaMLDto
        {
            Id = raw.Id,
            Status = raw.Status,
            TotalAmount = raw.TotalAmount,
            DateCreated = raw.DateCreated,
            Buyer = raw.Buyer == null ? null : new VentaMLBuyerDto
            {
                Id = raw.Buyer.Id,
                Nickname = raw.Buyer.Nickname
            },
            EnvioDetalle = raw.Shipping == null ? null : new VentaMLEnvioDetalleDto
            {
                SenderId = raw.Shipping.SenderId ?? 0
            },
            OrderItems = raw.OrderItems?.Select(i => new VentaMLOrderItemDto
            {
                Quantity = i.Quantity,
                UnitPrice = i.FullUnitPrice != 0 ? i.FullUnitPrice : i.UnitPrice,
                Item = i.Item == null ? null : new VentaMLItemDto
                {
                    Id = i.Item.Id,
                    Title = i.Item.Title,
                    SellerSku = i.Item.SellerSku
                }
            }).ToList() ?? []
        };
    }
}
