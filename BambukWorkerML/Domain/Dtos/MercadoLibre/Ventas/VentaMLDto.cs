namespace BambukWorkerML.Domain.Dtos.MercadoLibre.Ventas;

public class VentaMLDto
{
    public long? Id { get; set; }
    public string? Status { get; set; }
    public decimal TotalAmount { get; set; }
    public string? DateCreated { get; set; }
    public VentaMLBuyerDto? Buyer { get; set; }
    public VentaMLEnvioDetalleDto? EnvioDetalle { get; set; }
    public List<VentaMLOrderItemDto> OrderItems { get; set; } = [];
}

public class VentaMLBuyerDto
{
    public long? Id { get; set; }
    public string? Nickname { get; set; }
}

public class VentaMLOrderItemDto
{
    public VentaMLItemDto? Item { get; set; }
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
}

public class VentaMLItemDto
{
    public string? Id { get; set; }
    public string? Title { get; set; }
    public string? SellerSku { get; set; }
}
