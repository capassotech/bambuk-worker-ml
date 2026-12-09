namespace BambukWorkerML.Domain.Dtos.MercadoLibre.Facturas;

public class GenerarFacturaMLResultado
{
    public string? VentaMeliId { get; set; }
    public string? NroFactura { get; set; }
    public string? EstadoProceso { get; set; }
    public string? Error { get; set; }
    public string? Advertencia { get; set; }
    public List<string>? Errores { get; set; }
}
