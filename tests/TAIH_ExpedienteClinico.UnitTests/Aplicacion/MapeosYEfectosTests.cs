using MongoDB.Bson;
using NSubstitute;
using TAIH_ExpedienteClinico.Application.Comun;
using TAIH_ExpedienteClinico.Application.Comun.Abstracciones;
using TAIH_ExpedienteClinico.Application.Features.Documentos;
using TAIH_ExpedienteClinico.Application.Features.Pacientes;
using TAIH_ExpedienteClinico.Domain.Catalogos;
using TAIH_ExpedienteClinico.Domain.Entidades;

namespace TAIH_ExpedienteClinico.UnitTests.Aplicacion;

public sealed class EfectosDocumentoTests
{
    private readonly IMedicionesRepositorio _mediciones = Substitute.For<IMedicionesRepositorio>();
    private readonly IDiagnosticosRepositorio _diagnosticos = Substitute.For<IDiagnosticosRepositorio>();
    private readonly ICatalogoCie10Lectura _catalogo = Substitute.For<ICatalogoCie10Lectura>();
    private readonly IReloj _reloj = Substitute.For<IReloj>();

    private EfectosDocumento Efectos => new(_mediciones, _diagnosticos, _catalogo, _reloj);

    private static Documento Nota(BsonDocument contenido, string tipo = TiposDocumento.NotaMedica,
        string categoria = CategoriasDocumento.Clinico) => new()
    {
        PacienteUuid = "p", FolioDocumento = "EXP-2026-000001", ModuloOrigen = "CE", TipoDocumento = tipo, Categoria = categoria,
        FechaHora = "2026-12-10T09:00:00", Contenido = contenido
    };

