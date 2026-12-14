using System.Text.Json.Serialization;
using FluentValidation;
using MediatR;
using TAIH_ExpedienteClinico.Application.Comun.Abstracciones;
using TAIH_ExpedienteClinico.Application.Comun.Resultados;
using TAIH_ExpedienteClinico.Application.Comun.Seguridad;
using TAIH_ExpedienteClinico.Application.Comun.Validacion;
using TAIH_ExpedienteClinico.Domain.Catalogos;
using TAIH_ExpedienteClinico.Domain.Entidades;
using TAIH_ExpedienteClinico.Domain.Reglas;

namespace TAIH_ExpedienteClinico.Application.Features.Pacientes;

/// <summary>
/// EXP-3 / CU-01 / CU-02. Abre un expediente.
/// Con token de servicio (CE, URG) se abre sin validar derechohabiencia y es idempotente por moduloOrigen + folioReferencia.
/// Con token de usuario (Registro) se consulta la derechohabiencia a Trabajo Social antes de abrir.
/// Con <c>identificado=false</c> (CLAUDE.md 15.5) se abre un expediente de identidad provisional: no se exigen nombre,
/// CURP ni fecha de nacimiento, y no se consulta derechohabiencia.
/// </summary>
public sealed record AbrirExpedienteCommand
    : IRequest<Result<ExpedienteAbiertoDto>>, IRequiereAutorizacion, IPeticionConModuloOrigen
{
    public string? ModuloOrigen { get; init; }
    public string? FolioReferencia { get; init; }

    /// <summary>False para un paciente que llega sin identificación (15.5). Si no viene, el paciente está identificado.</summary>
    public bool? Identificado { get; init; }

    public string? Nombre { get; init; }
    public string? ApellidoPaterno { get; init; }
    public string? ApellidoMaterno { get; init; }
    public string? Curp { get; init; }
    public string? FechaNacimiento { get; init; }
    public string? Sexo { get; init; }
    public string? GrupoSanguineo { get; init; }
    public string? Rh { get; init; }
    public string? Telefono { get; init; }

    /// <summary>Solo con <c>identificado=false</c>.</summary>
    public int? EdadAproximadaAnios { get; init; }

    /// <summary>Solo con <c>identificado=false</c>: descripción del paciente y de su llegada.</summary>
    public string? Descripcion { get; init; }

    // Campos extra de la interfaz de Registro (no forman parte de EXP-3 para otros módulos).
    public string? NumeroAfiliacion { get; init; }
    public string? Correo { get; init; }
    public Domicilio? Domicilio { get; init; }
    public PersonaResponsable? PersonaResponsable { get; init; }

    /// <summary>CU-01 flujo 2b: si Trabajo Social no responde, abrir pendiente de validar.</summary>
    public bool ContinuarSinValidar { get; init; }

    [JsonIgnore] public bool EsNoIdentificado => Identificado == false;

    [JsonIgnore] public IReadOnlyCollection<string> PermisosUsuario => [Permisos.PacienteCrear];
    [JsonIgnore] public IReadOnlyCollection<string> ModulosServicio => Modulos.QueAbrenExpediente;
}

public sealed class AbrirExpedienteValidator : AbstractValidator<AbrirExpedienteCommand>
{
    public const int LongitudMaximaNombre = 100;
    public const int LongitudMaximaDescripcion = 1000;
    public const int EdadMaxima = 130;

