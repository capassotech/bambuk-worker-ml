namespace BambukWorkerML.Infrastructure.MercadoLibre;

public class MercadoLibreSettings
{
    public string BaseUrl { get; set; } = "https://api.mercadolibre.com";
    public string Site { get; set; } = "MLA";
    public string OAuthTokenUrl { get; set; } = "https://api.mercadolibre.com/oauth/token";
}
