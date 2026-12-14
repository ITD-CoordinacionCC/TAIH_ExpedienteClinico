using MongoDB.Bson;
using NSubstitute;
using TAIH_ExpedienteClinico.Application.Comun;
using TAIH_ExpedienteClinico.Application.Comun.Abstracciones;
using TAIH_ExpedienteClinico.Application.Features.Documentos;
using TAIH_ExpedienteClinico.Application.Features.Pacientes;
using TAIH_ExpedienteClinico.Domain.Catalogos;
using TAIH_ExpedienteClinico.Domain.Entidades;

namespace TAIH_ExpedienteClinico.UnitTests.Aplicacion;

public sealed class ReglasYMapeosAdicionalesTests
{
    [Theory]
    [InlineData(TiposDocumento.NotaMedica, TiposNota.Consulta, true)]
    [InlineData(TiposDocumento.NotaMedica, null, false)]
    [InlineData(TiposDocumento.NotaMedica, "OTRA", false)]
    [InlineData(TiposDocumento.NotaEnfermeria, null, true)]
    [InlineData(TiposDocumento.NotaEnfermeria, TiposNota.Evolucion, false)]
    public void Tipo_de_nota_solo_con_nota_medica(string tipoDocumento, string? tipoNota, bool valido) =>
        Assert.Equal(valido, ReglasTipoNota.EsValido(tipoDocumento, tipoNota));

    [Fact]
    public void Ficha_de_trabajo_social_con_telefono_y_responsable()
    {
        var paciente = new Paciente
        {
            Contacto = new Contacto { Telefono = "6181234567" },
            PersonaResponsable = new PersonaResponsable { Nombre = "Juan", Telefono = "6187654321" }
        };
        var contacto = Assert.IsType<ContactoTrabajoSocialDto>(MapeoPaciente.AFichaServicio(paciente, incluirContacto: true).Contacto);
        Assert.Equal("6181234567", contacto.Telefono);
        Assert.Equal("Juan", contacto.PersonaResponsable!.Nombre);
    }

    [Fact]
    public void Ficha_de_usuario_con_derechohabiencia_consultada()
    {
        var reloj = Substitute.For<IReloj>();
        reloj.ALocal(Arg.Any<DateTime>()).Returns("2026-12-10T09:00:00");
        var paciente = new Paciente { Derechohabiencia = new DerechohabienciaConsultada { NumeroAfiliacion = "AF-1", Vigente = true } };

        var ficha = MapeoPaciente.AFichaUsuario(paciente, incluirDatosAdministrativos: false, reloj);

        Assert.Equal("AF-1", ficha.Derechohabiencia!.NumeroAfiliacion);
        Assert.Equal("2026-12-10T09:00:00", ficha.Derechohabiencia.ConsultadoEn);
    }

    [Fact]
    public void Conversor_json_ida_y_vuelta()
    {
        var bson = ConversorJson.ABson(System.Text.Json.JsonDocument.Parse("{\"pesoKg\":70.5,\"nota\":\"ok\"}").RootElement);
        var json = ConversorJson.AJson(bson)!;
        Assert.Equal(70.5, json["pesoKg"]!.GetValue<double>());
        Assert.Equal("ok", json["nota"]!.GetValue<string>());
    }

    [Fact]
    public async Task Medicion_con_peso_y_talla_numericos()
    {
        var mediciones = Substitute.For<IMedicionesRepositorio>();
        var efectos = new EfectosDocumento(mediciones, Substitute.For<IDiagnosticosRepositorio>(), Substitute.For<ICatalogoCie10Lectura>(), Substitute.For<IReloj>());

        await efectos.AplicarAsync(new Documento
        {
            TipoDocumento = TiposDocumento.NotaEnfermeria, FechaHora = "2026-12-10T08:00:00",
            Contenido = new BsonDocument("signosVitales", new BsonDocument { ["pesoKg"] = 70, ["tallaCm"] = 165.5 })
        }, CancellationToken.None);

        await mediciones.Received(1).InsertarAsync(Arg.Is<Medicion>(m => m.PesoKg == 70 && m.TallaCm == 165.5), Arg.Any<CancellationToken>());
    }
}
