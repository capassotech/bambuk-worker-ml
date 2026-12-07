namespace BambukWorkerML.Domain.Dtos.MercadoLibre.Ventas;

public class VentaMLEnvioDetalleDto
{
    public long? Id { get; set; }
    public string? Status { get; set; }
    public string? Substatus { get; set; }
    public string? TrackingMethod { get; set; }
    public string? TrackingNumber { get; set; }
    public string? Type { get; set; }
    public string? Mode { get; set; }
    public string? LogisticType { get; set; }
    public decimal OrderCost { get; set; }
    public decimal BaseCost { get; set; }
    public long SenderId { get; set; }
    public long ReceiverId { get; set; }
    public DateTime? DateCreated { get; set; }
    public DateTime? LastUpdated { get; set; }
    public List<string> Tags { get; set; } = [];
    public VentaMLShippingOptionDto? ShippingOption { get; set; }
    public VentaMLStatusHistoryDto? StatusHistory { get; set; }
    public List<VentaMLShippingItemDto> ShippingItems { get; set; } = [];
    public VentaMLReceiverAddressDto? ReceiverAddress { get; set; }
    public VentaMLSenderAddressDto? SenderAddress { get; set; }
}

public class VentaMLShippingOptionDto
{
    public long Id { get; set; }
    public string? Name { get; set; }
    public decimal Cost { get; set; }
    public VentaMLEstimatedDeliveryTimeDto? EstimatedDeliveryTime { get; set; }
}

public class VentaMLEstimatedDeliveryTimeDto
{
    public DateTime? Date { get; set; }
}

public class VentaMLStatusHistoryDto
{
    public DateTime? DateHandling { get; set; }
    public DateTime? DateReadyToShip { get; set; }
    public DateTime? DateDelivered { get; set; }
    public DateTime? DateCancelled { get; set; }
}

public class VentaMLShippingItemDto
{
    public string? Id { get; set; }
    public string? Description { get; set; }
    public int Quantity { get; set; }
    public string? Dimensions { get; set; }
}

public class VentaMLReceiverAddressDto
{
    public string? StreetName { get; set; }
    public string? StreetNumber { get; set; }
    public string? ZipCode { get; set; }
    public string? ReceiverName { get; set; }
    public string? ReceiverPhone { get; set; }
    public VentaMLAddressCityDto? City { get; set; }
    public VentaMLAddressStateDto? State { get; set; }
}

public class VentaMLSenderAddressDto
{
    public string? StreetName { get; set; }
    public string? StreetNumber { get; set; }
    public string? ZipCode { get; set; }
    public VentaMLAddressCityDto? City { get; set; }
    public VentaMLAddressStateDto? State { get; set; }
}

public class VentaMLAddressCityDto
{
    public string? Name { get; set; }
}

public class VentaMLAddressStateDto
{
    public string? Name { get; set; }
}
