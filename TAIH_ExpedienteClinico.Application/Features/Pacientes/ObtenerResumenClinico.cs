using System.Text.Json.Serialization;
using FluentValidation;
using MediatR;
using TAIH_ExpedienteClinico.Application.Comun.Abstracciones;
using TAIH_ExpedienteClinico.Application.Comun.Resultados;
using TAIH_ExpedienteClinico.Application.Comun.Seguridad;
using TAIH_ExpedienteClinico.Application.Comun.Validacion;
using TAIH_ExpedienteClinico.Domain.Catalogos;

namespace TAIH_ExpedienteClinico.Application.Features.Pacientes;

/// <summary>
/// EXP-4 / CU-20. Resumen clínico y alertas con datos propios del expediente (CLAUDE.md 5.4).
/// No incluye medicamentos (Farmacia) ni estudios (se leen completos con EXP-9). No disponible para Trabajo Social.
/// </summary>
public sealed record ObtenerResumenClinicoQuery(string PacienteUuid)
    : IRequest<Result<ResumenClinicoDto>>, IRequiereAutorizacion, IPeticionDePaciente
{
    [JsonIgnore] public IReadOnlyCollection<string> PermisosUsuario => [Permisos.ResumenLeer];
    [JsonIgnore] public IReadOnlyCollection<string> ModulosServicio => Modulos.QueLeenResumen;
}

public sealed record ResumenClinicoDto(
    string PacienteUuid,
    string? FechaNacimiento,
    int? EdadAnios,
    bool EdadAproximada,
    string? Sexo,
    bool Fallecido,
    string? GrupoSanguineo,
    string? Rh,
    double? PesoKg,
    double? TallaCm,
    string? FechaMedicionPeso,
    IReadOnlyList<AlergiaResumenDto> Alergias,
    IReadOnlyList<PadecimientoCronicoDto> PadecimientosCronicos,
    IReadOnlyList<DiagnosticoVigenteDto> DiagnosticosVigentes,
    UltimaAtencionDto? UltimaAtencion);

public sealed record AlergiaResumenDto(string Sustancia, string? Reaccion, string Gravedad);

public sealed record PadecimientoCronicoDto(string? CodigoCie10, string Descripcion);

public sealed record DiagnosticoVigenteDto(string? CodigoCie10, string Descripcion, string Fecha);

public sealed record UltimaAtencionDto(string Fecha, string ModuloOrigen);

public sealed class ObtenerResumenClinicoValidator : AbstractValidator<ObtenerResumenClinicoQuery>
{
    public ObtenerResumenClinicoValidator() => RuleFor(q => q.PacienteUuid).EsUuidValido();
}

public sealed class ObtenerResumenClinicoHandler(
    IPacientesLectura pacientes,
    IMedicionesLectura mediciones,
    IAlergiasLectura alergias,
    IDiagnosticosLectura diagnosticos,
    IDocumentosLectura documentos,
    IReloj reloj)
    : IRequestHandler<ObtenerResumenClinicoQuery, Result<ResumenClinicoDto>>
{
    public async Task<Result<ResumenClinicoDto>> Handle(ObtenerResumenClinicoQuery request, CancellationToken cancellationToken)
    {
        var uuid = request.PacienteUuid;
        var paciente = await pacientes.ObtenerPorUuidAsync(uuid, cancellationToken);
        if (paciente is null)
        {
            return Errores.PacienteNoEncontrado(uuid);
        }

        var peso = await mediciones.UltimaConPesoAsync(uuid, cancellationToken);
        var talla = await mediciones.UltimaConTallaAsync(uuid, cancellationToken);
        var activas = await alergias.ListarAsync(uuid, soloActivas: true, cancellationToken);
        var cronicos = await diagnosticos.ListarCronicosAsync(uuid, cancellationToken);
        var vigentes = await diagnosticos.ListarVigentesAsync(uuid, cancellationToken);
        var ultimo = await documentos.UltimoClinicoAsync(uuid, cancellationToken);

        // 15.5: sin fecha de nacimiento (paciente no identificado) se entrega la edad aproximada con edadAproximada=true.
        var edad = paciente.EdadEn(reloj.HoyLocal);
        var resumen = new ResumenClinicoDto(
            paciente.PacienteUuid,
            paciente.FechaNacimiento,
            edad ?? paciente.EdadAproximadaAnios,
            edad is null && paciente.EdadAproximadaAnios is not null,
            paciente.Sexo,
            paciente.Fallecido,
            paciente.GrupoSanguineo,
            paciente.Rh,
            peso?.PesoKg,
            talla?.TallaCm,
            peso?.FechaHora,
            activas.Select(a => new AlergiaResumenDto(a.Sustancia, a.Reaccion, a.Gravedad)).ToList(),
            cronicos.Select(d => new PadecimientoCronicoDto(d.CodigoCie10, d.Descripcion)).ToList(),
            vigentes.Select(d => new DiagnosticoVigenteDto(d.CodigoCie10, d.Descripcion, d.Fecha)).ToList(),
            ultimo is null ? null : new UltimaAtencionDto(ultimo.FechaOrden[..10], ultimo.ModuloOrigen));

        return Result<ResumenClinicoDto>.Exito(resumen);
    }
}
