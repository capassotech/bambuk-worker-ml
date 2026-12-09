using System.Globalization;

namespace BambukWorkerML.Domain.Common;

public static class ControlCarritoRemitoML
{
    public static readonly TimeSpan EsperaMinimaVentaNueva = TimeSpan.FromMinutes(15);
    public const string PrefijoOrdenesSinRemito = "Orden(es) del carrito sin remito:";
    public const string PrefijoCarritoIncompleto = "Carrito incompleto:";
    public static readonly TimeSpan EsperaMaximaCarritoIncompleto = TimeSpan.FromHours(1);

    public static List<long> OrdenesFaltantesEnCarrito(IEnumerable<long> ordenesSegunML, IEnumerable<long> ordenesARemitir)
    {
        var aRemitir = ordenesARemitir.ToHashSet();
        return ordenesSegunML.Where(o => o > 0 && !aRemitir.Contains(o)).Distinct().OrderBy(o => o).ToList();
    }

    public static bool EsVentaReciente(string? fechaCreacion, DateTimeOffset ahora, TimeSpan espera) =>
        DateTimeOffset.TryParse(fechaCreacion, CultureInfo.InvariantCulture, DateTimeStyles.None, out var creada)
        && ahora - creada < espera;

    public static string SerializarOrdenes(IEnumerable<long> ordenes) =>
        string.Join(",", ordenes.Where(o => o > 0).Distinct().OrderBy(o => o));
}
