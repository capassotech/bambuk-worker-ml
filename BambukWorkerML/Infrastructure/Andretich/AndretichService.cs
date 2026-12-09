using BambukWorkerML.Domain.Dtos.MercadoLibre.Documentos;
using BambukWorkerML.Domain.Dtos.MercadoLibre.Pedidos;
using BambukWorkerML.Domain.Dtos.PaljetErp;
using BambukWorkerML.Domain.Dtos.Productos;
using BambukWorkerML.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Text.Json.Serialization;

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

    public async Task<PaljetFacturaResponseDto?> GenerarFacturaMLAsync(
        PaljetFacturaRequestDto request,
        CancellationToken cancellationToken = default)
        => await PostAsync<PaljetFacturaResponseDto>("Pedidos/GenerarFacturaML", request, cancellationToken);

    public async Task<List<AndretichProcesarPedidoMLResponse>?> ProcesarPedidosMLAsync(
        List<PedidoMLDto> pedidos,
        string usuarioLogueado,
        int idCuenta,
        CancellationToken cancellationToken = default)
    {
        var body = new { pedidos = MapPedidosParaAndretich(pedidos), usuarioLogueado };
        return await PostAsync<List<AndretichProcesarPedidoMLResponse>>(
            $"Pedidos/ProcesarPedidosML?idCuenta={idCuenta}",
            body,
            cancellationToken);
    }

    public async Task<ProductoPaljetDto?> GetProductoPaljetAsync(string sku, CancellationToken cancellationToken = default)
    {
        var url = $"Catalogador/ObtenerProductoCompletoPorListaSKU?art_SKU={Uri.EscapeDataString(sku)}&auxParam=P";
        var items = await GetAsync<List<PaljetProductoApiResponse>>(url, cancellationToken);
        if (items is not [var item, ..]) return null;
        return MapToDto(item);
    }

    public async Task<List<ComponenteKitDto>> GetComponentesKitAsync(int artId, CancellationToken cancellationToken = default)
    {
        var result = await GetAsync<List<ComponenteKitDto>>($"Pedidos/ComponentesKit?artId={artId}", cancellationToken);
        return result ?? [];
    }

    private static List<object> MapPedidosParaAndretich(List<PedidoMLDto> pedidos) =>
        pedidos.Select(p => (object)new
        {
            oCompra = new
            {
                p.oCompra.IdCliente,
                ClienteML = p.oCompra.ClienteML == null ? null : (object)new
                {
                    p.oCompra.ClienteML.Id,
                    p.oCompra.ClienteML.NickName
                },
                BillingInfo = MapBillingInfoParaAndretich(p.oCompra.BillingInfo),
                p.oCompra.PackId,
                p.oCompra.Estado,
                p.oCompra.Total,
                p.oCompra.Contacto,
                p.oCompra.Telefono,
                p.oCompra.Direccion,
                p.oCompra.Transporte,
                p.oCompra.Observacion,
                p.oCompra.Fecha,
                p.oCompra.IdDomicilioPaljet,
                p.oCompra.EsNuevoDomicilio
            },
            p.Erp,
            oDetalleCompra = p.oDetalleCompra.Select(d => new
            {
                d.IdProducto,
                d.CodArt,
                d.Cantidad,
                d.Total,
                d.VentaMeliId,
                d.NickName
            }).ToList()
        }).ToList();

    private static object? MapBillingInfoParaAndretich(BillingInfoMLDto? billing)
    {
        if (billing == null) return null;
        return new
        {
            billing.VentaMeliId,
            billing.Site_id,
            Buyer = billing.Buyer == null ? null : (object)new
            {
                Cust_id = billing.Buyer.CustId,
                Billing_info = billing.Buyer.BillingInfo == null ? null : (object)new
                {
                    billing.Buyer.BillingInfo.Name,
                    Last_name = billing.Buyer.BillingInfo.LastName,
                    Identification = billing.Buyer.BillingInfo.Identification == null ? null : (object)new
                    {
                        billing.Buyer.BillingInfo.Identification.Type,
                        billing.Buyer.BillingInfo.Identification.Number
                    },
                    Address = billing.Buyer.BillingInfo.Address == null ? null : (object)new
                    {
                        Street_name = billing.Buyer.BillingInfo.Address.StreetName,
                        Street_number = billing.Buyer.BillingInfo.Address.StreetNumber,
                        City_name = billing.Buyer.BillingInfo.Address.CityName,
                        Zip_code = billing.Buyer.BillingInfo.Address.ZipCode,
                        Country_id = billing.Buyer.BillingInfo.Address.CountryId
                    }
                }
            },
            Seller = billing.Seller == null ? null : (object)new { Cust_id = billing.Seller.CustId }
        };
    }

    private static ProductoPaljetDto MapToDto(PaljetProductoApiResponse item) => new()
    {
        ArtId = item.ArtId,
        CodArt = item.CodArt,
        Descripcion = item.Descripcion,
        CalcDesc = item.CalcDesc,
        EsCompuesto = item.Compuesto == true
    };

    private class PaljetProductoApiResponse
    {
        [JsonPropertyName("arT_ID")] public int ArtId { get; set; }
        [JsonPropertyName("coD_ART")] public string? CodArt { get; set; }
        [JsonPropertyName("descripcion")] public string? Descripcion { get; set; }
        [JsonPropertyName("calC_DESC")] public string? CalcDesc { get; set; }
        [JsonPropertyName("compuesto")] public bool? Compuesto { get; set; }
    }
}
