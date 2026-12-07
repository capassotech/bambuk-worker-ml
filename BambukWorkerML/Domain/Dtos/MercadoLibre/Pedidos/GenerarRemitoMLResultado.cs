using BambukWorkerML.Domain.Dtos.MercadoLibre.Documentos;

namespace BambukWorkerML.Domain.Dtos.MercadoLibre.Pedidos;

public class GenerarRemitoMLResultado
{
    public string? VentaMeliId { get; set; }
    public string? NroRemito { get; set; }
    public string? EstadoProceso { get; set; }
    public string? Error { get; set; }
    public string? Advertencia { get; set; }
    public List<string>? Errores { get; set; }

    /// <summary>
    /// true si la venta ya tenía un remito en Paljet y se le asoció ese remito en lugar de generar uno nuevo.
    /// </summary>
    public bool RemitoExistente { get; set; }

    /// <summary>Comprobante de Paljet del remito asociado (se informa cuando RemitoExistente es true).</summary>
    public ComprobanteDto? Comprobante { get; set; }
}
