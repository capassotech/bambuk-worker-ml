namespace BambukWorkerML.Domain.Dtos.Productos;

public class ComponenteKitDto
{
    public int ArtId { get; set; }
    public int ArtIdDet { get; set; }
    public int Cant { get; set; }
    public string? CodArt { get; set; }
    public string? Descripcion { get; set; }
    public decimal PrecioUnitario { get; set; }
}
