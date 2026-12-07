namespace BambukWorkerML.Infrastructure.Pedidos;

internal static class PaljetErpNormalizer
{
    private const string ErpPaljet = "P";

    public static string Normalizar(string? erp)
    {
        if (string.IsNullOrWhiteSpace(erp)) return ErpPaljet;
        if (erp.Equals("PALJET", StringComparison.OrdinalIgnoreCase)) return ErpPaljet;
        return erp;
    }
}
