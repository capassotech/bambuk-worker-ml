namespace BambukWorkerML.Domain.Dtos.MercadoLibre.Pedidos;

public class AndretichGenerarRemitoMLResponse
{
    public string? Error { get; set; }
    public int? CprId { get; set; }
    public string? NroPedido { get; set; }
    public long? VentaMeliId { get; set; }
    public List<string>? SkusProcesados { get; set; }
    public Dictionary<string, List<string>>? MapeoCompuestos { get; set; }

    /// <summary>
    /// true si Andretich no creó un remito nuevo porque ya había uno activo en Paljet para el mismo envío/venta.
    /// </summary>
    public bool RemitoExistente { get; set; }
}
