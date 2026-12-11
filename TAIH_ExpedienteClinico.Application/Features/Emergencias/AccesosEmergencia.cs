using System.Text.Json.Serialization;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using TAIH_ExpedienteClinico.Application.Comun;
using TAIH_ExpedienteClinico.Application.Comun.Abstracciones;
using TAIH_ExpedienteClinico.Application.Comun.Resultados;
using TAIH_ExpedienteClinico.Application.Comun.Seguridad;
using TAIH_ExpedienteClinico.Application.Comun.Validacion;
using TAIH_ExpedienteClinico.Domain.Catalogos;
using TAIH_ExpedienteClinico.Domain.Entidades;

namespace TAIH_ExpedienteClinico.Application.Features.Emergencias;

// CU-18: un médico sin permiso habitual pide acceso con motivo obligatorio; se concede temporal y excepcional,
// queda pendiente de revisión del Responsable y vence solo (expiraEn). Lo aplica AutorizacionBehavior.

public sealed record AccesoEmergenciaDto(
    string Id,
    string PacienteUuid,
    string PersonalUuid,
    string Rol,
    string Motivo,
    string Inicio,
    string ExpiraEn,
    bool Vigente,
    bool Excepcional,
    string EstadoRevision,
    string? RevisadoPorPersonalUuid,
    string? RevisadoEn,
    string? ComentarioRevision);

public static class MapeoAccesoEmergencia
{
    public static AccesoEmergenciaDto ADto(AccesoEmergencia a, IReloj reloj) => new(
        a.Id.ToString(), a.PacienteUuid, a.SolicitanteIdentidad.PersonalUuid, a.SolicitanteIdentidad.Rol, a.Motivo,
        reloj.ALocal(a.Inicio), reloj.ALocal(a.ExpiraEn), a.EstaVigente(reloj.AhoraUtc), a.Excepcional, a.EstadoRevision,
        a.RevisadoPorPersonalUuid, a.RevisadoEn is { } r ? reloj.ALocal(r) : null, a.ComentarioRevision);
}

public sealed record SolicitarAccesoEmergenciaCommand
    : IRequest<Result<AccesoEmergenciaDto>>, IRequiereAutorizacion
{
    public string? PacienteUuid { get; init; }
    public string? Motivo { get; init; }

    [JsonIgnore] public IReadOnlyCollection<string> PermisosUsuario => [Permisos.EmergenciaSolicitar];
    [JsonIgnore] public IReadOnlyCollection<string> ModulosServicio => [];
}

public sealed class SolicitarAccesoEmergenciaValidator : AbstractValidator<SolicitarAccesoEmergenciaCommand>
{
    public const int LongitudMaximaMotivo = 1000;

    public SolicitarAccesoEmergenciaValidator()
    {
        RuleFor(c => c.PacienteUuid).EsUuidValido();
        RuleFor(c => c.Motivo).NotEmpty().MaximumLength(LongitudMaximaMotivo);
    }
}

public sealed class SolicitarAccesoEmergenciaHandler(
    IPacientesRepositorio pacientes,
    IAccesosEmergenciaRepositorio accesos,
    IUsuarioActual usuario,
    IReloj reloj,
    IOptions<EmergenciaOpciones> opciones)
    : IRequestHandler<SolicitarAccesoEmergenciaCommand, Result<AccesoEmergenciaDto>>
{
    public async Task<Result<AccesoEmergenciaDto>> Handle(SolicitarAccesoEmergenciaCommand request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(usuario.PersonalUuid))
        {
            return Errores.SinPermiso("El token de usuario no trae personalUuid.");
        }

        if (await pacientes.ObtenerPorUuidAsync(request.PacienteUuid!, cancellationToken) is null)
        {
            return Errores.PacienteNoEncontrado(request.PacienteUuid!);
        }

        var inicio = reloj.AhoraUtc;
        var acceso = new AccesoEmergencia
        {
            PacienteUuid = request.PacienteUuid!,
            SolicitanteIdentidad = new IdentidadSolicitante { PersonalUuid = usuario.PersonalUuid, Rol = string.Join(",", usuario.RolesExpediente()) },
            Motivo = request.Motivo!.Trim(),
            Inicio = inicio,
            ExpiraEn = inicio.AddHours(opciones.Value.DuracionHoras),
            Excepcional = true,
            EstadoRevision = EstadosRevisionEmergencia.Pendiente
        };
        await accesos.InsertarAsync(acceso, cancellationToken);

        return Result<AccesoEmergenciaDto>.Creado(MapeoAccesoEmergencia.ADto(acceso, reloj));
    }
}

