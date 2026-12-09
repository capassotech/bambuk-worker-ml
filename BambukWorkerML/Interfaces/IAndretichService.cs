using BambukWorkerML.Domain.Dtos.MercadoLibre.Documentos;
using BambukWorkerML.Domain.Dtos.MercadoLibre.Pedidos;
using BambukWorkerML.Domain.Dtos.PaljetErp;
using BambukWorkerML.Domain.Dtos.Productos;

namespace BambukWorkerML.Interfaces;

public interface IAndretichService
{
    Task<List<AndretichGenerarRemitoMLResponse>?> GenerarRemitosMLAsync(
        List<PedidoMLDto> pedidos,
        string usuarioLogueado,
        int idCuenta,
        int puntoVenta = 0,
        CancellationToken cancellationToken = default);

    Task<AndretichRemitoMLExistenteResponse> BuscarRemitoMLExistenteAsync(
        int idCuenta,
        int puntoVenta,
        string? shipment,
        long ventaMeliId,
        CancellationToken cancellationToken = default);

    Task<ComprobanteDto?> GetComprobanteAsync(
        long cprId,
        CancellationToken cancellationToken = default);

    Task<PaljetFacturaResponseDto?> GenerarFacturaMLAsync(
        PaljetFacturaRequestDto request,
        CancellationToken cancellationToken = default);

    Task<List<AndretichProcesarPedidoMLResponse>?> ProcesarPedidosMLAsync(
        List<PedidoMLDto> pedidos,
        string usuarioLogueado,
        int idCuenta,
        CancellationToken cancellationToken = default);

    Task<ProductoPaljetDto?> GetProductoPaljetAsync(
        string sku,
        CancellationToken cancellationToken = default);

    Task<List<ComponenteKitDto>> GetComponentesKitAsync(
        int artId,
        CancellationToken cancellationToken = default);
}