    [Fact]
    public async Task Signos_no_numericos_se_guardan_sin_peso_ni_talla()
    {
        await Efectos.AplicarAsync(Nota(new BsonDocument("signosVitales", new BsonDocument { ["pesoKg"] = BsonNull.Value, ["tensionArterial"] = "120/80" })),
            CancellationToken.None);
        await _mediciones.Received(1).InsertarAsync(Arg.Is<Medicion>(m => m.PesoKg == null && m.TallaCm == null && m.FechaHora == "2026-12-10T09:00:00"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Sin_signos_ni_diagnosticos_validos_no_hace_nada()
    {
        await Efectos.AplicarAsync(Nota(new BsonDocument { ["signosVitales"] = "x", ["diagnosticos"] = "y" }), CancellationToken.None);
        await Efectos.AplicarAsync(Nota(new BsonDocument("diagnosticos", new BsonArray()), TiposDocumento.NotaEnfermeria), CancellationToken.None);

        await _mediciones.DidNotReceiveWithAnyArgs().InsertarAsync(default!, default);
        await _diagnosticos.DidNotReceiveWithAnyArgs().InsertarAsync(default!, default);
    }

    [Fact]
    public async Task Diagnostico_vigente_del_catalogo_se_actualiza_y_conserva_cronico()
    {
        var existente = new Diagnostico { CodigoCie10 = "E11", Tipo = "SECUNDARIO", Certeza = "DEFINITIVO", Cronico = true };
        _catalogo.ObtenerAsync("E11", Arg.Any<CancellationToken>()).Returns(new CatalogoCie10 { Id = "E11", Codigo = "E11", Descripcion = "Diabetes" });
        _diagnosticos.ObtenerPorCodigoAsync("p", "E11", Arg.Any<CancellationToken>()).Returns(existente);

        await Efectos.AplicarAsync(Nota(new BsonDocument("diagnosticos", new BsonArray { new BsonDocument { ["codigoCie10"] = " e11 ", ["tipo"] = 5 } })),
            CancellationToken.None);

        await _diagnosticos.Received(1).ReemplazarAsync(existente, Arg.Any<CancellationToken>());
        Assert.Equal("SECUNDARIO", existente.Tipo);
        Assert.True(existente.Cronico);
        Assert.Equal("2026-12-10", existente.Fecha);
    }

    [Fact]
    public async Task Fecha_de_toma_es_la_fecha_de_la_medicion_y_el_resto_se_guarda_sin_renombrar()
    {
        var signos = new BsonDocument
        {
            ["pesoKg"] = 70.5, ["tallaCm"] = 170, ["fechaToma"] = "2026-12-09T22:15:00",
            ["presionSistolica"] = 120, ["glasgow"] = 15
        };
        await Efectos.AplicarAsync(Nota(new BsonDocument("signosVitales", signos)), CancellationToken.None);
        await Efectos.AplicarAsync(Nota(new BsonDocument("signosVitales", new BsonDocument { ["pesoKg"] = 71, ["fechaToma"] = "2026-12-09T22:15:00Z" })),
            CancellationToken.None);

        await _mediciones.Received(1).InsertarAsync(Arg.Is<Medicion>(m => m.FechaHora == "2026-12-09T22:15:00" && m.PesoKg == 70.5
            && m.TallaCm == 170 && m.SignosVitales!["glasgow"] == 15), Arg.Any<CancellationToken>());
        // fechaToma inválida (con Z) → se usa la fecha del documento.
        await _mediciones.Received(1).InsertarAsync(Arg.Is<Medicion>(m => m.FechaHora == "2026-12-10T09:00:00" && m.PesoKg == 71),
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(TiposDocumento.NotaPostoperatoria)]
    [InlineData(TiposDocumento.ResumenEstancia)]
    [InlineData(TiposDocumento.ReporteAtencionUrgencias)]
    [InlineData(TiposDocumento.HistoriaClinica)]
    public async Task Cualquier_documento_clinico_alimenta_diagnosticos(string tipo)
    {
        await Efectos.AplicarAsync(Nota(new BsonDocument("diagnosticos", new BsonArray
        {
            new BsonDocument { ["descripcion"] = "Apendicitis aguda", ["tipo"] = "PRINCIPAL", ["certeza"] = "PRESUNTIVO" }
        }), tipo), CancellationToken.None);

        await _diagnosticos.Received(1).InsertarAsync(Arg.Is<Diagnostico>(d => d.Descripcion == "Apendicitis aguda"
            && d.Tipo == "PRINCIPAL" && d.Certeza == "PRESUNTIVO" && d.Vigente && d.EnRevision), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Adjuntos_no_alimentan_diagnosticos_y_texto_libre_no_rechaza()
    {
        await Efectos.AplicarAsync(Nota(new BsonDocument("diagnosticos", new BsonArray { new BsonDocument("descripcion", "X") }),
            TiposDocumento.ResultadoLaboratorio, CategoriasDocumento.Adjunto), CancellationToken.None);
        await Efectos.AplicarAsync(Nota(new BsonDocument("diagnosticos", "Diagnósticos finales en texto libre"),
            TiposDocumento.ReporteAtencionUrgencias), CancellationToken.None);
        await Efectos.AplicarAsync(Nota(new BsonDocument("diagnosticos", new BsonArray { new BsonDocument("tipo", "PRINCIPAL") })),
            CancellationToken.None);

        await _diagnosticos.DidNotReceiveWithAnyArgs().InsertarAsync(default!, default);
    }

    [Fact]
    public async Task Diagnostico_sin_codigo_repetido_se_actualiza_por_descripcion_normalizada()
    {
        var existente = new Diagnostico { Descripcion = "Dolor abdominal", DescripcionNormalizada = "DOLOR ABDOMINAL", Vigente = false, Tipo = "PRINCIPAL" };
        _diagnosticos.ObtenerSinCodigoAsync("p", "DOLOR ABDOMINAL", Arg.Any<CancellationToken>()).Returns(existente);

        await Efectos.AplicarAsync(Nota(new BsonDocument("diagnosticos", new BsonArray
        {
            new BsonDocument { ["descripcion"] = " DOLOR Abdóminal ", ["certeza"] = "DEFINITIVO", ["tipo"] = "OTRO" }
        })), CancellationToken.None);

        await _diagnosticos.Received(1).ReemplazarAsync(existente, Arg.Any<CancellationToken>());
        await _diagnosticos.DidNotReceiveWithAnyArgs().InsertarAsync(default!, default);
        Assert.False(existente.Vigente);
        Assert.Equal("DEFINITIVO", existente.Certeza);
        Assert.Equal("PRINCIPAL", existente.Tipo);
        Assert.Equal("EXP-2026-000001", existente.FolioDocumento);
    }

    [Fact]
    public async Task Diagnostico_fuera_de_catalogo_queda_en_revision()
    {
        await Efectos.AplicarAsync(Nota(new BsonDocument("diagnosticos", new BsonArray
        {
            new BsonDocument { ["codigoCie10"] = "ZZZ", ["cronico"] = true },
            new BsonDocument { ["descripcion"] = "Solo texto" },
            "no-es-objeto"
        })), CancellationToken.None);

        await _diagnosticos.Received(1).InsertarAsync(Arg.Is<Diagnostico>(d => d.EnRevision && d.CodigoCie10 == null && d.Descripcion == "ZZZ" && d.Cronico),
            Arg.Any<CancellationToken>());
        await _diagnosticos.Received(1).InsertarAsync(Arg.Is<Diagnostico>(d => d.EnRevision && d.Descripcion == "Solo texto"), Arg.Any<CancellationToken>());
    }
}

public sealed class MapeosTests
{
    private readonly IReloj _reloj = Substitute.For<IReloj>();

    [Fact]
    public void Diagnostico_principal_o_el_primero()
    {
        Documento Con(BsonValue diagnosticos) => new() { Contenido = new BsonDocument("diagnosticos", diagnosticos) };

        Assert.Null(ObtenerHistorialAtencionesHandler.DiagnosticoPrincipal(new Documento { Contenido = [] }));
        Assert.Null(ObtenerHistorialAtencionesHandler.DiagnosticoPrincipal(Con(new BsonArray())));
        Assert.Null(ObtenerHistorialAtencionesHandler.DiagnosticoPrincipal(Con("texto")));

        var primero = ObtenerHistorialAtencionesHandler.DiagnosticoPrincipal(Con(new BsonArray
        {
            new BsonDocument { ["codigoCie10"] = "A00", ["tipo"] = "SECUNDARIO" },
            new BsonDocument { ["descripcion"] = 1 }
        }));
        Assert.Equal("A00", primero!.CodigoCie10);
        Assert.Null(primero.Descripcion);
    }

    [Fact]
    public void Ficha_de_servicio_entrega_contacto_solo_si_se_pide()
    {
        var paciente = new Paciente { PacienteUuid = "p", Contacto = null, PersonaResponsable = null };
        Assert.Null(MapeoPaciente.AFichaServicio(paciente, incluirContacto: false).Contacto);

        var contacto = Assert.IsType<ContactoTrabajoSocialDto>(MapeoPaciente.AFichaServicio(paciente, incluirContacto: true).Contacto);
        Assert.Null(contacto.Telefono);
        Assert.Null(contacto.PersonaResponsable);
    }

    [Fact]
    public void Ficha_de_usuario_oculta_domicilio_sin_permiso_de_edicion()
    {
        var paciente = new Paciente
        {
            Domicilio = new Domicilio { Calle = "Juárez" },
            HistorialCambios = [new CambioPaciente { Campo = "nombre" }],
            Derechohabiencia = null
        };

        var sinPermiso = MapeoPaciente.AFichaUsuario(paciente, incluirDatosAdministrativos: false, _reloj);
        Assert.Null(sinPermiso.Domicilio);
        Assert.Null(sinPermiso.HistorialCambios);
        Assert.Null(sinPermiso.Derechohabiencia);

        var conPermiso = MapeoPaciente.AFichaUsuario(paciente, incluirDatosAdministrativos: true, _reloj);
        Assert.Equal("Juárez", conPermiso.Domicilio!.Calle);
        Assert.Single(conPermiso.HistorialCambios!);
    }

    [Fact]
    public void Restricciones_de_escritura_a_errores()
    {
        Assert.Null(ErroresExpediente.PorRestriccion(new Paciente { EstadoExpediente = EstadosExpediente.Activo }));
        Assert.Equal("PACIENTE_FALLECIDO", ErroresExpediente.PorRestriccion(new Paciente { Fallecido = true })!.Codigo);
        Assert.Equal("EXPEDIENTE_NO_EDITABLE", ErroresExpediente.PorRestriccion(new Paciente { EstadoExpediente = EstadosExpediente.Bloqueado })!.Codigo);
        Assert.Null(ErroresExpediente.SiNoEditable(new Paciente { EstadoExpediente = EstadosExpediente.Pasivo }));
        Assert.Equal("EXPEDIENTE_NO_EDITABLE", ErroresExpediente.SiNoEditable(new Paciente { EstadoExpediente = EstadosExpediente.EnDepuracion })!.Codigo);
    }

    [Fact]
    public void Conversor_json_tolera_nulos() => Assert.Null(ConversorJson.AJson(null));
}