    public AbrirExpedienteValidator(IUsuarioActual usuario, IReloj reloj)
    {
        When(_ => usuario.EsServicio(), () =>
        {
            RuleFor(c => c.ModuloOrigen).NotEmpty();
            RuleFor(c => c.FolioReferencia).EsFolioReferenciaDe(c => c.ModuloOrigen);
        });

        When(c => !c.EsNoIdentificado, () =>
        {
            RuleFor(c => c.Nombre).NotEmpty().MaximumLength(LongitudMaximaNombre);
            RuleFor(c => c.ApellidoPaterno).NotEmpty().MaximumLength(LongitudMaximaNombre);
            RuleFor(c => c.ApellidoMaterno).MaximumLength(LongitudMaximaNombre);
            RuleFor(c => c.Curp).EsCurpValida();
            RuleFor(c => c.FechaNacimiento).Must(f => ReglasPaciente.FechaNacimientoValida(f, reloj.HoyLocal))
                .WithMessage("Debe tener formato yyyy-MM-dd, no ser futura ni anterior a 1900.")
                .WithErrorCode("FECHA_INVALIDA");
            RuleFor(c => c.Sexo).EnCatalogo(Sexos.Todos);
        });

        When(c => c.EsNoIdentificado, () =>
        {
            RuleFor(c => c.Sexo).EnCatalogo(Sexos.Todos).When(c => c.Sexo is not null);
            RuleFor(c => c.EdadAproximadaAnios).InclusiveBetween(0, EdadMaxima);
            RuleFor(c => c.Descripcion).MaximumLength(LongitudMaximaDescripcion);
        });

        RuleFor(c => c.GrupoSanguineo).EnCatalogo(GruposSanguineos.Todos).When(c => c.GrupoSanguineo is not null);
        RuleFor(c => c.Rh).EnCatalogo(FactoresRh.Todos).When(c => c.Rh is not null);
        RuleFor(c => c.Telefono).EsTelefonoValido();
        RuleFor(c => c.PersonaResponsable!.Telefono).EsTelefonoValido().When(c => c.PersonaResponsable is not null);
        RuleFor(c => c.Correo).EmailAddress().When(c => !string.IsNullOrEmpty(c.Correo));
    }
}

/// <summary>Reglas de datos de identificación compartidas por alta y edición.</summary>
public static class ReglasPaciente
{
    public static readonly DateOnly FechaMinima = new(1900, 1, 1);

    public static bool FechaNacimientoValida(string? fecha, DateOnly hoy) =>
        Formatos.EsFecha(fecha) && Formatos.AFecha(fecha!) is var f && f >= FechaMinima && f <= hoy;
}

