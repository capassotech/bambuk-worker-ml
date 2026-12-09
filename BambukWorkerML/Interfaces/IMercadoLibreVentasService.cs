using BambukWorkerML.Domain.Dtos.MercadoLibre.Pedidos;
using BambukWorkerML.Domain.Dtos.MercadoLibre.Ventas;

namespace BambukWorkerML.Interfaces;

public interface IMercadoLibreVentasService
{
    Task<BillingInfoMLDto?> ObtenerBillingInfoAsync(
        long ventaMeliId,
        int idCuenta,
        CancellationToken cancellationToken = default);

    Task<VentaMLEnvioDetalleDto?> ObtenerEnvioDespachoAsync(
        long ventaMeliId,
        int idCuenta,
        CancellationToken ct = default);

    Task<bool> AgregarNotaVentaAsync(
        long ventaMeliId,
        int idCuenta,
        string nota,
        CancellationToken cancellationToken = default);

    Task<List<long>> ObtenerOrdenesCarritoAsync(
        long packId,
        int idCuenta,
        CancellationToken ct = default);

    Task<VentaMLDto?> ObtenerVentaAsync(
        long ventaMeliId,
        int idCuenta,
        CancellationToken ct = default);

    Task<decimal> ObtenerDescuentoCuponVentaAsync(
        long ventaMeliId,
        int idCuenta,
        CancellationToken ct = default);
}
