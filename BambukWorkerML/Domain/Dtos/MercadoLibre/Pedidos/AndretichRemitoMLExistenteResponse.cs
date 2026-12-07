using BambukWorkerML.Domain.Dtos.MercadoLibre.Documentos;

namespace BambukWorkerML.Domain.Dtos.MercadoLibre.Pedidos;

/// <summary>Respuesta de GET /Comprobantes/RemitoMLExistente de ServiciosAndretich.</summary>
public class AndretichRemitoMLExistenteResponse
{
    public bool Existe { get; set; }
    public int? CprId { get; set; }
    public long? NroCpr { get; set; }

    /// <summary>Con qué se encontró: "Envío ..." o "Venta ...".</summary>
    public string? Criterio { get; set; }

    /// <summary>Comprobante completo de Paljet.</summary>
    public ComprobanteDto? Comprobante { get; set; }
}
