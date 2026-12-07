using BambukWorkerML.Domain.Dtos.MercadoLibre.Pedidos;
using BambukWorkerML.Domain.Dtos.MercadoLibre.Ventas;
using BambukWorkerML.Infrastructure.MercadoLibre.Models;
using System.Text.Json;

namespace BambukWorkerML.Infrastructure.MercadoLibre.Ventas;

public partial class MercadoLibreVentasService
{
    public async Task<BillingInfoMLDto?> ObtenerBillingInfoAsync(long ventaMeliId, int idCuenta, CancellationToken cancellationToken = default)
    {
        var token = await ObtenerTokenAsync(idCuenta, cancellationToken);
        var billingDetalle = await ObtenerBillingInfoDetalleAsync(ventaMeliId, token, cancellationToken);

        if (billingDetalle.Resultado != "OK" || billingDetalle.BillingInfoResponse == null)
            return null;

        var b = billingDetalle.BillingInfoResponse;
        return new BillingInfoMLDto
        {
            VentaMeliId = ventaMeliId,
            Site_id = b.SiteId,
            Buyer = b.Buyer,
            Seller = b.Seller
        };
    }

    private async Task<DetallesVentaMLBillingInfoDto> ObtenerBillingInfoDetalleAsync(long ventaMeliId, string token, CancellationToken ct)
    {
        try
        {
            using var orderReq = new HttpRequestMessage(HttpMethod.Get, $"orders/{ventaMeliId}");
            orderReq.Headers.Add("Authorization", $"Bearer {token}");
            using var orderResp = await httpClient.SendAsync(orderReq, ct);
            orderResp.EnsureSuccessStatusCode();

            var orderJson = await orderResp.Content.ReadAsStringAsync(ct);
            var orderData = JsonSerializer.Deserialize<JsonElement>(orderJson, _jsonOptions);

            if (!orderData.TryGetProperty("buyer", out var buyerEl) ||
                !buyerEl.TryGetProperty("billing_info", out var billingInfoEl) ||
                !billingInfoEl.TryGetProperty("id", out var billingIdEl))
            {
                return new DetallesVentaMLBillingInfoDto { Resultado = "ERROR", Mensaje = $"No se encontró billing_info_id en el pedido {ventaMeliId}" };
            }

            var billingInfoId = billingIdEl.GetString();
            if (string.IsNullOrEmpty(billingInfoId))
                return new DetallesVentaMLBillingInfoDto { Resultado = "ERROR", Mensaje = $"No se encontró billing_info_id en el pedido {ventaMeliId}" };

            var siteId = _settings.Site;
            using var billingReq = new HttpRequestMessage(HttpMethod.Get, $"https://api.mercadolibre.com/orders/billing-info/{siteId}/{billingInfoId}");
            billingReq.Headers.Add("Authorization", $"Bearer {token}");
            using var billingResp = await httpClient.SendAsync(billingReq, ct);
            billingResp.EnsureSuccessStatusCode();

            var billingJson = await billingResp.Content.ReadAsStringAsync(ct);
            var raw = JsonSerializer.Deserialize<MlBillingInfoRaw>(billingJson, _jsonOptions);

            return new DetallesVentaMLBillingInfoDto
            {
                Resultado = "OK",
                Mensaje = "Datos de facturación obtenidos exitosamente",
                BillingInfoResponse = raw == null ? null : new DetallesVentaMLBillingDto
                {
                    VentaMeliId = ventaMeliId,
                    SiteId = raw.SiteId,
                    Buyer = raw.Buyer == null ? null : new DetallesVentaMLBillingBuyerDto
                    {
                        CustId = raw.Buyer.CustId,
                        BillingInfo = raw.Buyer.BillingInfo == null ? null : new DetallesVentaMLBillingDetailsDto
                        {
                            Name = raw.Buyer.BillingInfo.Name,
                            LastName = raw.Buyer.BillingInfo.LastName,
                            Identification = raw.Buyer.BillingInfo.Identification == null ? null : new DetallesVentaMLIdentificationDto
                            {
                                Type = raw.Buyer.BillingInfo.Identification.Type,
                                Number = raw.Buyer.BillingInfo.Identification.Number
                            },
                            Taxes = raw.Buyer.BillingInfo.Taxes?.TaxpayerType == null ? null : new DetallesVentaMLTaxesDto
                            {
                                TaxpayerType = new DetallesVentaMLTaxpayerTypeDto
                                {
                                    Id = raw.Buyer.BillingInfo.Taxes.TaxpayerType.Id,
                                    Description = raw.Buyer.BillingInfo.Taxes.TaxpayerType.Description
                                }
                            },
                            Address = raw.Buyer.BillingInfo.Address == null ? null : new DetallesVentaMLAddressBillingDto
                            {
                                StreetName = raw.Buyer.BillingInfo.Address.StreetName,
                                StreetNumber = raw.Buyer.BillingInfo.Address.StreetNumber,
                                CityName = raw.Buyer.BillingInfo.Address.CityName,
                                ZipCode = raw.Buyer.BillingInfo.Address.ZipCode,
                                CountryId = raw.Buyer.BillingInfo.Address.CountryId
                            }
                        }
                    },
                    Seller = raw.Seller == null ? null : new DetallesVentaMLBillingSellerDto { CustId = raw.Seller.CustId }
                }
            };
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Error al obtener billing info para orden {VentaMeliId}", ventaMeliId);
            return new DetallesVentaMLBillingInfoDto { Resultado = "ERROR", Mensaje = ex.Message };
        }
    }
}
