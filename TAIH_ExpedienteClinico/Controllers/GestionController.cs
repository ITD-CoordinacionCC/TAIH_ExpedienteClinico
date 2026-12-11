using MediatR;
using Microsoft.AspNetCore.Mvc;
using TAIH_ExpedienteClinico.Api.Comun;
using TAIH_ExpedienteClinico.Application.Features.Diagnosticos;
using TAIH_ExpedienteClinico.Application.Features.Emergencias;
using TAIH_ExpedienteClinico.Application.Features.Gestion;

namespace TAIH_ExpedienteClinico.Api.Controllers;

/// <summary>CU-18. Acceso de emergencia.</summary>
[Route("api/accesos-emergencia")]
public sealed class AccesosEmergenciaController(ISender mediator) : ApiControllerBase(mediator)
{
    [HttpPost]
    public async Task<IActionResult> Solicitar([FromBody] Peticion<SolicitarAccesoEmergenciaCommand>? cuerpo, CancellationToken ct) =>
        Desenvolver(cuerpo, out var comando) ?? await EnviarAsync(comando, "accesoEmergencia", ct);

    [HttpGet]
    public Task<IActionResult> Listar([FromQuery] string? estado, CancellationToken ct) =>
        EnviarAsync(new ListarAccesosEmergenciaQuery(estado), "accesosEmergencia", ct);

    [HttpPost("{accesoId}/revisar")]
    public async Task<IActionResult> Revisar(string accesoId, [FromBody] Peticion<RevisarAccesoEmergenciaCommand>? cuerpo, CancellationToken ct) =>
        Desenvolver(cuerpo, out var comando) ?? await EnviarAsync(comando with { AccesoId = accesoId }, "accesoEmergencia", ct);
}

/// <summary>CU-22. Clasificación activo/pasivo.</summary>
[Route("api/expedientes")]
public sealed class ExpedientesController(ISender mediator) : ApiControllerBase(mediator)
{
    [HttpGet("propuesta-pasivos")]
    public Task<IActionResult> PropuestaPasivos(CancellationToken ct) =>
        EnviarAsync(new ProponerPasivosQuery(), "propuestaPasivos", ct);

    [HttpPost("clasificar")]
    public async Task<IActionResult> Clasificar([FromBody] Peticion<ClasificarExpedientesCommand>? cuerpo, CancellationToken ct) =>
        Desenvolver(cuerpo, out var comando) ?? await EnviarAsync(comando, "clasificacion", ct);
}

/// <summary>CU-23. Respaldos y restauración (solo administrador).</summary>
[Route("api/admin/respaldos")]
public sealed class RespaldosController(ISender mediator) : ApiControllerBase(mediator)
{
    [HttpPost]
    public Task<IActionResult> Generar(CancellationToken ct) => EnviarAsync(new GenerarRespaldoCommand(), "respaldo", ct);

    [HttpGet]
    public Task<IActionResult> Listar(CancellationToken ct) => EnviarAsync(new ListarRespaldosQuery(), "respaldos", ct);

    [HttpPost("{respaldoId}/restaurar")]
    public Task<IActionResult> Restaurar(string respaldoId, CancellationToken ct) =>
        EnviarAsync(new RestaurarRespaldoCommand(respaldoId), "respaldo", ct);
}

/// <summary>CU-24. Depuración por plazo cumplido.</summary>
[Route("api/depuraciones")]
public sealed class DepuracionesController(ISender mediator) : ApiControllerBase(mediator)
{
    [HttpGet("candidatos")]
    public Task<IActionResult> Candidatos(CancellationToken ct) =>
        EnviarAsync(new ListarCandidatosDepuracionQuery(), "candidatosDepuracion", ct);

    [HttpPost]
    public async Task<IActionResult> Registrar([FromBody] Peticion<RegistrarDepuracionCommand>? cuerpo, CancellationToken ct) =>
        Desenvolver(cuerpo, out var comando) ?? await EnviarAsync(comando, "depuracion", ct);
}

/// <summary>CU-28. Solicitudes de instancias y copia en PDF.</summary>
[Route("api/solicitudes-instancia")]
public sealed class SolicitudesInstanciaController(ISender mediator) : ApiControllerBase(mediator)
{
    [HttpPost]
    public async Task<IActionResult> Registrar([FromBody] Peticion<RegistrarSolicitudInstanciaCommand>? cuerpo, CancellationToken ct) =>
        Desenvolver(cuerpo, out var comando) ?? await EnviarAsync(comando, "solicitudInstancia", ct);

    [HttpGet]
    public Task<IActionResult> Listar([FromQuery] string? estado, CancellationToken ct) =>
        EnviarAsync(new ListarSolicitudesInstanciaQuery(estado), "solicitudesInstancia", ct);

    [HttpPost("{solicitudId}/resolver")]
    public async Task<IActionResult> Resolver(string solicitudId, [FromBody] Peticion<ResolverSolicitudInstanciaCommand>? cuerpo, CancellationToken ct) =>
        Desenvolver(cuerpo, out var comando) ?? await EnviarAsync(comando with { SolicitudId = solicitudId }, "solicitudInstancia", ct);

    [HttpPost("{solicitudId}/copia")]
    public Task<IActionResult> GenerarCopia(string solicitudId, CancellationToken ct) =>
        EnviarAsync(new GenerarCopiaCommand(solicitudId), "solicitudInstancia", ct);

    [HttpGet("{solicitudId}/copia")]
    public Task<IActionResult> DescargarCopia(string solicitudId, CancellationToken ct) =>
        DescargarAsync(new DescargarCopiaQuery(solicitudId), ct);
}

/// <summary>CU-30. Reportes agregados (sin identidad de pacientes).</summary>
[Route("api/reportes")]
public sealed class ReportesController(ISender mediator) : ApiControllerBase(mediator)
{
    [HttpGet("{tipo}")]
    public Task<IActionResult> Generar(string tipo, [FromQuery] string? desde, [FromQuery] string? hasta, CancellationToken ct) =>
        EnviarAsync(new GenerarReporteQuery(tipo, desde, hasta), "reporte", ct);
}

/// <summary>CU-09. Catálogo CIE-10.</summary>
[Route("api/catalogos")]
public sealed class CatalogosController(ISender mediator) : ApiControllerBase(mediator)
{
    [HttpGet("cie10")]
    public Task<IActionResult> Cie10([FromQuery] string? q, CancellationToken ct) =>
        EnviarAsync(new BuscarCie10Query(q), "cie10", ct);
}
