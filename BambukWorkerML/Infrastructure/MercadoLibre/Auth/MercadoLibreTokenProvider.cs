using BambukWorkerML.Interfaces;
using BambukWorkerML.Infrastructure.MercadoLibre;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Collections.Concurrent;
using System.Data;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace BambukWorkerML.Infrastructure.MercadoLibre.Auth;

/// <summary>
/// Singleton: los locks por cuenta tienen que ser compartidos por todos los workers.
/// Protección en dos niveles:
///  1) SemaphoreSlim por cuenta (mismo proceso).
///  2) sp_getapplock en SQL Server (otras instancias del worker).
/// </summary>
public sealed class MercadoLibreTokenProvider(
    IHttpClientFactory httpClientFactory,
    IOptions<MercadoLibreSettings> settings,
    IConfiguration configuration,
    ILogger<MercadoLibreTokenProvider> logger) : IMercadoLibreTokenProvider
{
    private static readonly TimeSpan MargenExpiracion = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan TimeoutRefresh = TimeSpan.FromSeconds(45);
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };
    private static readonly ConcurrentDictionary<int, SemaphoreSlim> Locks = new();

    private readonly MercadoLibreSettings _settings = settings.Value;

    public async Task<string> ObtenerTokenAsync(int idCuenta, CancellationToken cancellationToken = default)
    {
        var cuenta = await LeerCuentaAsync(idCuenta, cancellationToken);
        if (EstaVigente(cuenta))
            return cuenta.Token!;

        var semaforo = Locks.GetOrAdd(idCuenta, _ => new SemaphoreSlim(1, 1));
        await semaforo.WaitAsync(cancellationToken);
        try
        {
            return await RefrescarConLockDeBaseAsync(idCuenta, cancellationToken);
        }
        finally
        {
            semaforo.Release();
        }
    }

    private async Task<string> RefrescarConLockDeBaseAsync(int idCuenta, CancellationToken callerToken)
    {
        using var cts = new CancellationTokenSource(TimeoutRefresh);
        var ct = cts.Token;

        await using var conn = new SqlConnection(ObtenerConnectionString());
        await conn.OpenAsync(ct);

        var lockResource = $"ml_token_refresh_{idCuenta}";
        await AdquirirAppLockAsync(conn, lockResource, ct);
        try
        {
            var cuenta = await LeerCuentaAsync(idCuenta, ct);
            if (EstaVigente(cuenta))
                return cuenta.Token!;

            if (string.IsNullOrWhiteSpace(cuenta.RefreshToken))
                throw new InvalidOperationException(
                    $"La cuenta ML {idCuenta} no tiene refresh_token guardado. Hay que reconectarla desde Cuentas.");

            if (string.IsNullOrWhiteSpace(cuenta.ClientId) || string.IsNullOrWhiteSpace(cuenta.ClientSecret))
                throw new InvalidOperationException($"La cuenta ML {idCuenta} no tiene client_id o client_secret configurados.");

            var tokenResp = await LlamarRefreshAsync(idCuenta, cuenta, ct);

            var nuevoRefresh = string.IsNullOrWhiteSpace(tokenResp.RefreshToken)
                ? cuenta.RefreshToken
                : tokenResp.RefreshToken;

            await GuardarAsync(conn, idCuenta, tokenResp.AccessToken, nuevoRefresh!, tokenResp.ExpiresIn, ct);

            logger.LogInformation("Token ML refrescado para cuenta {IdCuenta}.", idCuenta);
            return tokenResp.AccessToken;
        }
        catch (OperationCanceledException) when (!callerToken.IsCancellationRequested)
        {
            throw new InvalidOperationException($"Se agotó el tiempo renovando el acceso de la cuenta ML {idCuenta}. Reintentá en unos segundos.");
        }
        finally
        {
            await LiberarAppLockAsync(conn, lockResource);
        }
    }

    private async Task<MlRefreshResponse> LlamarRefreshAsync(int idCuenta, CuentaTokenInfo cuenta, CancellationToken ct)
    {
        var httpClient = httpClientFactory.CreateClient(nameof(MercadoLibreTokenProvider));
        var tokenUrl = string.IsNullOrWhiteSpace(_settings.OAuthTokenUrl)
            ? "https://api.mercadolibre.com/oauth/token"
            : _settings.OAuthTokenUrl;

        using var req = new HttpRequestMessage(HttpMethod.Post, tokenUrl)
        {
            Content = new FormUrlEncodedContent(
            [
                new("grant_type", "refresh_token"),
                new("client_id", cuenta.ClientId!),
                new("client_secret", cuenta.ClientSecret!),
                new("refresh_token", cuenta.RefreshToken!)
            ])
        };
        req.Headers.Add("accept", "application/json");

        using var resp = await httpClient.SendAsync(req, ct);
        var json = await resp.Content.ReadAsStringAsync(ct);

        if (!resp.IsSuccessStatusCode)
        {
            logger.LogError("ML rechazó el refresh de la cuenta {IdCuenta} [{Status}]: {Body}", idCuenta, (int)resp.StatusCode, json);
            var detalle = TryParse(json)?.Error;
            throw new InvalidOperationException(
                $"Mercado Libre rechazó la renovación del acceso de la cuenta {idCuenta}" +
                (detalle is null ? "." : $" ({detalle}).") +
                " La autorización venció o fue revocada: hay que reconectar la cuenta desde Cuentas.");
        }

        var tokenResp = TryParse(json);
        if (tokenResp is null || string.IsNullOrWhiteSpace(tokenResp.AccessToken))
            throw new InvalidOperationException("Respuesta de token inválida de Mercado Libre.");

        return tokenResp;
    }

    private static MlRefreshResponse? TryParse(string json)
    {
        try { return JsonSerializer.Deserialize<MlRefreshResponse>(json, JsonOptions); }
        catch (JsonException) { return null; }
    }

    private static bool EstaVigente(CuentaTokenInfo c) =>
        !string.IsNullOrWhiteSpace(c.Token)
        && c.Updated.AddSeconds(c.ExpiresIn) - MargenExpiracion > DateTime.Now;

    private async Task<CuentaTokenInfo> LeerCuentaAsync(int idCuenta, CancellationToken ct)
    {
        await using var conn = new SqlConnection(ObtenerConnectionString());
        await conn.OpenAsync(ct);

        await using var cmd = new SqlCommand(
            "SELECT token, updated, expires_in, client_id, client_secret, refresh_token FROM dbo.cuentas_ml WHERE id_cuenta = @cuenta", conn);
        cmd.Parameters.AddWithValue("@cuenta", idCuenta);

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
            throw new InvalidOperationException($"No se encontró cuenta ML con id {idCuenta}.");

        return new CuentaTokenInfo(
            Token: reader.IsDBNull(0) ? null : reader.GetString(0),
            Updated: reader.IsDBNull(1) ? DateTime.MinValue : reader.GetDateTime(1),
            ExpiresIn: reader.IsDBNull(2) ? 0 : reader.GetInt32(2),
            ClientId: reader.IsDBNull(3) ? null : reader.GetString(3),
            ClientSecret: reader.IsDBNull(4) ? null : reader.GetString(4),
            RefreshToken: reader.IsDBNull(5) ? null : reader.GetString(5));
    }

    private static async Task GuardarAsync(SqlConnection conn, int idCuenta, string accessToken, string refreshToken, int expiresIn, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(
            "UPDATE dbo.cuentas_ml SET token = @token, refresh_token = @refresh, updated = @updated, expires_in = @expires WHERE id_cuenta = @cuenta",
            conn);
        cmd.Parameters.AddWithValue("@token", accessToken);
        cmd.Parameters.AddWithValue("@refresh", refreshToken);
        cmd.Parameters.AddWithValue("@updated", DateTime.Now);
        cmd.Parameters.AddWithValue("@expires", expiresIn);
        cmd.Parameters.AddWithValue("@cuenta", idCuenta);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task AdquirirAppLockAsync(SqlConnection conn, string resource, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("sp_getapplock", conn) { CommandType = CommandType.StoredProcedure };
        cmd.Parameters.AddWithValue("@Resource", resource);
        cmd.Parameters.AddWithValue("@LockMode", "Exclusive");
        cmd.Parameters.AddWithValue("@LockOwner", "Session");
        cmd.Parameters.AddWithValue("@LockTimeout", 40000);
        var ret = new SqlParameter("@ret", SqlDbType.Int) { Direction = ParameterDirection.ReturnValue };
        cmd.Parameters.Add(ret);
        await cmd.ExecuteNonQueryAsync(ct);

        if ((int)ret.Value < 0)
            throw new InvalidOperationException("No se pudo obtener el lock para renovar el acceso de ML. Reintentá en unos segundos.");
    }

    private async Task LiberarAppLockAsync(SqlConnection conn, string resource)
    {
        try
        {
            await using var cmd = new SqlCommand("sp_releaseapplock", conn) { CommandType = CommandType.StoredProcedure };
            cmd.Parameters.AddWithValue("@Resource", resource);
            cmd.Parameters.AddWithValue("@LockOwner", "Session");
            await cmd.ExecuteNonQueryAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "No se pudo liberar explícitamente el applock {Resource}.", resource);
        }
    }

    private string ObtenerConnectionString() =>
        configuration.GetConnectionString("BambukDB")
        ?? throw new InvalidOperationException("Connection string 'BambukDB' no configurada.");

    private sealed record CuentaTokenInfo(
        string? Token, DateTime Updated, int ExpiresIn, string? ClientId, string? ClientSecret, string? RefreshToken);

    private sealed class MlRefreshResponse
    {
        [JsonPropertyName("access_token")] public string AccessToken { get; set; } = string.Empty;
        [JsonPropertyName("refresh_token")] public string? RefreshToken { get; set; }
        [JsonPropertyName("expires_in")] public int ExpiresIn { get; set; }
        [JsonPropertyName("error")] public string? Error { get; set; }
    }
}
