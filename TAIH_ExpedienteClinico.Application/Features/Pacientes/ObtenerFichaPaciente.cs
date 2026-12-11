using System.Text.Json.Serialization;
using FluentValidation;
using MediatR;
using TAIH_ExpedienteClinico.Application.Comun.Abstracciones;
using TAIH_ExpedienteClinico.Application.Comun.Resultados;
using TAIH_ExpedienteClinico.Application.Comun.Seguridad;
using TAIH_ExpedienteClinico.Application.Comun.Validacion;
using TAIH_ExpedienteClinico.Domain.Catalogos;

namespace TAIH_ExpedienteClinico.Application.Features.Pacientes;

/// <summary>EXP-2 / CU-06. Ficha del paciente según quién pregunta (Anexo C y tabla 6.3).</summary>
public sealed record ObtenerFichaPacienteQuery(string PacienteUuid)
    : IRequest<Result<FichaPacienteDto>>, IRequiereAutorizacion, IPeticionDePaciente
{
    [JsonIgnore] public IReadOnlyCollection<string> PermisosUsuario => [Permisos.FichaLeer];
    [JsonIgnore] public IReadOnlyCollection<string> ModulosServicio => Modulos.QueConsultanPacientes;
}

public sealed class ObtenerFichaPacienteValidator : AbstractValidator<ObtenerFichaPacienteQuery>
{
    public ObtenerFichaPacienteValidator() => RuleFor(q => q.PacienteUuid).EsUuidValido();
}

public sealed class ObtenerFichaPacienteHandler(
    IPacientesLectura pacientes,
    IUsuarioActual usuario,
    IMapaPermisos mapaPermisos,
    IReloj reloj)
    : IRequestHandler<ObtenerFichaPacienteQuery, Result<FichaPacienteDto>>
{
    public async Task<Result<FichaPacienteDto>> Handle(ObtenerFichaPacienteQuery request, CancellationToken cancellationToken)
    {
        var paciente = await pacientes.ObtenerPorUuidAsync(request.PacienteUuid, cancellationToken);
        if (paciente is null)
        {
            return Errores.PacienteNoEncontrado(request.PacienteUuid);
        }

        if (usuario.EsServicio())
        {
            var esTrabajoSocial = usuario.ModuloServicio() == Modulos.TrabajoSocial;
            return Result<FichaPacienteDto>.Exito(MapeoPaciente.AFichaServicio(paciente, esTrabajoSocial));
        }

        var puedeEditar = mapaPermisos.PermisosDe(usuario.Roles).Contains(Permisos.PacienteEditar);
        return Result<FichaPacienteDto>.Exito(MapeoPaciente.AFichaUsuario(paciente, puedeEditar, reloj));
    }
}
