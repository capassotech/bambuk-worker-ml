using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace BambukWorkerML.Infrastructure.Andretich;

public abstract class AndretichServiceBase
{
    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly HttpClient _httpClient;
    private readonly AndretichApiSettings _settings;
    protected readonly ILogger Logger;

    private static readonly SemaphoreSlim _tokenLock = new(1, 1);
    private static string? _accessToken;
    private static string? _refreshToken;
    private static DateTime _tokenExpiry = DateTime.MinValue;

    protected AndretichServiceBase(
        HttpClient httpClient,
        IOptions<AndretichApiSettings> settings,
        ILogger logger)
    {
        _httpClient = httpClient;
        _settings = settings.Value;
        Logger = logger;
    }


    protected async Task<T?> GetAsync<T>(string url, CancellationToken cancellationToken, bool lanzarSiFalla = false)
    {
        var response = await SendWithAuthAsync(HttpMethod.Get, url, content: null, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            Logger.LogWarning("GET {Url} → Status: {Status}. Body: {Body}", url, response.StatusCode, body[..Math.Min(500, body.Length)]);

            if (lanzarSiFalla)
                throw new AndretichHttpException(url, response.StatusCode, body[..Math.Min(500, body.Length)]);

            return default;
        }

        var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
        Logger.LogInformation("GET {Url} → Status: {Status}. Body: {Body}", url, response.StatusCode, responseBody[..Math.Min(2000, responseBody.Length)]);
        return JsonSerializer.Deserialize<T>(responseBody, _jsonOptions);
    }

    protected async Task<BinaryResult?> GetBytesAsync(string url, CancellationToken cancellationToken)
    {
        using var response = await SendWithAuthAsync(HttpMethod.Get, url, content: null, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            Logger.LogWarning("GET {Url} → Status: {Status}. Body: {Body}", url, response.StatusCode, body[..Math.Min(500, body.Length)]);
            return null;
        }

        var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        var fileName = response.Content.Headers.ContentDisposition?.FileNameStar
            ?? response.Content.Headers.ContentDisposition?.FileName?.Trim('"');
        return new BinaryResult(bytes, fileName);
    }

    protected async Task<TResponse?> PostAsync<TResponse>(string url, object body, CancellationToken cancellationToken, bool lanzarSiFalla = false)
    {
        var content = JsonContent.Create(body);
        var jsonLog = await content.ReadAsStringAsync(cancellationToken);
        Logger.LogInformation("POST {Url} → Body: {Body}", url, jsonLog);
        var response = await SendWithAuthAsync(HttpMethod.Post, url, content, cancellationToken);

        var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            Logger.LogWarning("POST {Url} → Status: {Status}. Body: {Body}", url, response.StatusCode, responseBody[..Math.Min(500, responseBody.Length)]);

            if (lanzarSiFalla)
                throw new AndretichHttpException(url, response.StatusCode, responseBody[..Math.Min(500, responseBody.Length)]);

            return default;
        }

        Logger.LogInformation("POST {Url} → Status: {Status}. Response: {Body}", url, response.StatusCode, responseBody[..Math.Min(2000, responseBody.Length)]);
        return JsonSerializer.Deserialize<TResponse>(responseBody, _jsonOptions);
    }


    private async Task<HttpResponseMessage> SendWithAuthAsync(HttpMethod method, string url, HttpContent? content, CancellationToken cancellationToken)
    {
        await EnsureValidTokenAsync(cancellationToken);
        var response = await SendRequestAsync(method, url, content, cancellationToken);

        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            _accessToken = null;
            await EnsureValidTokenAsync(cancellationToken);
            response = await SendRequestAsync(method, url, content, cancellationToken);
        }

        return response;
    }

    private async Task<HttpResponseMessage> SendRequestAsync(HttpMethod method, string url, HttpContent? content, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, url) { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _accessToken);
        return await _httpClient.SendAsync(request, cancellationToken);
    }

    private async Task EnsureValidTokenAsync(CancellationToken cancellationToken)
    {
        if (!string.IsNullOrEmpty(_accessToken) && DateTime.UtcNow < _tokenExpiry.AddMinutes(-2))
            return;

        await _tokenLock.WaitAsync(cancellationToken);
        try
        {
            if (!string.IsNullOrEmpty(_accessToken) && DateTime.UtcNow < _tokenExpiry.AddMinutes(-2))
                return;

            if (!string.IsNullOrEmpty(_refreshToken))
                await TryRefreshAsync(cancellationToken);
            else
                await LoginAsync(cancellationToken);
        }
        finally
        {
            _tokenLock.Release();
        }
    }

    private async Task LoginAsync(CancellationToken cancellationToken)
    {
        var response = await _httpClient.PostAsJsonAsync("/auth/login", new
        {
            username = _settings.Username,
            password = _settings.Password
        }, cancellationToken);

        if (!response.IsSuccessStatusCode)
            throw new UnauthorizedAccessException($"No se pudo autenticar contra ServiciosAndretichAPI. Status: {response.StatusCode}");

        var result = await response.Content.ReadFromJsonAsync<AuthResult>(cancellationToken: cancellationToken);
        ApplyToken(result!);
    }

    private async Task TryRefreshAsync(CancellationToken cancellationToken)
    {
        try
        {
            var response = await _httpClient.PostAsJsonAsync("/auth/refresh", new { refreshToken = _refreshToken }, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                _refreshToken = null;
                _accessToken = null;
                await LoginAsync(cancellationToken);
                return;
            }

            var result = await response.Content.ReadFromJsonAsync<AuthResult>(cancellationToken: cancellationToken);
            ApplyToken(result!);
        }
        catch
        {
            _refreshToken = null;
            _accessToken = null;
            await LoginAsync(cancellationToken);
        }
    }

    private static void ApplyToken(AuthResult result)
    {
        _accessToken = result.AccessToken;
        _refreshToken = result.RefreshToken;
        _tokenExpiry = result.ExpiresAt;
    }

    protected sealed record BinaryResult(byte[] Content, string? FileName);

    private class AuthResult
    {
        [JsonPropertyName("accessToken")]
        public string AccessToken { get; set; } = string.Empty;

        [JsonPropertyName("refreshToken")]
        public string? RefreshToken { get; set; }

        [JsonPropertyName("expiresAt")]
        public DateTime ExpiresAt { get; set; }
    }
}
