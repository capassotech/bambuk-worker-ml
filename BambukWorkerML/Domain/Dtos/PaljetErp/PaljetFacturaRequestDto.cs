namespace BambukWorkerML.Domain.Dtos.PaljetErp;

public class PaljetFacturaRequestDto
{
    public bool Anulado { get; set; } = false;
    public int CliId { get; set; }
    public int CondVtaId { get; set; } = 40;
    public int CprClasifId { get; set; } = 0;
    public string? Cuit { get; set; }
    public string? IdentificationType { get; set; }
    public List<PaljetFacturaDetalleDto> Detalle { get; set; } = [];
    public string? Domicilio { get; set; }
    public bool DtoRgoCondVta { get; set; } = true;
    public int EscalaId { get; set; } = 0;
    public string? FechaEmision { get; set; }
    public string? FechaEntrega { get; set; }
    public string? FechaGeneracion { get; set; }
    public string? FechaHoraAlta { get; set; }
    public List<PaljetFacturaImpuestoDto> Impuestos { get; set; } = [];
    public int LocalidadId { get; set; }
    public decimal Monto { get; set; }
    public string? Nota { get; set; }
    public string? Observacion { get; set; }
    public decimal PorcDtoRgo { get; set; } = 0;
    public int PtoVta { get; set; }
    public string? RazonSocial { get; set; }
    public int TalId { get; set; }
    public List<PaljetFacturaValorDto> Valores { get; set; } = [];
}

public class PaljetFacturaDetalleDto
{
    public int ArtId { get; set; }
    public decimal Cant { get; set; }
    public decimal CantBonif { get; set; } = 0;
    public decimal CantStk { get; set; } = 0;
    public string? CodArticulo { get; set; }
    public string? Descripcion { get; set; }
    public int ListaId { get; set; } = 0;
    public decimal PorcBonif { get; set; } = 0;
    public decimal PorcDtoRgo { get; set; } = 0;
    public decimal PrFinal { get; set; }
    public decimal PrFinalOrig { get; set; }
    public decimal PrMinVta { get; set; }
    public decimal PrVta { get; set; }
    public decimal PrVtaOrig { get; set; }
    public bool StkByCantStock { get; set; } = false;
}

public class PaljetFacturaImpuestoDto
{
    public decimal BaseImponible { get; set; }
    public int ImpId { get; set; } = 1;
    public decimal MontoImp { get; set; }
}

public class PaljetFacturaValorDto
{
    public int CtaId { get; set; } = 1;
    public string? Fecha { get; set; }
    public int MonedaId { get; set; } = 1;
    public decimal Monto { get; set; }
    public int NroDepBco { get; set; }
    public int ValTipoId { get; set; } = 1;
}
