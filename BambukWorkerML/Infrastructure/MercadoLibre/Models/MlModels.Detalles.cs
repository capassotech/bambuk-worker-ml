using System.Text.Json.Serialization;

namespace BambukWorkerML.Infrastructure.MercadoLibre.Models;

internal sealed class MlBillingInfoRaw
{
    [JsonPropertyName("site_id")] public string? SiteId { get; set; }
    [JsonPropertyName("buyer")] public MlBillingBuyerRaw? Buyer { get; set; }
    [JsonPropertyName("seller")] public MlBillingSellerRaw? Seller { get; set; }
}

internal sealed class MlBillingBuyerRaw
{
    [JsonPropertyName("cust_id")] public string? CustId { get; set; }
    [JsonPropertyName("billing_info")] public MlBillingDetailsRaw? BillingInfo { get; set; }
}

internal sealed class MlBillingDetailsRaw
{
    [JsonPropertyName("name")] public string? Name { get; set; }
    [JsonPropertyName("last_name")] public string? LastName { get; set; }
    [JsonPropertyName("identification")] public MlBillingIdentificationRaw? Identification { get; set; }
    [JsonPropertyName("taxes")] public MlBillingTaxesRaw? Taxes { get; set; }
    [JsonPropertyName("address")] public MlBillingAddressRaw? Address { get; set; }
}

internal sealed class MlBillingIdentificationRaw
{
    [JsonPropertyName("type")] public string? Type { get; set; }
    [JsonPropertyName("number")] public string? Number { get; set; }
}

internal sealed class MlBillingTaxesRaw
{
    [JsonPropertyName("taxpayer_type")] public MlBillingTaxpayerTypeRaw? TaxpayerType { get; set; }
}

internal sealed class MlBillingTaxpayerTypeRaw
{
    [JsonPropertyName("id")] public string? Id { get; set; }
    [JsonPropertyName("description")] public string? Description { get; set; }
}

internal sealed class MlBillingAddressRaw
{
    [JsonPropertyName("street_name")] public string? StreetName { get; set; }
    [JsonPropertyName("street_number")] public string? StreetNumber { get; set; }
    [JsonPropertyName("city_name")] public string? CityName { get; set; }
    [JsonPropertyName("zip_code")] public string? ZipCode { get; set; }
    [JsonPropertyName("country_id")] public string? CountryId { get; set; }
}

internal sealed class MlBillingSellerRaw
{
    [JsonPropertyName("cust_id")] public string? CustId { get; set; }
}
