using System.Runtime.CompilerServices;
using Microsoft.Extensions.Options;
using NSubstitute;
using TAIH_ExpedienteClinico.Application.Comun.Seguridad;
using TAIH_ExpedienteClinico.Application.Features.Documentos;
using TAIH_ExpedienteClinico.Domain.Catalogos;
using TAIH_ExpedienteClinico.Domain.Entidades;

namespace TAIH_ExpedienteClinico.UnitTests.Aplicacion;

public sealed class RolesTests
{
    [Theory]
    [InlineData("EXP_MEDICO", true)]
    [InlineData("EXP_ADMIN", true)]
    [InlineData("EC_MEDICO", false)] // 14.2: ya no hay equivalencia EC_* = EXP_*
    [InlineData("exp_medico", false)]
    [InlineData("SERVICIO", false)]
    [InlineData("QX_MEDICO", false)]
    public void Solo_los_roles_EXP_son_de_Expediente(string rol, bool esperado) => Assert.Equal(esperado, Roles.EsDeExpediente(rol));

    private static IUsuarioActual Usuario(string[] roles, string[] modulos)
    {
        var usuario = Substitute.For<IUsuarioActual>();
        usuario.Roles.Returns(roles);
        usuario.Modulos.Returns(modulos);
        return usuario;
    }

    [Fact]
    public void Rol_y_modulo_en_lista_nunca_se_toma_el_primero()
    {
        var multiple = Usuario(["QX_MEDICO", "EXP_MEDICO", "EXP_REGISTRO"], ["QX", "EXP"]);
        Assert.True(multiple.EsUsuarioDeExpediente());
        Assert.Equal(["EXP_MEDICO", "EXP_REGISTRO"], multiple.RolesExpediente());
        Assert.Null(multiple.ModuloServicio()); // varios módulos: no es un token de servicio de un solo módulo

        Assert.False(Usuario(["EXP_MEDICO"], ["QX"]).EsUsuarioDeExpediente()); // falta EXP en modulo
        Assert.False(Usuario(["QX_MEDICO"], ["EXP"]).EsUsuarioDeExpediente()); // falta rol EXP_*
        Assert.False(Usuario([], []).EsUsuarioDeExpediente());

        var servicio = Usuario([Roles.Servicio], ["CE"]);
        Assert.True(servicio.EsServicio());
        Assert.Equal("CE", servicio.ModuloServicio());
    }
}

public sealed class MapaPermisosTests
{
    private static MapaPermisos Mapa(Dictionary<string, string[]>? roles = null) =>
        new(Options.Create(new AutorizacionOpciones { Roles = roles ?? [] }));

    [Fact]
    public void Tabla_por_defecto_de_la_seccion_6_2()
    {
        var mapa = Mapa();
        Assert.Contains(Permisos.FallecimientoRegistrar, mapa.PermisosDe([Roles.Medico]));
        Assert.Contains(Permisos.FallecimientoRegistrar, mapa.PermisosDe([Roles.Registro]));
        Assert.DoesNotContain(Permisos.FichaLeer, mapa.PermisosDe([Roles.Enfermeria]));
        Assert.Equal([Permisos.Respaldar], mapa.PermisosDe([Roles.Admin]));
        Assert.Empty(mapa.PermisosDe(["EC_RESPONSABLE"]));
        // Varios roles EXP_*: unión de permisos.
        var union = mapa.PermisosDe([Roles.Registro, Roles.Admin, "QX_MEDICO"]);
        Assert.Contains(Permisos.PacienteCrear, union);
        Assert.Contains(Permisos.Respaldar, union);
    }

    [Theory]
    [InlineData(" ")]
    [InlineData("EXP_DESCONOCIDO")]
    [InlineData("SERVICIO")]
    public void Sin_permisos_para_roles_vacios_o_desconocidos(string rol) => Assert.Empty(Mapa().PermisosDe([rol]));

    [Fact]
    public void La_configuracion_reemplaza_el_rol_EXP_indicado()
    {
        var mapa = Mapa(new() { ["EXP_MEDICO"] = [Permisos.PacienteBuscar], ["QX_MEDICO"] = [Permisos.ResumenLeer] });
        Assert.Equal([Permisos.PacienteBuscar], mapa.PermisosDe(["EXP_MEDICO"]));
        Assert.Empty(mapa.PermisosDe(["QX_MEDICO"])); // solo cuentan los roles EXP_*
        Assert.Contains(Permisos.PacienteCrear, mapa.PermisosDe(["EXP_REGISTRO"])); // los demás conservan la tabla 6.2
    }
}

