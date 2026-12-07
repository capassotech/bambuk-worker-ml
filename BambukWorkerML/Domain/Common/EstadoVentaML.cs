namespace BambukWorkerML.Domain.Common;

public static class EstadoVentaML
{
    public const string MensajeVentaCancelada = "No se puede generar un remito para una venta cancelada.";

    public static bool EsCancelada(string? estadoVentaMeli) =>
        string.Equals(estadoVentaMeli, "cancelled", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(estadoVentaMeli, "Cancelado", StringComparison.OrdinalIgnoreCase);

    public static bool EsErrorVentaCancelada(string? error) =>
        string.Equals(error?.Trim(), MensajeVentaCancelada, StringComparison.OrdinalIgnoreCase);
}