public sealed record ListarAccesosEmergenciaQuery(string? Estado)
    : IRequest<Result<IReadOnlyList<AccesoEmergenciaDto>>>, IRequiereAutorizacion
{
    [JsonIgnore] public IReadOnlyCollection<string> PermisosUsuario => [Permisos.EmergenciaRevisar];
    [JsonIgnore] public IReadOnlyCollection<string> ModulosServicio => [];
}

public sealed class ListarAccesosEmergenciaValidator : AbstractValidator<ListarAccesosEmergenciaQuery>
{
    public ListarAccesosEmergenciaValidator() =>
        RuleFor(q => q.Estado).EnCatalogo(EstadosRevisionEmergencia.Todos).When(q => !string.IsNullOrEmpty(q.Estado));
}

public sealed class ListarAccesosEmergenciaHandler(IAccesosEmergenciaLectura accesos, IReloj reloj)
    : IRequestHandler<ListarAccesosEmergenciaQuery, Result<IReadOnlyList<AccesoEmergenciaDto>>>
{
    public async Task<Result<IReadOnlyList<AccesoEmergenciaDto>>> Handle(ListarAccesosEmergenciaQuery request, CancellationToken cancellationToken)
    {
        var lista = await accesos.ListarAsync(string.IsNullOrEmpty(request.Estado) ? null : request.Estado, cancellationToken);
        return Result<IReadOnlyList<AccesoEmergenciaDto>>.Exito(lista.Select(a => MapeoAccesoEmergencia.ADto(a, reloj)).ToList());
    }
}

public sealed record RevisarAccesoEmergenciaCommand
    : IRequest<Result<AccesoEmergenciaDto>>, IRequiereAutorizacion
{
    [JsonIgnore] public string AccesoId { get; init; } = string.Empty;

    public string? Comentario { get; init; }

    [JsonIgnore] public IReadOnlyCollection<string> PermisosUsuario => [Permisos.EmergenciaRevisar];
    [JsonIgnore] public IReadOnlyCollection<string> ModulosServicio => [];
}

public sealed class RevisarAccesoEmergenciaValidator : AbstractValidator<RevisarAccesoEmergenciaCommand>
{
    public RevisarAccesoEmergenciaValidator()
    {
        RuleFor(c => c.AccesoId).Must(id => ObjectId.TryParse(id, out _)).WithMessage("Id de acceso inválido.");
        RuleFor(c => c.Comentario).MaximumLength(SolicitarAccesoEmergenciaValidator.LongitudMaximaMotivo);
    }
}

public sealed class RevisarAccesoEmergenciaHandler(
    IAccesosEmergenciaRepositorio accesos,
    IUsuarioActual usuario,
    IReloj reloj)
    : IRequestHandler<RevisarAccesoEmergenciaCommand, Result<AccesoEmergenciaDto>>
{
    public async Task<Result<AccesoEmergenciaDto>> Handle(RevisarAccesoEmergenciaCommand request, CancellationToken cancellationToken)
    {
        var acceso = await accesos.ObtenerAsync(ObjectId.Parse(request.AccesoId), cancellationToken);
        if (acceso is null)
        {
            return Errores.RecursoNoEncontrado("Acceso de emergencia", request.AccesoId);
        }

        if (acceso.EstadoRevision != EstadosRevisionEmergencia.Pendiente)
        {
            return Errores.EstadoInvalido("El acceso ya fue revisado.");
        }

        acceso.EstadoRevision = EstadosRevisionEmergencia.Revisado;
        acceso.RevisadoPorPersonalUuid = usuario.PersonalUuid;
        acceso.RevisadoEn = reloj.AhoraUtc;
        acceso.ComentarioRevision = request.Comentario;
        await accesos.ReemplazarAsync(acceso, cancellationToken);

        return Result<AccesoEmergenciaDto>.Exito(MapeoAccesoEmergencia.ADto(acceso, reloj));
    }
}
