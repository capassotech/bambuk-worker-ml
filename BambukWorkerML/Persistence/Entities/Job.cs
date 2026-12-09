namespace BambukWorkerML.Persistence.Entities;

public class Job
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Tipo { get; set; } = string.Empty;
    public string Payload { get; set; } = string.Empty;
    public string Estado { get; set; } = JobEstado.Pendiente;
    public string? WorkerId { get; set; }
    public int Intentos { get; set; } = 0;
    public int MaxIntentos { get; set; } = 3;
    public DateTime FechaCreacion { get; set; } = DateTime.UtcNow;
    public DateTime? FechaInicio { get; set; }
    public DateTime? FechaFin { get; set; }
    public string? Error { get; set; }
    public int? UsuarioId { get; set; }
    public string? VentaMeliId { get; set; }
}

public static class JobEstado
{
    public const string Pendiente = "Pendiente";
    public const string EnProceso = "EnProceso";
    public const string Completado = "Completado";
    public const string Fallido = "Fallido";
}

public static class JobTipo
{
    public const string GenerarRemito = "GenerarRemito";
    public const string GenerarFactura = "GenerarFactura";
    public const string ProcesarPedido = "ProcesarPedido";
}
