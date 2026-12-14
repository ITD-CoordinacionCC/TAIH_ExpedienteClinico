using MediatR;
using Microsoft.AspNetCore.Mvc;
using TAIH_ExpedienteClinico.Api.Comun;
using TAIH_ExpedienteClinico.Application.Features.Addenda;
using TAIH_ExpedienteClinico.Application.Features.Documentos;
using TAIH_ExpedienteClinico.Application.Features.Fallecimientos;

namespace TAIH_ExpedienteClinico.Api.Controllers;

/// <summary>EXP-5 y EXP-7 (contrato); borradores, firma (CU-25), solicitud de addendum (CU-26) y descarga de archivo.</summary>
[Route("api/documentos-clinicos")]
public sealed class DocumentosClinicosController(ISender mediator) : ApiControllerBase(mediator)
{
    /// <summary>EXP-5. Registrar documento clínico.</summary>
    [HttpPost]
    public async Task<IActionResult> Registrar([FromBody] Peticion<RegistrarDocumentoClinicoCommand>? cuerpo, CancellationToken ct) =>
        Desenvolver(cuerpo, out var comando) ?? await EnviarAsync(comando, "documentoClinico", ct);

    /// <summary>EXP-7. Consultar un documento.</summary>
    [HttpGet("{folioDocumento}")]
    public Task<IActionResult> Obtener(string folioDocumento, CancellationToken ct) =>
        EnviarAsync(new ObtenerDocumentoQuery(folioDocumento), "documentoClinico", ct);

    /// <summary>Editar un borrador propio.</summary>
    [HttpPut("{folioDocumento}")]
    public async Task<IActionResult> ActualizarBorrador(string folioDocumento, [FromBody] Peticion<ActualizarBorradorCommand>? cuerpo, CancellationToken ct) =>
        Desenvolver(cuerpo, out var comando) ?? await EnviarAsync(comando with { FolioDocumento = folioDocumento }, "documentoClinico", ct);

    /// <summary>CU-25. Firmar y cerrar un borrador.</summary>
    [HttpPost("{folioDocumento}/firmar")]
    public Task<IActionResult> Firmar(string folioDocumento, CancellationToken ct) =>
        EnviarAsync(new FirmarDocumentoCommand(folioDocumento), "documentoClinico", ct);

    /// <summary>CU-26. El autor solicita un addendum.</summary>
    [HttpPost("{folioDocumento}/addendum-solicitudes")]
    public async Task<IActionResult> SolicitarAddendum(string folioDocumento, [FromBody] Peticion<SolicitarAddendumCommand>? cuerpo, CancellationToken ct) =>
        Desenvolver(cuerpo, out var comando) ?? await EnviarAsync(comando with { FolioDocumento = folioDocumento }, "solicitudAddendum", ct);

    /// <summary>Descarga el archivo adjunto (PDF/PNG/JPEG) de un documento.</summary>
    [HttpGet("{folioDocumento}/archivo")]
    public Task<IActionResult> Archivo(string folioDocumento, CancellationToken ct) =>
        DescargarAsync(new DescargarArchivoDocumentoQuery(folioDocumento), ct);
}

/// <summary>EXP-6. Adjuntar resultado o documento externo (IMG, TS y usuarios EXP).</summary>
[Route("api/documentos-adjuntos")]
public sealed class DocumentosAdjuntosController(ISender mediator) : ApiControllerBase(mediator)
{
    [HttpPost]
    public async Task<IActionResult> Registrar([FromBody] Peticion<RegistrarDocumentoAdjuntoCommand>? cuerpo, CancellationToken ct) =>
        Desenvolver(cuerpo, out var comando) ?? await EnviarAsync(comando, "documentoAdjunto", ct);
}

/// <summary>EXP-8. Registrar fallecimiento: solo usuarios de Expediente (EXP_MEDICO o EXP_REGISTRO).</summary>
[Route("api/fallecimientos")]
public sealed class FallecimientosController(ISender mediator) : ApiControllerBase(mediator)
{
    [HttpPost]
    public async Task<IActionResult> Registrar([FromBody] Peticion<RegistrarFallecimientoCommand>? cuerpo, CancellationToken ct) =>
        Desenvolver(cuerpo, out var comando) ?? await EnviarAsync(comando, "fallecimiento", ct);
}

/// <summary>CU-26. Autorizar, rechazar y capturar addenda.</summary>
[Route("api/addendum-solicitudes")]
public sealed class AddendumSolicitudesController(ISender mediator) : ApiControllerBase(mediator)
{
    [HttpGet]
    public Task<IActionResult> Listar([FromQuery] string? estado, CancellationToken ct) =>
        EnviarAsync(new ListarSolicitudesAddendumQuery(estado), "solicitudesAddendum", ct);

    [HttpPost("{solicitudId}/autorizar")]
    public Task<IActionResult> Autorizar(string solicitudId, CancellationToken ct) =>
        EnviarAsync(new ResolverAddendumCommand { SolicitudId = solicitudId, Autorizar = true }, "solicitudAddendum", ct);

    [HttpPost("{solicitudId}/rechazar")]
    public async Task<IActionResult> Rechazar(string solicitudId, [FromBody] Peticion<ResolverAddendumCommand>? cuerpo, CancellationToken ct) =>
        Desenvolver(cuerpo, out var comando)
        ?? await EnviarAsync(comando with { SolicitudId = solicitudId, Autorizar = false }, "solicitudAddendum", ct);

    [HttpPost("{solicitudId}/addendum")]
    public async Task<IActionResult> Capturar(string solicitudId, [FromBody] Peticion<CapturarAddendumCommand>? cuerpo, CancellationToken ct) =>
        Desenvolver(cuerpo, out var comando) ?? await EnviarAsync(comando with { SolicitudId = solicitudId }, "addendum", ct);
}
