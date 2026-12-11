using System.Net;
using TAIH_ExpedienteClinico.IntegrationTests.Infraestructura;

namespace TAIH_ExpedienteClinico.IntegrationTests;

/// <summary>EXP-8 / CU-40: lo registra un usuario de Expediente; los módulos externos no pueden; EVENTO_CENTINELA no marca fallecido.</summary>
[Collection(ColeccionApi.Nombre)]
public sealed class FallecimientoTests(ApiFixture api)
{
    private const string Registro = "d4e5f6a7-b8c9-4d0e-8f1a-2b3c4d5e6f70";

    private async Task<string> AbrirPacienteAsync()
    {
        var curp = $"FALL{Random.Shared.Next(100000, 999999)}HDGXYZ{(char)('A' + Random.Shared.Next(26))}{Random.Shared.Next(10)}";
        var respuesta = await api.Servicio("URG").PostAsync("/api/pacientes", ApiFixture.Cuerpo("paciente", new
        {
            moduloOrigen = "URG",
            folioReferencia = "URG-" + Guid.NewGuid().ToString("N")[..10],
            nombre = "Pedro",
            apellidoPaterno = "Ruiz",
            curp,
            fechaNacimiento = "1950-03-03",
            sexo = "M"
        }));
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        return (await ApiFixture.LeerAsync(respuesta))["data"]!["attributes"]!["pacienteUuid"]!.GetValue<string>();
    }

    private static object Fallecimiento(string uuid) => new
    {
        pacienteUuid = uuid,
        fechaHoraFallecimiento = "2026-12-09T23:15:00",
        causaCie10 = "I21.9",
        medicoCertificaPersonalUuid = ApiFixture.MedicoDemo
    };

    [Theory]
    [InlineData("CE")]
    [InlineData("IMG")]
    [InlineData("FAR")]
    [InlineData("TS")]
    public async Task Solo_URG_HOS_y_QX_registran_fallecimiento_por_servicio(string modulo)
    {
        var uuid = await AbrirPacienteAsync();
        var respuesta = await api.Servicio(modulo).PostAsync("/api/fallecimientos", ApiFixture.Cuerpo("fallecimiento", Fallecimiento(uuid)));
        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
    }

    /// <summary>15.3: Urgencias envía EXP-8 al registrar el egreso por defunción; el reintento es idempotente.</summary>
    [Fact]
    public async Task Urgencias_registra_fallecimiento_con_idempotencia()
    {
        var uuid = await AbrirPacienteAsync();
        var urgencias = api.Servicio("URG");
        var folio = "URG-20261210-" + Random.Shared.Next(10_000_000, 99_999_999) + "-DEF";
        object Cuerpo(string? moduloOrigen = "URG", string? folioReferencia = null) => new
        {
            moduloOrigen,
            folioReferencia = folioReferencia ?? folio,
            pacienteUuid = uuid,
            fechaHoraFallecimiento = "2026-12-09T23:15:00",
            causaCie10 = "I21.9",
            medicoCertificaPersonalUuid = ApiFixture.MedicoDemo
        };

        var sinFolio = await urgencias.PostAsync("/api/fallecimientos", ApiFixture.Cuerpo("fallecimiento", new
        {
            moduloOrigen = "URG", pacienteUuid = uuid, fechaHoraFallecimiento = "2026-12-09T23:15:00", causaCie10 = "I21.9"
        }));
        Assert.Equal(HttpStatusCode.BadRequest, sinFolio.StatusCode);

        var otroModulo = await urgencias.PostAsync("/api/fallecimientos", ApiFixture.Cuerpo("fallecimiento", Cuerpo("HOS", "HOS-DEF-1")));
        Assert.Equal(HttpStatusCode.Forbidden, otroModulo.StatusCode);

        var primero = await urgencias.PostAsync("/api/fallecimientos", ApiFixture.Cuerpo("fallecimiento", Cuerpo()));
        Assert.Equal(HttpStatusCode.Created, primero.StatusCode);
        var folioDocumento = (await ApiFixture.LeerAsync(primero))["data"]!["attributes"]!["folioDocumento"]!.GetValue<string>();

        var repetido = await urgencias.PostAsync("/api/fallecimientos", ApiFixture.Cuerpo("fallecimiento", Cuerpo()));
        Assert.Equal(HttpStatusCode.OK, repetido.StatusCode);
        Assert.Equal(folioDocumento, (await ApiFixture.LeerAsync(repetido))["data"]!["attributes"]!["folioDocumento"]!.GetValue<string>());

        var otroFolio = await urgencias.PostAsync("/api/fallecimientos", ApiFixture.Cuerpo("fallecimiento", Cuerpo(folioReferencia: folio + "2")));
        Assert.Equal(HttpStatusCode.Conflict, otroFolio.StatusCode);
    }