public sealed class AbrirExpedienteHandler(
    IPacientesRepositorio pacientes,
    IDerechohabienciaClient derechohabiencia,
    IGeneradorFolios folios,
    IUsuarioActual usuario,
    IReloj reloj)
    : IRequestHandler<AbrirExpedienteCommand, Result<ExpedienteAbiertoDto>>
{
    public async Task<Result<ExpedienteAbiertoDto>> Handle(AbrirExpedienteCommand request, CancellationToken cancellationToken)
    {
        var esServicio = usuario.EsServicio();

        if (esServicio)
        {
            var previo = await pacientes.ObtenerPorOrigenAsync(request.ModuloOrigen!, request.FolioReferencia!, cancellationToken);
            if (previo is not null)
            {
                return Result<ExpedienteAbiertoDto>.Exito(MapeoPaciente.AAbierto(previo));
            }
        }

        DerechohabienciaConsultada? copiaDerechohabiencia = null;
        if (!request.EsNoIdentificado)
        {
            if (await pacientes.ObtenerPorCurpAsync(request.Curp!, cancellationToken) is not null)
            {
                return Errores.ExpedienteDuplicado(request.Curp!);
            }

            if (!esServicio)
            {
                var consulta = await derechohabiencia.ConsultarAsync(request.Curp, request.NumeroAfiliacion, cancellationToken);
                var rechazo = EvaluarDerechohabiencia(consulta, request.ContinuarSinValidar);
                if (rechazo is not null)
                {
                    return rechazo;
                }

                copiaDerechohabiencia = consulta.Datos is { } d
                    ? new DerechohabienciaConsultada
                    {
                        NumeroAfiliacion = d.NumeroAfiliacion,
                        Tipo = d.Tipo,
                        Vigente = d.Vigente,
                        VigenteHasta = d.VigenteHasta,
                        ClinicaAdscripcion = d.ClinicaAdscripcion,
                        ConsultadoEn = reloj.AhoraUtc
                    }
                    : null;
            }
        }

        var paciente = await CrearPacienteAsync(request, esServicio, copiaDerechohabiencia, cancellationToken);

        try
        {
            await pacientes.InsertarAsync(paciente, cancellationToken);
        }
        catch (RegistroDuplicadoException)
        {
            // Carrera: otra petición igual se guardó entre la verificación y el insert.
            var existente = await pacientes.ObtenerPorOrigenAsync(paciente.Origen.ModuloOrigen, paciente.Origen.FolioReferencia, cancellationToken);
            return existente is not null
                ? Result<ExpedienteAbiertoDto>.Exito(MapeoPaciente.AAbierto(existente))
                : Errores.ExpedienteDuplicado(paciente.Curp ?? string.Empty);
        }

        return Result<ExpedienteAbiertoDto>.Creado(MapeoPaciente.AAbierto(paciente));
    }

    private static Error? EvaluarDerechohabiencia(ConsultaDerechohabiencia consulta, bool continuarSinValidar) => consulta.Estado switch
    {
        EstadoDerechohabiencia.Vigente => null,
        EstadoDerechohabiencia.Vencida => Errores.DerechohabienciaNoVigente("La derechohabiencia está vencida; no se abre el expediente."),
        EstadoDerechohabiencia.Inexistente => Errores.DerechohabienciaNoVigente("La persona no es derechohabiente; no se abre el expediente."),
        _ => continuarSinValidar ? null : Errores.DerechohabienciaNoDisponible()
    };

    private async Task<Paciente> CrearPacienteAsync(
        AbrirExpedienteCommand request, bool esServicio, DerechohabienciaConsultada? copia, CancellationToken ct)
    {
        var ahora = reloj.AhoraUtc;
        var moduloOrigen = esServicio ? request.ModuloOrigen! : Modulos.Registro;
        var folioReferencia = esServicio ? request.FolioReferencia! : FoliosInterfaz.Nuevo();
        var provisional = request.EsNoIdentificado;

        var paciente = new Paciente
        {
            PacienteUuid = Guid.NewGuid().ToString("D"),
            NumeroExpediente = await folios.SiguienteAsync(Folios.SerieExpediente, ct),
            // 15.5: nombre "NO IDENTIFICADO" y el folio de referencia como apellido, para encontrarlo por EXP-1.
            Nombre = provisional ? Paciente.NombreNoIdentificado : request.Nombre!.Trim(),
            ApellidoPaterno = provisional ? folioReferencia : request.ApellidoPaterno!.Trim(),
            ApellidoMaterno = provisional || string.IsNullOrWhiteSpace(request.ApellidoMaterno) ? null : request.ApellidoMaterno.Trim(),
            Curp = provisional ? null : request.Curp!,
            FechaNacimiento = provisional ? null : request.FechaNacimiento!,
            Sexo = request.Sexo,
            IdentidadProvisional = provisional,
            EdadAproximadaAnios = provisional ? request.EdadAproximadaAnios : null,
            Descripcion = provisional && !string.IsNullOrWhiteSpace(request.Descripcion) ? request.Descripcion.Trim() : null,
            GrupoSanguineo = request.GrupoSanguineo,
            Rh = request.Rh,
            Domicilio = esServicio ? null : request.Domicilio,
            Contacto = request.Telefono is null && request.Correo is null
                ? null
                : new Contacto { Telefono = request.Telefono, Correo = esServicio ? null : request.Correo },
            PersonaResponsable = esServicio ? null : request.PersonaResponsable,
            EstadoExpediente = EstadosExpediente.Activo,
            DerechohabienciaValidada = copia?.Vigente == true,
            Derechohabiencia = copia,
            Origen = new OrigenRegistro { ModuloOrigen = moduloOrigen, FolioReferencia = folioReferencia },
            UltimaActividad = ahora,
            CreadoEn = ahora,
            CreadoPorPersonalUuid = usuario.PersonalUuid ?? $"{Roles.Servicio}-{moduloOrigen}",
            ActualizadoEn = ahora
        };
        paciente.ActualizarNombreBusqueda();
        return paciente;
    }
}

/// <summary>Folios de referencia para lo capturado desde la interfaz de Expediente: <c>EXP-UI-&lt;12 hex&gt;</c>.</summary>
public static class FoliosInterfaz
{
    public static string Nuevo() => $"EXP-UI-{Guid.NewGuid():N}"[..19];
}
