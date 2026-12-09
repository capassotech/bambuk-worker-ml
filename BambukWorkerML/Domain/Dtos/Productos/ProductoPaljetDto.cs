namespace BambukWorkerML.Domain.Dtos.Productos;

public class ProductoPaljetDto
{
    public int ArtId { get; set; }
    public string? CodArt { get; set; }
    public string? Descripcion { get; set; }
    public string? CalcDesc { get; set; }
    public bool EsCompuesto { get; set; }
}
