using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.Logging;
using TAIH_ExpedienteClinico.Application.Comun.Abstracciones;

namespace TAIH_ExpedienteClinico.Infrastructure.Integraciones;

/// <summary>TS-B simulado: conoce al personal de ejemplo de CLAUDE.md 11; cualquier otro UUID no existe.</summary>
public sealed class PersonalSimulado : IPersonalClient
{
    private static readonly Dictionary<string, DatosPersonal> Conocidos = new()
    {
        ["b2c3d4e5-f6a7-4b8c-9d0e-1f2a3b4c5d6e"] = new("b2c3d4e5-f6a7-4b8c-9d0e-1f2a3b4c5d6e", "Dra. Ana Martínez Soto",
            "MEDICO", "Medicina interna", "12345678", "MATUTINO", true),
        ["c3d4e5f6-a7b8-4c9d-8e1f-2a3b4c5d6e7f"] = new("c3d4e5f6-a7b8-4c9d-8e1f-2a3b4c5d6e7f", "Lic. Pedro Ruiz Gómez",
            "TECNICO_RADIOLOGO", "Imagenología", "87654321", "VESPERTINO", true)
    };

    public Task<DatosPersonal?> ObtenerAsync(string personalUuid, CancellationToken ct) =>
        Task.FromResult(Conocidos.GetValueOrDefault(personalUuid));
}

/// <summary>
/// TS-B real: <c>GET {BaseUrl}/api/personal/{personalUuid}</c> con los campos que aceptó Trabajo Social (13.3:
/// puesto, especialidad, turno, activo). Cualquier falla devuelve null (se muestra el UUID).
/// </summary>
public sealed class PersonalHttp(HttpClient http, ITokenServicioProvider tokens, ILogger<PersonalHttp> logger) : IPersonalClient
{
    public async Task<DatosPersonal?> ObtenerAsync(string personalUuid, CancellationToken ct)
    {
        try
        {
            using var peticion = new HttpRequestMessage(HttpMethod.Get, $"api/personal/{Uri.EscapeDataString(personalUuid)}");
            peticion.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await tokens.ObtenerAsync(ct));
            using var respuesta = await http.SendAsync(peticion, ct);
            if (!respuesta.IsSuccessStatusCode)
            {
                return null;
            }

            var cuerpo = await respuesta.Content.ReadFromJsonAsync<RespuestaContrato<DatosPersonal>>(ct);
            return cuerpo?.Data?.Attributes;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            logger.LogWarning(ex, "No se pudo consultar el personal {PersonalUuid} a Trabajo Social (TS-B).", personalUuid);
            return null;
        }
    }
}
