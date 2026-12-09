namespace BambukWorkerML.Domain.Dtos.MercadoLibre.Pedidos;

public class AndretichProcesarPedidoMLResponse
{
    public string? Error { get; set; }
    public int? CprId { get; set; }
    public string? NroPedido { get; set; }
    public List<string>? SkusProcesados { get; set; }
    public Dictionary<string, List<string>>? MapeoCompuestos { get; set; }
}
