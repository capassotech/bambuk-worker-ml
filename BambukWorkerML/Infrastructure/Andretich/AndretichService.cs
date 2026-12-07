using BambukWorkerML.Domain.Dtos.MercadoLibre.Documentos;
using BambukWorkerML.Domain.Dtos.MercadoLibre.Pedidos;
using BambukWorkerML.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BambukWorkerML.Infrastructure.Andretich;

public class AndretichService(
    HttpClient httpClient,
    IOptions<AndretichApiSettings> settings,
    ILogger<AndretichService> logger)
    : AndretichServiceBase(httpClient, settings, logger), IAndretichService
{

    public async Task<List<AndretichGenerarRemitoMLResponse>?> GenerarRemitosMLAsync(
        List<PedidoMLDto> pedidos,
        string usuarioLogueado,
        int idCuenta,
        int puntoVenta = 0,
        CancellationToken cancellationToken = default)
    {
        var body = new { Remitos = pedidos, UsuarioLogueado = usuarioLogueado };
        return await PostAsync<List<AndretichGenerarRemitoMLResponse>>(
            $"Pedidos/GenerarRemitoML?idCuenta={idCuenta}&pv={puntoVenta}",
            body,
            cancellationToken,
            lanzarSiFalla: true);
    }


    public async Task<AndretichRemitoMLExistenteResponse> BuscarRemitoMLExistenteAsync(
        int idCuenta,
        int puntoVenta,
        string? shipment,
        long ventaMeliId,
        CancellationToken cancellationToken = default)
    {
        var url = $"/Comprobantes/RemitoMLExistente?idCuenta={idCuenta}&pv={puntoVenta}&ventaMeliId={ventaMeliId}";
        if (!string.IsNullOrWhiteSpace(shipment))
            url += $"&shipment={Uri.EscapeDataString(shipment.Trim())}";

        return await GetAsync<AndretichRemitoMLExistenteResponse>(url, cancellationToken, lanzarSiFalla: true)
            ?? throw new InvalidOperationException("ServiciosAndretich no devolvió el resultado de la búsqueda de remito existente.");
    }

    public Task<ComprobanteDto?> GetComprobanteAsync(long cprId, CancellationToken cancellationToken = default)
        => GetAsync<ComprobanteDto>($"/Comprobantes/{cprId}", cancellationToken);
}
