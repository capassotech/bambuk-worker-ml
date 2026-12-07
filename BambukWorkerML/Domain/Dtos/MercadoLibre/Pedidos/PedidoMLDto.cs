using BambukWorkerML.Domain.Dtos.MercadoLibre.Ventas;

namespace BambukWorkerML.Domain.Dtos.MercadoLibre.Pedidos;

public class PedidoMLDto
{
    public CompraMLDto oCompra { get; set; } = null!;
    public string Erp { get; set; } = string.Empty;
    public List<DetalleCompraMLDto> oDetalleCompra { get; set; } = [];
    public int IdPedido { get; set; }
}

public class CompraMLDto
{
    public int IdCliente { get; set; }
    public ClienteMLDto? ClienteML { get; set; }
    public BillingInfoMLDto? BillingInfo { get; set; }
    public long? PackId { get; set; }
    public string Estado { get; set; } = string.Empty;
    public decimal Total { get; set; }
    public string? Contacto { get; set; }
    public string? Telefono { get; set; }
    public string? Direccion { get; set; }
    public string? Transporte { get; set; }
    public string Fecha { get; set; } = string.Empty;
    public int IdUsuario { get; set; }
    public decimal TotalProducto { get; set; }
    public string? IdDistrito { get; set; }
    public string? Observacion { get; set; }
    public int IdDomicilioPaljet { get; set; }
    public bool EsNuevoDomicilio { get; set; }
    public bool EsUnificada { get; set; }
    public bool TieneVentasRelacionadas { get; set; }
    public string? MetodoEnvio { get; set; }
    public string? TipoEntrega { get; set; }
    public string? Shipment { get; set; }
}

public class ClienteMLDto
{
    public long Id { get; set; }
    public string? NickName { get; set; }
}

public class BillingInfoMLDto
{
    public long? VentaMeliId { get; set; }
    public string? Site_id { get; set; }
    public DetallesVentaMLBillingBuyerDto? Buyer { get; set; }
    public DetallesVentaMLBillingSellerDto? Seller { get; set; }
}

public class DetalleCompraMLDto
{
    public int IdProducto { get; set; }
    public string? CodArt { get; set; }
    public int Cantidad { get; set; }
    public decimal Total { get; set; }
    public string? Descripcion { get; set; }
    public string? CodProdPL { get; set; }
    public long? VentaMeliId { get; set; }
    public string? NickName { get; set; }
}
