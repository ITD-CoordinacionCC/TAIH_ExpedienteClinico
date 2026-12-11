using System.Text.Json.Serialization;
using FluentValidation;
using MediatR;
using TAIH_ExpedienteClinico.Application.Comun.Abstracciones;
using TAIH_ExpedienteClinico.Application.Comun.Resultados;
using TAIH_ExpedienteClinico.Application.Comun.Seguridad;
using TAIH_ExpedienteClinico.Application.Comun.Validacion;
using TAIH_ExpedienteClinico.Domain.Catalogos;
using TAIH_ExpedienteClinico.Domain.Entidades;

namespace TAIH_ExpedienteClinico.Application.Features.Pacientes;

/// <summary>
/// CLAUDE.md 15.5. Completa la identidad de un expediente abierto sin identificar al paciente
/// (<c>PUT /api/pacientes/{pacienteUuid}/identidad</c>, usuario de Registro con <c>EXP_PACIENTE_EDITAR</c>).
/// Valida la CURP, pone <c>identidadProvisional=false</c> y deja cada cambio en <c>historialCambios</c>.
/// Si la CURP ya pertenece a otro expediente → 409 <c>EXPEDIENTE_DUPLICADO</c> con el pacienteUuid existente:
/// la fusión de expedientes no está diseñada y se resuelve a mano.
/// </summary>
public sealed record CompletarIdentidadCommand
    : IRequest<Result<FichaPacienteDto>>, IRequiereAutorizacion, IPeticionDePaciente
{
    [JsonIgnore] public string PacienteUuid { get; init; } = string.Empty;

    public string? Nombre { get; init; }
    public string? ApellidoPaterno { get; init; }
    public string? ApellidoMaterno { get; init; }
    public string? Curp { get; init; }
    public string? FechaNacimiento { get; init; }
    public string? Sexo { get; init; }

    [JsonIgnore] public IReadOnlyCollection<string> PermisosUsuario => [Permisos.PacienteEditar];
    [JsonIgnore] public IReadOnlyCollection<string> ModulosServicio => [];
}

public sealed class CompletarIdentidadValidator : AbstractValidator<CompletarIdentidadCommand>
{
    public CompletarIdentidadValidator(IReloj reloj)
    {
        RuleFor(c => c.PacienteUuid).EsUuidValido();
        RuleFor(c => c.Nombre).NotEmpty().MaximumLength(AbrirExpedienteValidator.LongitudMaximaNombre);
        RuleFor(c => c.ApellidoPaterno).NotEmpty().MaximumLength(AbrirExpedienteValidator.LongitudMaximaNombre);
        RuleFor(c => c.ApellidoMaterno).MaximumLength(AbrirExpedienteValidator.LongitudMaximaNombre);
        RuleFor(c => c.Curp).EsCurpValida();
        RuleFor(c => c.FechaNacimiento).Must(f => ReglasPaciente.FechaNacimientoValida(f, reloj.HoyLocal))
            .WithMessage("Debe tener formato yyyy-MM-dd, no ser futura ni anterior a 1900.")
            .WithErrorCode("FECHA_INVALIDA");
        RuleFor(c => c.Sexo).EnCatalogo(Sexos.Todos);
    }
}

public sealed class CompletarIdentidadHandler(
    IPacientesRepositorio pacientes,
    IUsuarioActual usuario,
    IReloj reloj)
    : IRequestHandler<CompletarIdentidadCommand, Result<FichaPacienteDto>>
{
    public async Task<Result<FichaPacienteDto>> Handle(CompletarIdentidadCommand request, CancellationToken cancellationToken)
    {
        var paciente = await pacientes.ObtenerPorUuidAsync(request.PacienteUuid, cancellationToken);
        if (paciente is null)
        {
            return Errores.PacienteNoEncontrado(request.PacienteUuid);
        }

        if (!paciente.EsEditable)
        {
            return Errores.ExpedienteNoEditable(paciente.EstadoExpediente);
        }

        if (!paciente.IdentidadProvisional)
        {
            return Errores.EstadoInvalido("La identidad de este expediente ya está completa; para corregirla use PUT /api/pacientes/{pacienteUuid}.");
        }

        var curp = request.Curp!;
        if (await pacientes.ObtenerPorCurpAsync(curp, cancellationToken) is { } otro)
        {
            return Errores.ExpedienteDuplicado(curp, otro.PacienteUuid);
        }

        var ahora = reloj.AhoraUtc;
        var apellidoMaterno = string.IsNullOrWhiteSpace(request.ApellidoMaterno) ? null : request.ApellidoMaterno.Trim();
        var cambios = new (string Campo, string? Anterior, string? Nuevo)[]
        {
            ("nombre", paciente.Nombre, request.Nombre!.Trim()),
            ("apellidoPaterno", paciente.ApellidoPaterno, request.ApellidoPaterno!.Trim()),
            ("apellidoMaterno", paciente.ApellidoMaterno, apellidoMaterno),
            ("curp", paciente.Curp, curp),
            ("fechaNacimiento", paciente.FechaNacimiento, request.FechaNacimiento),
            ("sexo", paciente.Sexo, request.Sexo),
            ("identidadProvisional", "true", "false")
        };

        paciente.HistorialCambios.AddRange(cambios
            .Where(c => c.Anterior != c.Nuevo)
            .Select(c => new CambioPaciente
            {
                Fecha = ahora,
                PersonalUuid = usuario.PersonalUuid ?? string.Empty,
                Campo = c.Campo,
                ValorAnterior = c.Anterior,
                ValorNuevo = c.Nuevo
            }));

        paciente.Nombre = request.Nombre.Trim();
        paciente.ApellidoPaterno = request.ApellidoPaterno.Trim();
        paciente.ApellidoMaterno = apellidoMaterno;
        paciente.Curp = curp;
        paciente.FechaNacimiento = request.FechaNacimiento;
        paciente.Sexo = request.Sexo;
        paciente.IdentidadProvisional = false;
        paciente.ActualizarNombreBusqueda();
        paciente.ActualizadoEn = ahora;

        // El índice único parcial de curp impide que dos expedientes terminen con la misma CURP aunque haya carrera.
        await pacientes.ReemplazarAsync(paciente, cancellationToken);
        return Result<FichaPacienteDto>.Exito(MapeoPaciente.AFichaUsuario(paciente, incluirDatosAdministrativos: true, reloj));
    }
}
