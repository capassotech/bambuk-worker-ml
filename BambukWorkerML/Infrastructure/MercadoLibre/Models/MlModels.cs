using System.Text.Json.Serialization;

namespace BambukWorkerML.Infrastructure.MercadoLibre.Models;

internal sealed class MlEnvioRaw
{
    [JsonPropertyName("id")] public long? Id { get; set; }
    [JsonPropertyName("status")] public string? Status { get; set; }
    [JsonPropertyName("substatus")] public string? Substatus { get; set; }
    [JsonPropertyName("tracking_method")] public string? TrackingMethod { get; set; }
    [JsonPropertyName("tracking_number")] public string? TrackingNumber { get; set; }
    [JsonPropertyName("type")] public string? Type { get; set; }
    [JsonPropertyName("mode")] public string? Mode { get; set; }
    [JsonPropertyName("logistic_type")] public string? LogisticType { get; set; }
    [JsonPropertyName("order_cost")] public decimal OrderCost { get; set; }
    [JsonPropertyName("base_cost")] public decimal BaseCost { get; set; }
    [JsonPropertyName("sender_id")] public long SenderId { get; set; }
    [JsonPropertyName("receiver_id")] public long ReceiverId { get; set; }
    [JsonPropertyName("date_created")] public DateTime? DateCreated { get; set; }
    [JsonPropertyName("last_updated")] public DateTime? LastUpdated { get; set; }
    [JsonPropertyName("tags")] public List<string>? Tags { get; set; }
    [JsonPropertyName("shipping_option")] public MlShippingOptionRaw? ShippingOption { get; set; }
    [JsonPropertyName("status_history")] public MlStatusHistoryRaw? StatusHistory { get; set; }
    [JsonPropertyName("shipping_items")] public List<MlShippingItemRaw>? ShippingItems { get; set; }
    [JsonPropertyName("receiver_address")] public MlReceiverAddressRaw? ReceiverAddress { get; set; }
    [JsonPropertyName("sender_address")] public MlSenderAddressRaw? SenderAddress { get; set; }
}

internal sealed class MlShippingOptionRaw
{
    [JsonPropertyName("id")] public long Id { get; set; }
    [JsonPropertyName("name")] public string? Name { get; set; }
    [JsonPropertyName("cost")] public decimal Cost { get; set; }
    [JsonPropertyName("estimated_delivery_time")] public MlEstimatedDeliveryTimeRaw? EstimatedDeliveryTime { get; set; }
}

internal sealed class MlEstimatedDeliveryTimeRaw
{
    [JsonPropertyName("date")] public DateTime? Date { get; set; }
}

internal sealed class MlStatusHistoryRaw
{
    [JsonPropertyName("date_handling")] public DateTime? DateHandling { get; set; }
    [JsonPropertyName("date_ready_to_ship")] public DateTime? DateReadyToShip { get; set; }
    [JsonPropertyName("date_delivered")] public DateTime? DateDelivered { get; set; }
    [JsonPropertyName("date_cancelled")] public DateTime? DateCancelled { get; set; }
}

internal sealed class MlShippingItemRaw
{
    [JsonPropertyName("id")] public string? Id { get; set; }
    [JsonPropertyName("description")] public string? Description { get; set; }
    [JsonPropertyName("quantity")] public int Quantity { get; set; }
    [JsonPropertyName("dimensions")] public string? Dimensions { get; set; }
}

internal sealed class MlAddressCityRaw
{
    [JsonPropertyName("name")] public string? Name { get; set; }
}

internal sealed class MlAddressStateRaw
{
    [JsonPropertyName("name")] public string? Name { get; set; }
}

internal sealed class MlReceiverAddressRaw
{
    [JsonPropertyName("street_name")] public string? StreetName { get; set; }
    [JsonPropertyName("street_number")] public string? StreetNumber { get; set; }
    [JsonPropertyName("zip_code")] public string? ZipCode { get; set; }
    [JsonPropertyName("receiver_name")] public string? ReceiverName { get; set; }
    [JsonPropertyName("receiver_phone")] public string? ReceiverPhone { get; set; }
    [JsonPropertyName("city")] public MlAddressCityRaw? City { get; set; }
    [JsonPropertyName("state")] public MlAddressStateRaw? State { get; set; }
}

internal sealed class MlSenderAddressRaw
{
    [JsonPropertyName("street_name")] public string? StreetName { get; set; }
    [JsonPropertyName("street_number")] public string? StreetNumber { get; set; }
    [JsonPropertyName("zip_code")] public string? ZipCode { get; set; }
    [JsonPropertyName("city")] public MlAddressCityRaw? City { get; set; }
    [JsonPropertyName("state")] public MlAddressStateRaw? State { get; set; }
}
