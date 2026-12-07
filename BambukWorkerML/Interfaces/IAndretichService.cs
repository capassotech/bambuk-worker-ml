using BambukWorkerML.Domain.Dtos.MercadoLibre.Documentos;
using BambukWorkerML.Domain.Dtos.MercadoLibre.Pedidos;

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
}
