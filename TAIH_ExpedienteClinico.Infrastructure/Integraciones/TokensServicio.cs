using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace TAIH_ExpedienteClinico.Infrastructure.Integraciones;

/// <summary>
/// Token de servicio de Expediente para llamar a otros módulos (TS-A, TS-B). Lo emite Seguridad, el único emisor
/// (CLAUDE.md 14.3): Expediente nunca firma tokens. Implementaciones: Simulado y Seguridad, por configuración.
/// </summary>
public interface ITokenServicioProvider
{
    Task<string> ObtenerAsync(CancellationToken ct);
}

/// <summary>Mientras Seguridad no emita tokens de servicio: texto fijo (las llamadas a TS también están simuladas).</summary>
public sealed class TokenServicioSimulado : ITokenServicioProvider
{
    public const string Valor = "token-servicio-simulado-expediente";

    public Task<string> ObtenerAsync(CancellationToken ct) => Task.FromResult(Valor);
}

/// <summary>
/// OAuth2 client_credentials contra <c>POST {Seguridad:Url}/api/auth/token</c>. Guarda el token en caché y lo
/// renueva un minuto antes de que expire. El secreto llega por <c>SEG_CLIENT_SECRET</c>.
/// </summary>
public sealed class TokenServicioSeguridad(
    IHttpClientFactory fabrica,
    IOptions<SeguridadOpciones> opciones,
    TimeProvider reloj) : ITokenServicioProvider, IDisposable
{
    public const string NombreCliente = "seguridad-tokens";
    private static readonly TimeSpan Margen = TimeSpan.FromMinutes(1);

    private readonly SemaphoreSlim _candado = new(1, 1);
    private string? _token;
    private DateTimeOffset _expira;

    public async Task<string> ObtenerAsync(CancellationToken ct)
    {
        if (_token is not null && reloj.GetUtcNow() < _expira - Margen)
        {
            return _token;
        }

        await _candado.WaitAsync(ct);
        try
        {
            if (_token is not null && reloj.GetUtcNow() < _expira - Margen)
            {
                return _token;
            }

            var seguridad = opciones.Value;
            using var formulario = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_id"] = seguridad.ClientId,
                ["client_secret"] = seguridad.ClientSecret
            });

            using var respuesta = await fabrica.CreateClient(NombreCliente).PostAsync("api/auth/token", formulario, ct);
            respuesta.EnsureSuccessStatusCode();
            var token = await respuesta.Content.ReadFromJsonAsync<RespuestaToken>(ct)
                        ?? throw new HttpRequestException("Seguridad respondió sin token.");

            _token = token.AccessToken;
            _expira = reloj.GetUtcNow().AddSeconds(token.ExpiresIn);
            return _token;
        }
        finally
        {
            _candado.Release();
        }
    }

    public void Dispose() => _candado.Dispose();

    private sealed record RespuestaToken(
        [property: JsonPropertyName("access_token")] string AccessToken,
        [property: JsonPropertyName("expires_in")] int ExpiresIn);
}
