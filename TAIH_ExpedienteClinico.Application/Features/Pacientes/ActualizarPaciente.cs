using System.Text.Json;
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
/// CU-04. Edita identificación y contacto. No cambia CURP, UUID ni número de expediente.
/// Reemplaza los campos editables (un campo nulo se borra) y registra cada cambio en historialCambios.
/// </summary>
public sealed record ActualizarPacienteCommand
    : IRequest<Result<FichaPacienteDto>>, IRequiereAutorizacion, IPeticionDePaciente
{
    [JsonIgnore] public string PacienteUuid { get; init; } = string.Empty;

    public string? Nombre { get; init; }
    public string? ApellidoPaterno { get; init; }
    public string? ApellidoMaterno { get; init; }
    public string? FechaNacimiento { get; init; }
    public string? Sexo { get; init; }
    public string? GrupoSanguineo { get; init; }
    public string? Rh { get; init; }
    public Domicilio? Domicilio { get; init; }
    public Contacto? Contacto { get; init; }
    public PersonaResponsable? PersonaResponsable { get; init; }

    [JsonIgnore] public IReadOnlyCollection<string> PermisosUsuario => [Permisos.PacienteEditar];
    [JsonIgnore] public IReadOnlyCollection<string> ModulosServicio => [];
}

public sealed class ActualizarPacienteValidator : AbstractValidator<ActualizarPacienteCommand>
{
    public ActualizarPacienteValidator(IReloj reloj)
    {
        RuleFor(c => c.PacienteUuid).EsUuidValido();
        RuleFor(c => c.Nombre).NotEmpty().MaximumLength(AbrirExpedienteValidator.LongitudMaximaNombre);
        RuleFor(c => c.ApellidoPaterno).NotEmpty().MaximumLength(AbrirExpedienteValidator.LongitudMaximaNombre);
        RuleFor(c => c.ApellidoMaterno).MaximumLength(AbrirExpedienteValidator.LongitudMaximaNombre);
        RuleFor(c => c.FechaNacimiento).Must(f => ReglasPaciente.FechaNacimientoValida(f, reloj.HoyLocal))
            .WithMessage("Debe tener formato yyyy-MM-dd, no ser futura ni anterior a 1900.")
            .WithErrorCode("FECHA_INVALIDA");
        RuleFor(c => c.Sexo).EnCatalogo(Sexos.Todos);
        RuleFor(c => c.GrupoSanguineo).EnCatalogo(GruposSanguineos.Todos).When(c => c.GrupoSanguineo is not null);
        RuleFor(c => c.Rh).EnCatalogo(FactoresRh.Todos).When(c => c.Rh is not null);
        RuleFor(c => c.Contacto!.Telefono).EsTelefonoValido().When(c => c.Contacto is not null);
        RuleFor(c => c.Contacto!.Correo).EmailAddress().When(c => !string.IsNullOrEmpty(c.Contacto?.Correo));
        RuleFor(c => c.PersonaResponsable!.Telefono).EsTelefonoValido().When(c => c.PersonaResponsable is not null);
    }
}

public sealed class ActualizarPacienteHandler(
    IPacientesRepositorio pacientes,
    IUsuarioActual usuario,
    IReloj reloj)
    : IRequestHandler<ActualizarPacienteCommand, Result<FichaPacienteDto>>
{
    private static readonly JsonSerializerOptions OpcionesJson = new(JsonSerializerDefaults.Web);

    public async Task<Result<FichaPacienteDto>> Handle(ActualizarPacienteCommand request, CancellationToken cancellationToken)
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

        // 15.5: un expediente provisional se identifica con PUT .../identidad (valida CURP y quita la marca provisional).
        if (paciente.IdentidadProvisional)
        {
            return Errores.EstadoInvalido("El expediente tiene identidad provisional; complétela con PUT /api/pacientes/{pacienteUuid}/identidad.");
        }

        var ahora = reloj.AhoraUtc;
        var cambios = new List<CambioPaciente>();

        void Registrar(string campo, object? anterior, object? nuevo)
        {
            var textoAnterior = ATexto(anterior);
            var textoNuevo = ATexto(nuevo);
            if (textoAnterior != textoNuevo)
            {
                cambios.Add(new CambioPaciente
                {
                    Fecha = ahora,
                    PersonalUuid = usuario.PersonalUuid ?? string.Empty,
                    Campo = campo,
                    ValorAnterior = textoAnterior,
                    ValorNuevo = textoNuevo
                });
            }
        }

        var apellidoMaterno = string.IsNullOrWhiteSpace(request.ApellidoMaterno) ? null : request.ApellidoMaterno.Trim();
        Registrar("nombre", paciente.Nombre, request.Nombre!.Trim());
        Registrar("apellidoPaterno", paciente.ApellidoPaterno, request.ApellidoPaterno!.Trim());
        Registrar("apellidoMaterno", paciente.ApellidoMaterno, apellidoMaterno);
        Registrar("fechaNacimiento", paciente.FechaNacimiento, request.FechaNacimiento);
        Registrar("sexo", paciente.Sexo, request.Sexo);
        Registrar("grupoSanguineo", paciente.GrupoSanguineo, request.GrupoSanguineo);
        Registrar("rh", paciente.Rh, request.Rh);
        Registrar("domicilio", paciente.Domicilio, request.Domicilio);
        Registrar("contacto", paciente.Contacto, request.Contacto);
        Registrar("personaResponsable", paciente.PersonaResponsable, request.PersonaResponsable);

        if (cambios.Count > 0)
        {
            paciente.Nombre = request.Nombre.Trim();
            paciente.ApellidoPaterno = request.ApellidoPaterno.Trim();
            paciente.ApellidoMaterno = apellidoMaterno;
            paciente.FechaNacimiento = request.FechaNacimiento!;
            paciente.Sexo = request.Sexo!;
            paciente.GrupoSanguineo = request.GrupoSanguineo;
            paciente.Rh = request.Rh;
            paciente.Domicilio = request.Domicilio;
            paciente.Contacto = request.Contacto;
            paciente.PersonaResponsable = request.PersonaResponsable;
            paciente.ActualizarNombreBusqueda();
            paciente.HistorialCambios.AddRange(cambios);
            paciente.ActualizadoEn = ahora;
            await pacientes.ReemplazarAsync(paciente, cancellationToken);
        }

        return Result<FichaPacienteDto>.Exito(MapeoPaciente.AFichaUsuario(paciente, incluirDatosAdministrativos: true, reloj));
    }

    private static string? ATexto(object? valor) => valor switch
    {
        null => null,
        string texto => texto,
        _ => JsonSerializer.Serialize(valor, valor.GetType(), OpcionesJson)
    };
}
