namespace BambukWorkerML.Domain.Dtos.MercadoLibre.Ventas;

public class DetallesVentaMLBillingBuyerDto
{
    public string? CustId { get; set; }
    public DetallesVentaMLBillingDetailsDto? BillingInfo { get; set; }
}

public class DetallesVentaMLBillingDetailsDto
{
    public string? Name { get; set; }
    public string? LastName { get; set; }
    public DetallesVentaMLIdentificationDto? Identification { get; set; }
    public DetallesVentaMLTaxesDto? Taxes { get; set; }
    public DetallesVentaMLAddressBillingDto? Address { get; set; }
}

public class DetallesVentaMLIdentificationDto
{
    public string? Type { get; set; }
    public string? Number { get; set; }
}

public class DetallesVentaMLTaxesDto
{
    public DetallesVentaMLTaxpayerTypeDto? TaxpayerType { get; set; }
}

public class DetallesVentaMLTaxpayerTypeDto
{
    public string? Id { get; set; }
    public string? Description { get; set; }
}

public class DetallesVentaMLAddressBillingDto
{
    public string? StreetName { get; set; }
    public string? StreetNumber { get; set; }
    public string? CityName { get; set; }
    public string? ZipCode { get; set; }
    public string? CountryId { get; set; }
}

public class DetallesVentaMLBillingSellerDto
{
    public string? CustId { get; set; }
}

public class DetallesVentaMLBillingInfoDto
{
    public string? Resultado { get; set; }
    public string? Mensaje { get; set; }
    public DetallesVentaMLBillingDto? BillingInfoResponse { get; set; }
}

public class DetallesVentaMLBillingDto
{
    public long? VentaMeliId { get; set; }
    public string? SiteId { get; set; }
    public DetallesVentaMLBillingBuyerDto? Buyer { get; set; }
    public DetallesVentaMLBillingSellerDto? Seller { get; set; }
}
