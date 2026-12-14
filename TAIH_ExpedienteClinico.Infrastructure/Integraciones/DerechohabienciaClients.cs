using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using TAIH_ExpedienteClinico.Application.Comun.Abstracciones;

namespace TAIH_ExpedienteClinico.Infrastructure.Integraciones;

/// <summary>
/// TS-A simulado mientras Trabajo Social no publique su API. Respuesta según el inicio de la CURP, que coincide con las
/// CURP de prueba de Trabajo Social (CLAUDE.md 13.3): <c>VIGE900101HDGRRS01</c> vigente (TITULAR hasta 2027-12-31),
/// <c>VENC850505MDGRRS02</c> vencida (BENEFICIARIO), <c>NOEX000000HDGRRS00</c> no existe.
/// <c>VENC</c> → vencida · <c>NOEX</c> → no es derechohabiente · <c>CAID</c> → servicio no disponible · otra → vigente.
/// </summary>
public sealed class DerechohabienciaSimulada : IDerechohabienciaClient
{
    public const string PrefijoVencida = "VENC";
    public const string PrefijoInexistente = "NOEX";
    public const string PrefijoNoDisponible = "CAID";

    public Task<ConsultaDerechohabiencia> ConsultarAsync(string? curp, string? numeroAfiliacion, CancellationToken ct)
    {
        var clave = curp ?? string.Empty;
        var datos = new DatosDerechohabiencia(
            numeroAfiliacion ?? $"AF-{clave[..Math.Min(10, clave.Length)]}",
            clave,
            clave.StartsWith(PrefijoVencida, StringComparison.Ordinal) ? "BENEFICIARIO" : "TITULAR",
            Vigente: !clave.StartsWith(PrefijoVencida, StringComparison.Ordinal),
            VigenteHasta: clave.StartsWith(PrefijoVencida, StringComparison.Ordinal) ? "2025-12-31" : "2027-12-31",
            ClinicaAdscripcion: "UMF Durango 01");

        var resultado = clave switch
        {
            _ when clave.StartsWith(PrefijoNoDisponible, StringComparison.Ordinal) => new ConsultaDerechohabiencia(EstadoDerechohabiencia.NoDisponible, null),
            _ when clave.StartsWith(PrefijoInexistente, StringComparison.Ordinal) => new ConsultaDerechohabiencia(EstadoDerechohabiencia.Inexistente, null),
            _ when clave.StartsWith(PrefijoVencida, StringComparison.Ordinal) => new ConsultaDerechohabiencia(EstadoDerechohabiencia.Vencida, datos),
            _ => new ConsultaDerechohabiencia(EstadoDerechohabiencia.Vigente, datos)
        };
        return Task.FromResult(resultado);
    }
}

/// <summary>
/// TS-A real: <c>GET {BaseUrl}/api/derechohabiencias?curp=&amp;numeroAfiliacion=</c> con el token de servicio de EXP.
/// 404 → inexistente (CU-01 flujo 2a); caída, timeout de 5 s o error → no disponible (flujo 2b). Campos extra se ignoran.
/// </summary>
public sealed class DerechohabienciaHttp(HttpClient http, ITokenServicioProvider tokens, ILogger<DerechohabienciaHttp> logger) : IDerechohabienciaClient
{
    public async Task<ConsultaDerechohabiencia> ConsultarAsync(string? curp, string? numeroAfiliacion, CancellationToken ct)
    {
        try
        {
            var url = $"api/derechohabiencias?curp={Uri.EscapeDataString(curp ?? string.Empty)}&numeroAfiliacion={Uri.EscapeDataString(numeroAfiliacion ?? string.Empty)}";
            using var peticion = new HttpRequestMessage(HttpMethod.Get, url);
            peticion.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await tokens.ObtenerAsync(ct));

            using var respuesta = await http.SendAsync(peticion, ct);
            if (respuesta.StatusCode == HttpStatusCode.NotFound)
            {
                return new ConsultaDerechohabiencia(EstadoDerechohabiencia.Inexistente, null);
            }

            if (!respuesta.IsSuccessStatusCode)
            {
                logger.LogWarning("Trabajo Social (TS-A) respondió {Estado}.", (int)respuesta.StatusCode);
                return new ConsultaDerechohabiencia(EstadoDerechohabiencia.NoDisponible, null);
            }

            using var cuerpo = await JsonDocument.ParseAsync(await respuesta.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            var primera = PrimerElemento(cuerpo.RootElement);
            if (primera is null)
            {
                return new ConsultaDerechohabiencia(EstadoDerechohabiencia.Inexistente, null);
            }

            var datos = new DatosDerechohabiencia(
                primera.NumeroAfiliacion ?? string.Empty, primera.Curp ?? curp ?? string.Empty, primera.Tipo ?? string.Empty,
                primera.Vigente, primera.VigenteHasta, primera.ClinicaAdscripcion);
            return new ConsultaDerechohabiencia(primera.Vigente ? EstadoDerechohabiencia.Vigente : EstadoDerechohabiencia.Vencida, datos);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            logger.LogWarning(ex, "No se pudo consultar la derechohabiencia a Trabajo Social (TS-A).");
            return new ConsultaDerechohabiencia(EstadoDerechohabiencia.NoDisponible, null);
        }
    }

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Primera derechohabiencia de la lista. Acepta la forma del contrato (<c>data.attributes</c> es un arreglo) y la que
    /// publica Trabajo Social (<c>data</c> es un arreglo de recursos <c>{ type, attributes }</c>, estilo JSON:API).
    /// </summary>
    private static DerechohabienciaJson? PrimerElemento(JsonElement raiz)
    {
        if (!raiz.TryGetProperty("data", out var data))
        {
            return null;
        }

        JsonElement? elemento = data.ValueKind switch
        {
            JsonValueKind.Array when data.GetArrayLength() > 0 && data[0].TryGetProperty("attributes", out var atributos) => atributos,
            JsonValueKind.Object when data.TryGetProperty("attributes", out var lista)
                && lista.ValueKind == JsonValueKind.Array && lista.GetArrayLength() > 0 => lista[0],
            _ => null
        };
        return elemento?.Deserialize<DerechohabienciaJson>(Web);
    }

    private sealed record DerechohabienciaJson(
        string? NumeroAfiliacion, string? Curp, string? Tipo, bool Vigente, string? VigenteHasta, string? ClinicaAdscripcion);
}

/// <summary>Envoltura de respuesta del contrato: <c>{ "data": { "type", "attributes" } }</c>.</summary>
public sealed record RespuestaContrato<T>([property: JsonPropertyName("data")] DatosContrato<T>? Data);

public sealed record DatosContrato<T>(
    [property: JsonPropertyName("type")] string? Type,
    [property: JsonPropertyName("attributes")] T? Attributes);