    /// <summary>13.5 y 13.6: un EVENTO_CENTINELA de Quirófano se guarda, pero nunca marca al paciente como fallecido.</summary>
    [Fact]
    public async Task Evento_centinela_no_marca_fallecido()
    {
        var uuid = await AbrirPacienteAsync();
        var incidencia = await api.Servicio("QX").PostAsync("/api/documentos-clinicos", ApiFixture.Cuerpo("documentoClinico", new
        {
            moduloOrigen = "QX",
            folioReferencia = "QX-2026-" + Random.Shared.Next(100_000, 999_999) + "-INC-001",
            pacienteUuid = uuid,
            tipoDocumento = "INCIDENCIA_QUIRURGICA",
            autorPersonalUuid = ApiFixture.MedicoDemo,
            fechaHora = "2026-12-09T10:00:00",
            contenido = new { tipoIncidencia = "EVENTO_CENTINELA", descripcion = "Paro cardiorrespiratorio transoperatorio" }
        }));
        Assert.Equal(HttpStatusCode.Created, incidencia.StatusCode);

        var ficha = (await ApiFixture.LeerAsync(await api.Servicio("CE").GetAsync($"/api/pacientes/{uuid}")))["data"]!["attributes"]!;
        Assert.False(ficha["fallecido"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Registro_de_EXP_marca_fallecido_y_bloquea_nuevas_atenciones()
    {
        var uuid = await AbrirPacienteAsync();
        var registro = api.Usuario("EXP_REGISTRO", Registro);

        var primero = await registro.PostAsync("/api/fallecimientos", ApiFixture.Cuerpo("fallecimiento", Fallecimiento(uuid)));
        Assert.Equal(HttpStatusCode.Created, primero.StatusCode);
        var datos = (await ApiFixture.LeerAsync(primero))["data"]!["attributes"]!;
        Assert.True(datos["fallecido"]!.GetValue<bool>());
        Assert.Equal("ACTIVO", datos["estadoExpediente"]!.GetValue<string>());

        var segundo = await registro.PostAsync("/api/fallecimientos", ApiFixture.Cuerpo("fallecimiento", Fallecimiento(uuid)));
        Assert.Equal(HttpStatusCode.Conflict, segundo.StatusCode);
        Assert.Equal("PACIENTE_FALLECIDO", await ApiFixture.CodigoErrorAsync(segundo));

        var nota = await api.Servicio("HOS").PostAsync("/api/documentos-clinicos", ApiFixture.Cuerpo("documentoClinico", new
        {
            moduloOrigen = "HOS",
            folioReferencia = "HOS-" + Guid.NewGuid().ToString("N")[..10],
            pacienteUuid = uuid,
            tipoDocumento = "NOTA_ENFERMERIA",
            autorPersonalUuid = ApiFixture.MedicoDemo,
            fechaHora = "2026-12-10T08:00:00",
            contenido = new { observaciones = "Sin signos vitales" }
        }));
        Assert.Equal(HttpStatusCode.Conflict, nota.StatusCode);
        Assert.Equal("PACIENTE_FALLECIDO", await ApiFixture.CodigoErrorAsync(nota));

        var ficha = (await ApiFixture.LeerAsync(await api.Servicio("CE").GetAsync($"/api/pacientes/{uuid}")))["data"]!["attributes"]!;
        Assert.True(ficha["fallecido"]!.GetValue<bool>());
        Assert.Equal("2026-12-09T23:15:00", ficha["fechaFallecimiento"]!.GetValue<string>());
    }

    [Fact]
    public async Task Incidencia_evento_centinela_de_quirofano_no_marca_fallecido()
    {
        var uuid = await AbrirPacienteAsync();
        var incidencia = await api.Servicio("QX").PostAsync("/api/documentos-clinicos", ApiFixture.Cuerpo("documentoClinico", new
        {
            moduloOrigen = "QX",
            folioReferencia = "QX-" + Guid.NewGuid().ToString("N")[..10],
            pacienteUuid = uuid,
            tipoDocumento = "INCIDENCIA_QUIRURGICA",
            autorPersonalUuid = ApiFixture.MedicoDemo,
            fechaHora = "2026-12-10T07:30:00",
            contenido = new
            {
                tipoIncidencia = "EVENTO_CENTINELA",
                descripcion = "Paro cardiorrespiratorio en quirófano",
                diagnosticos = new[] { new { codigoCie10 = "I46.9", descripcion = "Paro cardíaco", tipo = "PRINCIPAL", certeza = "DEFINITIVO" } }
            }
        }));
        Assert.Equal(HttpStatusCode.Created, incidencia.StatusCode);

        var ficha = (await ApiFixture.LeerAsync(await api.Servicio("QX").GetAsync($"/api/pacientes/{uuid}")))["data"]!["attributes"]!;
        Assert.False(ficha["fallecido"]!.GetValue<bool>());
    }
}
