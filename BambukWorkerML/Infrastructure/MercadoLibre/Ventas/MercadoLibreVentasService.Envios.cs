using BambukWorkerML.Domain.Dtos.MercadoLibre.Ventas;
using BambukWorkerML.Infrastructure.MercadoLibre.Models;
using System.Text.Json;

namespace BambukWorkerML.Infrastructure.MercadoLibre.Ventas;

public partial class MercadoLibreVentasService
{
    public async Task<VentaMLEnvioDetalleDto?> ObtenerEnvioDespachoAsync(long ventaMeliId, int idCuenta, CancellationToken ct = default)
    {
        var token = await ObtenerTokenAsync(idCuenta, ct);
        return await ObtenerEnvioDetalleVentaAsync(ventaMeliId, token, ct);
    }

    private async Task<VentaMLEnvioDetalleDto?> ObtenerEnvioDetalleVentaAsync(long ventaMeliId, string token, CancellationToken ct)
    {
        try
        {
            using var orderReq = new HttpRequestMessage(HttpMethod.Get, $"orders/{ventaMeliId}");
            orderReq.Headers.Add("Authorization", $"Bearer {token}");
            using var orderResp = await httpClient.SendAsync(orderReq, ct);
            if (!orderResp.IsSuccessStatusCode) return null;

            var orderJson = await orderResp.Content.ReadAsStringAsync(ct);
            var orderData = JsonSerializer.Deserialize<JsonElement>(orderJson, _jsonOptions);

            if (!orderData.TryGetProperty("shipping", out var shippingEl) ||
                !shippingEl.TryGetProperty("id", out var shipIdEl) ||
                shipIdEl.ValueKind == JsonValueKind.Null)
                return null;

            var shipmentId = shipIdEl.GetInt64();
            if (shipmentId <= 0) return null;

            var envio = await ObtenerEnvioAsync(shipmentId, token, ct);
            if (envio == null) return null;

            return new VentaMLEnvioDetalleDto
            {
                Id = envio.Id,
                Status = envio.Status,
                Substatus = envio.Substatus,
                TrackingMethod = envio.TrackingMethod ?? "Acordar entrega",
                TrackingNumber = envio.TrackingNumber,
                Type = envio.Type,
                Mode = envio.Mode,
                LogisticType = envio.LogisticType,
                OrderCost = envio.OrderCost,
                BaseCost = envio.BaseCost,
                SenderId = envio.SenderId,
                ReceiverId = envio.ReceiverId,
                DateCreated = envio.DateCreated,
                LastUpdated = envio.LastUpdated,
                Tags = envio.Tags ?? [],
                ShippingOption = envio.ShippingOption == null ? null : new VentaMLShippingOptionDto
                {
                    Id = envio.ShippingOption.Id,
                    Name = envio.ShippingOption.Name,
                    Cost = envio.ShippingOption.Cost,
                    EstimatedDeliveryTime = envio.ShippingOption.EstimatedDeliveryTime == null ? null
                        : new VentaMLEstimatedDeliveryTimeDto { Date = envio.ShippingOption.EstimatedDeliveryTime.Date }
                },
                StatusHistory = envio.StatusHistory == null ? null : new VentaMLStatusHistoryDto
                {
                    DateHandling = envio.StatusHistory.DateHandling,
                    DateReadyToShip = envio.StatusHistory.DateReadyToShip,
                    DateDelivered = envio.StatusHistory.DateDelivered,
                    DateCancelled = envio.StatusHistory.DateCancelled
                },
                ShippingItems = envio.ShippingItems?.Select(s => new VentaMLShippingItemDto
                {
                    Id = s.Id,
                    Description = s.Description,
                    Quantity = s.Quantity,
                    Dimensions = s.Dimensions
                }).ToList() ?? [],
                ReceiverAddress = envio.ReceiverAddress == null ? null : new VentaMLReceiverAddressDto
                {
                    StreetName = envio.ReceiverAddress.StreetName,
                    StreetNumber = envio.ReceiverAddress.StreetNumber,
                    ZipCode = envio.ReceiverAddress.ZipCode,
                    ReceiverName = envio.ReceiverAddress.ReceiverName,
                    ReceiverPhone = envio.ReceiverAddress.ReceiverPhone,
                    City = envio.ReceiverAddress.City == null ? null : new VentaMLAddressCityDto { Name = envio.ReceiverAddress.City.Name },
                    State = envio.ReceiverAddress.State == null ? null : new VentaMLAddressStateDto { Name = envio.ReceiverAddress.State.Name }
                },
                SenderAddress = envio.SenderAddress == null ? null : new VentaMLSenderAddressDto
                {
                    StreetName = envio.SenderAddress.StreetName,
                    StreetNumber = envio.SenderAddress.StreetNumber,
                    ZipCode = envio.SenderAddress.ZipCode,
                    City = envio.SenderAddress.City == null ? null : new VentaMLAddressCityDto { Name = envio.SenderAddress.City.Name },
                    State = envio.SenderAddress.State == null ? null : new VentaMLAddressStateDto { Name = envio.SenderAddress.State.Name }
                }
            };
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Error al obtener envío para orden {VentaMeliId}", ventaMeliId);
            return null;
        }
    }

    private async Task<MlEnvioRaw?> ObtenerEnvioAsync(long shipmentId, string token, CancellationToken ct)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, $"shipments/{shipmentId}");
            req.Headers.Add("Authorization", $"Bearer {token}");
            var resp = await httpClient.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode) return null;
            var json = await resp.Content.ReadAsStringAsync(ct);
            var envio = JsonSerializer.Deserialize<MlEnvioRaw>(json, _jsonOptions);
            if (envio != null && string.IsNullOrEmpty(envio.TrackingMethod))
                envio.TrackingMethod = "Acordar entrega";
            return envio;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Error al obtener envío {ShipmentId}", shipmentId);
            return null;
        }
    }
}
