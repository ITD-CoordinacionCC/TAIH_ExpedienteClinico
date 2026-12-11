using FluentValidation;
using MediatR;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TAIH_ExpedienteClinico.Application.Comun.Abstracciones;
using TAIH_ExpedienteClinico.Application.Comun.Comportamientos;
using TAIH_ExpedienteClinico.Application.Comun.Resultados;
using TAIH_ExpedienteClinico.Application.Comun.Seguridad;

namespace TAIH_ExpedienteClinico.UnitTests.Aplicacion;

public sealed class ResultTests
{
    [Fact]
    public void Exito_creado_y_fallo()
    {
        Assert.Equal(200, Result<int>.Exito(1).EstadoExito);
        Assert.Equal(201, Result<int>.Creado(1).EstadoExito);
        Result<int> fallo = Errores.SinPermiso();
        Assert.False(fallo.EsExito);
        Assert.Throws<ArgumentException>(() => Result<int>.Fallo(Array.Empty<Error>()));
    }

    [Fact]
    public void Errores_del_contrato_tienen_codigo_y_estado()
    {
        Assert.Equal(404, Errores.DocumentoNoEncontrado("EXP-1").Estado);
        Assert.Equal("EXPEDIENTE_NO_EDITABLE", Errores.ExpedienteNoEditable("BLOQUEADO").Codigo);
        Assert.Equal(409, Errores.ExpedienteNoEditable("BLOQUEADO").Estado);
        Assert.Equal("x", new RegistroDuplicadoException("x").Message);
    }
}

public sealed class ValidacionBehaviorTests
{
    public sealed record Peticion(string? Nombre, string? Codigo) : IRequest<Result<string>>;

    private sealed class Validador : AbstractValidator<Peticion>
    {
        public Validador()
        {
            RuleFor(p => p.Nombre).NotEmpty();
            RuleFor(p => p.Codigo).Must(c => c != "MALO").WithErrorCode("CODIGO_MALO");
            RuleFor(p => p.Codigo).Custom((c, contexto) =>
            {
                if (c == "VACIO")
                {
                    contexto.AddFailure(new FluentValidation.Results.ValidationFailure("codigo", "Falla sin código."));
                }
            });
        }
    }

    private static Task<Result<string>> Ejecutar(Peticion peticion) =>
        new ValidacionBehavior<Peticion, Result<string>>([new Validador()])
            .Handle(peticion, _ => Task.FromResult(Result<string>.Exito("ok")), CancellationToken.None);

    [Fact]
    public async Task Sin_fallas_continua()
    {
        var resultado = await Ejecutar(new("Ana", "BUENO"));
        Assert.Equal("ok", resultado.Valor);
    }

    [Fact]
    public async Task Fallas_dan_400_con_codigo_propio_o_por_defecto_y_campo_en_camel_case()
    {
        var resultado = await Ejecutar(new(null, "MALO"));

        Assert.Collection(resultado.Errores,
            e =>
            {
                Assert.Equal(ValidacionBehavior<Peticion, Result<string>>.CodigoPorDefecto, e.Codigo);
                Assert.Equal("Dato inválido: nombre", e.Titulo);
                Assert.Equal(400, e.Estado);
            },
            e => Assert.Equal("CODIGO_MALO", e.Codigo));
    }

    [Fact]
    public async Task Regla_sin_codigo_usa_el_codigo_por_defecto() =>
        Assert.Equal("DATOS_INVALIDOS", Assert.Single((await Ejecutar(new("Ana", "VACIO"))).Errores).Codigo);
}

public sealed class AutorizacionBehaviorTests
{
    public sealed record SinDeclaracion : IRequest<Result<string>>;

    public sealed record DePaciente(string PacienteUuid, string? ModuloOrigen = null)
        : IRequest<Result<string>>, IRequiereAutorizacion, IPeticionDePaciente, IPeticionConModuloOrigen
    {
        public IReadOnlyCollection<string> PermisosUsuario => [Permisos.ResumenLeer];
        public IReadOnlyCollection<string> ModulosServicio => ["CE"];
    }

    public sealed record Administrativa : IRequest<Result<string>>, IRequiereAutorizacion
    {
        public IReadOnlyCollection<string> PermisosUsuario => [Permisos.ResumenLeer];
        public IReadOnlyCollection<string> ModulosServicio => [];
    }

    private readonly IUsuarioActual _usuario = Substitute.For<IUsuarioActual>();
    private readonly IAccesosEmergenciaRepositorio _emergencias = Substitute.For<IAccesosEmergenciaRepositorio>();
    private readonly IReloj _reloj = Substitute.For<IReloj>();

    private AutorizacionBehaviorTests Como(string? rol, string? modulo = "EXP", string? personal = "medico", bool autenticado = true)
    {
        _usuario.EstaAutenticado.Returns(autenticado);
        _usuario.Roles.Returns(rol is null ? [] : [rol]);
        _usuario.Modulos.Returns(modulo is null ? [] : [modulo]);
        _usuario.PersonalUuid.Returns(personal);
        return this;
    }

    private async Task<string?> CodigoAsync<T>(T peticion) where T : notnull
    {
        var behavior = new AutorizacionBehavior<T, Result<string>>(
            _usuario, new MapaPermisos(Microsoft.Extensions.Options.Options.Create(new AutorizacionOpciones())), _emergencias, _reloj,
            NullLogger<AutorizacionBehavior<T, Result<string>>>.Instance);
        var resultado = await behavior.Handle(peticion, _ => Task.FromResult(Result<string>.Exito("ok")), CancellationToken.None);
        return resultado.EsExito ? null : resultado.Errores[0].Codigo;
    }

    [Fact]
    public async Task Sin_token_401() => Assert.Equal("NO_AUTENTICADO", await Como(Roles.Medico, autenticado: false).CodigoAsync(new DePaciente("p")));

    [Fact]
    public async Task Peticion_sin_declaracion_se_rechaza() => Assert.Equal("SIN_PERMISO", await Como(Roles.Medico).CodigoAsync(new SinDeclaracion()));

    [Fact]
    public async Task Servicio_autorizado_por_modulo_y_origen()
    {
        Assert.Null(await Como(Roles.Servicio, "CE", null).CodigoAsync(new DePaciente("p", "CE")));
        Assert.Equal("MODULO_NO_COINCIDE", await Como(Roles.Servicio, "CE", null).CodigoAsync(new DePaciente("p", "URG")));
        Assert.Equal("SIN_PERMISO", await Como(Roles.Servicio, "FAR", null).CodigoAsync(new DePaciente("p", "FAR")));
        Assert.Equal("SIN_PERMISO", await Como(Roles.Servicio, null, null).CodigoAsync(new DePaciente("p")));
    }

    [Fact]
    public async Task Usuario_con_permiso_del_rol() => Assert.Null(await Como(Roles.Medico).CodigoAsync(new DePaciente("p")));

    [Fact]
    public async Task Acceso_de_emergencia_vigente_concede_lectura()
    {
        _emergencias.TieneVigenteAsync("p", "registro", Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns(true);

        Assert.Null(await Como(Roles.Registro, personal: "registro").CodigoAsync(new DePaciente("p")));
        Assert.Equal("SIN_PERMISO", await Como(Roles.Registro, personal: "otro").CodigoAsync(new DePaciente("p")));
        Assert.Equal("SIN_PERMISO", await Como(Roles.Registro, personal: null).CodigoAsync(new DePaciente("p")));
        Assert.Equal("SIN_PERMISO", await Como(Roles.Registro, personal: "registro").CodigoAsync(new Administrativa()));
    }
}
