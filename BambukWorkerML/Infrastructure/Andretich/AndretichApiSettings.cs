namespace BambukWorkerML.Infrastructure.Andretich;

public class AndretichApiSettings
{
    public string BaseUrl { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;

    /// <summary>
    /// Tiene que ser MAYOR que lo que tarda Andretich en total (su llamada a Paljet sola tiene 300 s).
    /// Si Bambuk deja de esperar antes, Paljet puede crear el remito igual y Bambuk no lo registra.
    /// </summary>
    public int TimeoutSeconds { get; set; } = 600;
}
