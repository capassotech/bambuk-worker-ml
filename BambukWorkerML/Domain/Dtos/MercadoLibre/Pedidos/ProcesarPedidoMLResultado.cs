namespace BambukWorkerML.Domain.Dtos.MercadoLibre.Pedidos;

public class ProcesarPedidoMLResultado
{
    public string? NroPedido { get; set; }
    public string? EstadoProceso { get; set; }
    public string? Error { get; set; }
    public string? Advertencia { get; set; }
    public List<string>? Errores { get; set; }
}
