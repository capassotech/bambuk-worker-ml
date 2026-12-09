using System.Text.Json.Serialization;

namespace BambukWorkerML.Infrastructure.MercadoLibre.Models;

internal sealed class MlOrderRaw
{
    [JsonPropertyName("id")] public long? Id { get; set; }
    [JsonPropertyName("status")] public string? Status { get; set; }
    [JsonPropertyName("total_amount")] public decimal TotalAmount { get; set; }
    [JsonPropertyName("date_created")] public string? DateCreated { get; set; }
    [JsonPropertyName("buyer")] public MlOrderBuyerRaw? Buyer { get; set; }
    [JsonPropertyName("shipping")] public MlOrderShippingRaw? Shipping { get; set; }
    [JsonPropertyName("order_items")] public List<MlOrderItemRaw>? OrderItems { get; set; }
}

internal sealed class MlOrderBuyerRaw
{
    [JsonPropertyName("id")] public long? Id { get; set; }
    [JsonPropertyName("nickname")] public string? Nickname { get; set; }
}

internal sealed class MlOrderShippingRaw
{
    [JsonPropertyName("id")] public long? Id { get; set; }
    [JsonPropertyName("sender_id")] public long? SenderId { get; set; }
}

internal sealed class MlOrderItemRaw
{
    [JsonPropertyName("item")] public MlOrderItemDetailRaw? Item { get; set; }
    [JsonPropertyName("quantity")] public int Quantity { get; set; }
    [JsonPropertyName("unit_price")] public decimal UnitPrice { get; set; }
    [JsonPropertyName("full_unit_price")] public decimal FullUnitPrice { get; set; }
}

internal sealed class MlOrderItemDetailRaw
{
    [JsonPropertyName("id")] public string? Id { get; set; }
    [JsonPropertyName("title")] public string? Title { get; set; }
    [JsonPropertyName("seller_sku")] public string? SellerSku { get; set; }
}

internal sealed class MlDiscountsResponse
{
    [JsonPropertyName("details")] public List<MlDiscountDetailRaw>? Details { get; set; }
}

internal sealed class MlDiscountDetailRaw
{
    [JsonPropertyName("type")] public string? Type { get; set; }
    [JsonPropertyName("items")] public List<MlDiscountItemRaw>? Items { get; set; }
}

internal sealed class MlDiscountItemRaw
{
    [JsonPropertyName("amounts")] public MlDiscountAmountsRaw? Amounts { get; set; }
}

internal sealed class MlDiscountAmountsRaw
{
    [JsonPropertyName("seller")] public decimal Seller { get; set; }
}
