namespace BambukWorkerML.Domain.Dtos.MercadoLibre.Documentos;

public class ComprobanteDto
{
    public long CprId { get; set; }
    public string? TipoId { get; set; }
    public string? TipoDescripcion { get; set; }
    public string? Cae { get; set; }
    public DateTime? FechaVencCae { get; set; }
    public string? Letra { get; set; }
    public int PuntoVenta { get; set; }
    public long Numero { get; set; }
    public DateTime? FechaEmision { get; set; }
    public bool Anulado { get; set; }

    public string? EmpresaRazonSocial { get; set; }
    public string? EmpresaDomicilio { get; set; }
    public string? EmpresaTelefono { get; set; }
    public string? EmpresaCuit { get; set; }
    public string? EmpresaIngresosBrutos { get; set; }
    public string? EmpresaInicioActividades { get; set; }
    public string? EmpresaIva { get; set; }

    public string? CodCliente { get; set; }
    public string? ClienteRazonSocial { get; set; }
    public string? ClienteFantasia { get; set; }
    public string? ClienteDomicilio { get; set; }
    public string? ClienteTelefono { get; set; }
    public string? ClienteCuit { get; set; }
    public string? ClienteLocalidad { get; set; }
    public string? ClienteEmail { get; set; }
    public string? ClienteIva { get; set; }

    public string? TipoPago { get; set; }
    public decimal? PorcFinanciero { get; set; }
    public string? CondicionVenta { get; set; }
    public string? Transporte { get; set; }
    public string? DepositoOrigen { get; set; }
    public string? DepositoDestino { get; set; }

    public decimal Neto { get; set; }
    public decimal Monto { get; set; }
    public string? Nota { get; set; }
    public string? NotaCpr { get; set; }
    public decimal CantidadTotal { get; set; }

    public List<ComprobanteDetalleDto> Detalle { get; set; } = [];
    public List<ComprobanteImpuestoDto> Impuestos { get; set; } = [];
    public List<ComprobanteRelacionadoDto> Origenes { get; set; } = [];
    public List<ComprobanteRelacionadoDto> Destinos { get; set; } = [];

    public string? PdfUrl { get; set; }
}

public class ComprobanteDetalleDto
{
    public string? CodArt { get; set; }
    public string? Descripcion { get; set; }
    public string? CodExterno { get; set; }
    public string? Marca { get; set; }
    public decimal Cantidad { get; set; }
    public decimal CantidadBonificada { get; set; }
    public decimal PrecioUnitario { get; set; }
    public decimal PorcDescRec { get; set; }
    public decimal PrecioConDescRec { get; set; }
}

public class ComprobanteImpuestoDto
{
    public string? Impuesto { get; set; }
    public decimal Porcentaje { get; set; }
    public decimal Base { get; set; }
    public decimal Total { get; set; }
}

public class ComprobanteRelacionadoDto
{
    public long CprId { get; set; }
    public string? TipoId { get; set; }
    public string? Tipo { get; set; }
    public string? Letra { get; set; }
    public int PuntoVenta { get; set; }
    public long Numero { get; set; }
    public DateTime? FechaEmision { get; set; }
    public int? ClasificacionId { get; set; }
}