public sealed class PermisosDocumentoTests
{
    [Theory]
    [InlineData(TiposDocumento.HistoriaClinica, Permisos.HistoriaEscribir)]
    [InlineData(TiposDocumento.NotaEnfermeria, Permisos.NotaEnfermeriaEscribir)]
    [InlineData(TiposDocumento.Consentimiento, Permisos.ConsentimientoRegistrar)]
    [InlineData(TiposDocumento.NotaMedica, Permisos.NotaMedicaEscribir)]
    [InlineData(TiposDocumento.NotaAnestesica, Permisos.NotaMedicaEscribir)]
    [InlineData(TiposDocumento.NotaPostoperatoria, Permisos.NotaMedicaEscribir)]
    [InlineData(TiposDocumento.IncidenciaQuirurgica, Permisos.NotaMedicaEscribir)]
    public void Permiso_por_tipo(string tipo, string permiso) => Assert.Equal([permiso], PermisosDocumento.ParaEscribir(tipo));

    [Fact]
    public void Tipo_desconocido_exige_algun_permiso_de_escritura() =>
        Assert.Equal(PermisosDocumento.Escritura, PermisosDocumento.ParaEscribir(null));
}

public sealed class VisibilidadDocumentosTests
{
    private static IUsuarioActual Usuario(string rol, string? modulo = "EXP", string? personal = "yo")
    {
        var usuario = Substitute.For<IUsuarioActual>();
        usuario.Roles.Returns([rol]);
        usuario.Modulos.Returns(modulo is null ? [] : [modulo]);
        usuario.PersonalUuid.Returns(personal);
        return usuario;
    }

    private static Documento Doc(string tipo = TiposDocumento.NotaMedica, string estado = EstadosDocumento.Firmado, string autor = "yo", string origen = "CE") =>
        new() { TipoDocumento = tipo, Estado = estado, AutorPersonalUuid = autor, ModuloOrigen = origen };

    [Fact]
    public void Servicio_sin_modulo_no_ve_nada() => Assert.False(VisibilidadDocumentos.PuedeVer(Usuario(Roles.Servicio, null), Doc()));

    [Fact]
    public void Servicio_ve_lo_propio() => Assert.True(VisibilidadDocumentos.PuedeVer(Usuario(Roles.Servicio, "CE"), Doc()));

    [Fact]
    public void Borrador_solo_para_su_autor()
    {
        Assert.True(VisibilidadDocumentos.PuedeVer(Usuario(Roles.Medico), Doc(estado: EstadosDocumento.Borrador)));
        Assert.False(VisibilidadDocumentos.PuedeVer(Usuario(Roles.Medico, personal: "otro"), Doc(estado: EstadosDocumento.Borrador)));
    }

    [Fact]
    public void Enfermeria_no_ve_historia_clinica()
    {
        Assert.False(VisibilidadDocumentos.PuedeVer(Usuario(Roles.Enfermeria), Doc(TiposDocumento.HistoriaClinica)));
        Assert.True(VisibilidadDocumentos.PuedeVer(Usuario(Roles.Enfermeria), Doc(TiposDocumento.NotaEnfermeria)));
        Assert.True(VisibilidadDocumentos.PuedeVer(Usuario(Roles.Medico), Doc(TiposDocumento.HistoriaClinica)));

        // Enfermería que además es médico sí la ve (unión de roles).
        var ambos = Substitute.For<IUsuarioActual>();
        ambos.Roles.Returns([Roles.Enfermeria, Roles.Medico]);
        ambos.Modulos.Returns(["EXP"]);
        ambos.PersonalUuid.Returns("yo");
        Assert.True(VisibilidadDocumentos.PuedeVer(ambos, Doc(TiposDocumento.HistoriaClinica)));
    }
}

/// <summary>Toda petición declara sus permisos y módulos (falla cerrada si no). Se revisa cada una.</summary>
public sealed class DeclaracionDePermisosTests
{
    public static TheoryData<Type> Peticiones()
    {
        var datos = new TheoryData<Type>();
        foreach (var tipo in typeof(IRequiereAutorizacion).Assembly.GetTypes()
                     .Where(t => t is { IsAbstract: false, IsInterface: false } && typeof(IRequiereAutorizacion).IsAssignableFrom(t)))
        {
            datos.Add(tipo);
        }

        return datos;
    }

    [Theory]
    [MemberData(nameof(Peticiones))]
    public void Cada_peticion_declara_permisos_validos(Type tipo)
    {
        var peticion = (IRequiereAutorizacion)RuntimeHelpers.GetUninitializedObject(tipo);
        var todos = typeof(Permisos).GetFields().Where(f => f.IsLiteral).Select(f => (string)f.GetValue(null)!).ToHashSet();
        var modulos = typeof(Modulos).GetFields().Where(f => f.IsLiteral).Select(f => (string)f.GetValue(null)!).ToHashSet();

        Assert.NotEmpty(peticion.PermisosUsuario);
        Assert.All(peticion.PermisosUsuario, p => Assert.Contains(p, todos));
        Assert.All(peticion.ModulosServicio, m => Assert.Contains(m, modulos));
        Assert.DoesNotContain(Modulos.Expediente, peticion.ModulosServicio);
    }
}
