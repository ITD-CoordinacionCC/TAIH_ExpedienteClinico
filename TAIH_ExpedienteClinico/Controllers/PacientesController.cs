using MediatR;
using Microsoft.AspNetCore.Mvc;
using TAIH_ExpedienteClinico.Api.Comun;
using TAIH_ExpedienteClinico.Application.Features.Alergias;
using TAIH_ExpedienteClinico.Application.Features.Diagnosticos;
using TAIH_ExpedienteClinico.Application.Features.Documentos;
using TAIH_ExpedienteClinico.Application.Features.Pacientes;

namespace TAIH_ExpedienteClinico.Api.Controllers;

/// <summary>Pacientes y expediente: EXP-1, EXP-2, EXP-3, EXP-4, EXP-9 (contrato) y CU-04, CU-07, CU-09, CU-21 (internos).</summary>
[Route("api/pacientes")]
public sealed class PacientesController(ISender mediator) : ApiControllerBase(mediator)
{
    /// <summary>EXP-1. Buscar paciente (al menos un filtro).</summary>
    [HttpGet]
    public Task<IActionResult> Buscar(
        [FromQuery] string? curp, [FromQuery] string? numeroExpediente, [FromQuery] string? numeroAfiliacion, [FromQuery] string? nombre,
        CancellationToken ct) =>
        EnviarAsync(new BuscarPacientesQuery(curp, numeroExpediente, numeroAfiliacion, nombre), "pacientes", ct);

    /// <summary>EXP-2. Ficha del paciente.</summary>
    [HttpGet("{pacienteUuid}")]
    public Task<IActionResult> Ficha(string pacienteUuid, CancellationToken ct) =>
        EnviarAsync(new ObtenerFichaPacienteQuery(pacienteUuid), "paciente", ct);

    /// <summary>EXP-3. Abrir expediente (CE, URG y Registro).</summary>
    [HttpPost]
    public async Task<IActionResult> Abrir([FromBody] Peticion<AbrirExpedienteCommand>? cuerpo, CancellationToken ct) =>
        Desenvolver(cuerpo, out var comando) ?? await EnviarAsync(comando, "paciente", ct);

    /// <summary>CU-04. Editar identificación y contacto.</summary>
    [HttpPut("{pacienteUuid}")]
    public async Task<IActionResult> Actualizar(string pacienteUuid, [FromBody] Peticion<ActualizarPacienteCommand>? cuerpo, CancellationToken ct) =>
        Desenvolver(cuerpo, out var comando) ?? await EnviarAsync(comando with { PacienteUuid = pacienteUuid }, "paciente", ct);

    /// <summary>15.5. Completar la identidad de un paciente que llegó sin identificar.</summary>
    [HttpPut("{pacienteUuid}/identidad")]
    public async Task<IActionResult> CompletarIdentidad(
        string pacienteUuid, [FromBody] Peticion<CompletarIdentidadCommand>? cuerpo, CancellationToken ct) =>
        Desenvolver(cuerpo, out var comando) ?? await EnviarAsync(comando with { PacienteUuid = pacienteUuid }, "paciente", ct);

    /// <summary>EXP-4. Resumen clínico y alertas.</summary>
    [HttpGet("{pacienteUuid}/resumen-clinico")]
    public Task<IActionResult> Resumen(string pacienteUuid, CancellationToken ct) =>
        EnviarAsync(new ObtenerResumenClinicoQuery(pacienteUuid), "resumenClinico", ct);

    /// <summary>EXP-9. Documentos del paciente, del más reciente al más antiguo.</summary>
    [HttpGet("{pacienteUuid}/documentos")]
    public Task<IActionResult> Documentos(string pacienteUuid, [FromQuery] string? tipoDocumento, [FromQuery] string? desde, CancellationToken ct) =>
        EnviarAsync(new ListarDocumentosPacienteQuery(pacienteUuid, tipoDocumento, desde), "documentosClinicos", ct);

    /// <summary>CU-21. Historial de atenciones.</summary>
    [HttpGet("{pacienteUuid}/historial-atenciones")]
    public Task<IActionResult> Historial(string pacienteUuid, CancellationToken ct) =>
        EnviarAsync(new ObtenerHistorialAtencionesQuery(pacienteUuid), "historialAtenciones", ct);

    /// <summary>CU-07. Alergias del paciente (activas e inactivas).</summary>
    [HttpGet("{pacienteUuid}/alergias")]
    public Task<IActionResult> Alergias(string pacienteUuid, CancellationToken ct) =>
        EnviarAsync(new ListarAlergiasQuery(pacienteUuid), "alergias", ct);

    /// <summary>CU-07. Registrar alergia.</summary>
    [HttpPost("{pacienteUuid}/alergias")]
    public async Task<IActionResult> RegistrarAlergia(string pacienteUuid, [FromBody] Peticion<RegistrarAlergiaCommand>? cuerpo, CancellationToken ct) =>
        Desenvolver(cuerpo, out var comando) ?? await EnviarAsync(comando with { PacienteUuid = pacienteUuid }, "alergia", ct);

    /// <summary>CU-07. Inactivar alergia (<c>{ "activa": false }</c>).</summary>
    [HttpPatch("{pacienteUuid}/alergias/{alergiaId}")]
    public async Task<IActionResult> InactivarAlergia(
        string pacienteUuid, string alergiaId, [FromBody] Peticion<InactivarAlergiaCommand>? cuerpo, CancellationToken ct) =>
        Desenvolver(cuerpo, out var comando)
        ?? await EnviarAsync(comando with { PacienteUuid = pacienteUuid, AlergiaId = alergiaId }, "alergia", ct);

    /// <summary>13.8. Diagnósticos del paciente con su id.</summary>
    [HttpGet("{pacienteUuid}/diagnosticos")]
    public Task<IActionResult> Diagnosticos(string pacienteUuid, CancellationToken ct) =>
        EnviarAsync(new ListarDiagnosticosQuery(pacienteUuid), "diagnosticos", ct);

    /// <summary>13.8. Marcar un diagnóstico como no vigente (<c>{ "vigente": false }</c>) o crónico (<c>{ "cronico": true }</c>).</summary>
    [HttpPatch("{pacienteUuid}/diagnosticos/{diagnosticoId}")]
    public async Task<IActionResult> ActualizarDiagnostico(
        string pacienteUuid, string diagnosticoId, [FromBody] Peticion<ActualizarDiagnosticoCommand>? cuerpo, CancellationToken ct) =>
        Desenvolver(cuerpo, out var comando)
        ?? await EnviarAsync(comando with { PacienteUuid = pacienteUuid, DiagnosticoId = diagnosticoId }, "diagnostico", ct);

    /// <summary>CU-09. Registrar padecimiento crónico.</summary>
    [HttpPost("{pacienteUuid}/padecimientos-cronicos")]
    public async Task<IActionResult> RegistrarCronico(
        string pacienteUuid, [FromBody] Peticion<RegistrarPadecimientoCronicoCommand>? cuerpo, CancellationToken ct) =>
        Desenvolver(cuerpo, out var comando) ?? await EnviarAsync(comando with { PacienteUuid = pacienteUuid }, "diagnostico", ct);
}
