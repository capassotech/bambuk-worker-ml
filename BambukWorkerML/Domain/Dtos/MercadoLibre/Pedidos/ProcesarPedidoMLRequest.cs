using BambukWorkerML.Domain.Dtos.MercadoLibre.Ventas;

namespace BambukWorkerML.Domain.Dtos.MercadoLibre.Pedidos;

public class ProcesarPedidoMLRequest
{
    public PedidoMLDto Pedido { get; set; } = null!;
    public int CuentaId { get; set; }
    public long SellerId { get; set; }
    public VentaDetalleMLDto VentaDetalle { get; set; } = null!;
}

public class VentaDetalleMLDto
{
    public long VentaMeliId { get; set; }
    public string FechaVenta { get; set; } = string.Empty;
    public long CompradorIdMeli { get; set; }
    public string? CompradorNicknameMeli { get; set; }
    public decimal MontoTotal { get; set; }
    public string? EstadoVentaMeli { get; set; }

    /// <summary>
    /// Todas las órdenes de ML que viajan en el mismo envío (carrito/pack), incluida VentaMeliId.
    /// El remito se controla contra todas ellas: si cualquiera ya tiene remito, la venta no se vuelve a procesar.
    /// </summary>
    public List<long> IdsUnificados { get; set; } = [];

    /// <summary>VentaMeliId + IdsUnificados, sin repetidos.</summary>
    public IReadOnlyList<long> ObtenerIdsGrupo() =>
        IdsUnificados.Append(VentaMeliId).Where(id => id > 0).Distinct().OrderBy(id => id).ToList();
}
