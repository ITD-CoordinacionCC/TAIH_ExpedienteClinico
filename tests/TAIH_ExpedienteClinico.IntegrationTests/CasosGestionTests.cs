using System.Net;
using TAIH_ExpedienteClinico.IntegrationTests.Infraestructura;

namespace TAIH_ExpedienteClinico.IntegrationTests;

/// <summary>CU-22 (pasivos), CU-24 (depuración), CU-28 (solicitudes de instancia y copia PDF), CU-30 (reportes) y CU-23 (respaldos).</summary>
[Collection(ColeccionApi.Nombre)]
public sealed class CasosGestionTests(ApiFixture api)
{
    private HttpClient Responsable => api.Usuario("EXP_RESPONSABLE", Datos.Responsable);

    [Fact]
    public async Task Clasificacion_pasivo_y_depuracion()
    {
        var uuid = await Datos.AbrirPacienteAsync(api);

        // Recién atendido: no se propone como pasivo ni es candidato a depuración.
        Assert.DoesNotContain((await Responsable.GetAsync("/api/expedientes/propuesta-pasivos").OkAsync()).AsArray(), p => p.Texto("pacienteUuid") == uuid);
        Assert.DoesNotContain((await Responsable.GetAsync("/api/depuraciones/candidatos").OkAsync()).AsArray(), p => p.Texto("pacienteUuid") == uuid);

        var clasificacion = await Responsable.PostAsync("/api/expedientes/clasificar",
            ApiFixture.Cuerpo("clasificacion", new { pacientesUuid = new[] { uuid } })).OkAsync();
        Assert.Equal(1, clasificacion["solicitados"]!.GetValue<int>());
        Assert.Equal(0, clasificacion["pasadosAPasivo"]!.GetValue<long>());
        Assert.Equal(HttpStatusCode.BadRequest, (await Responsable.PostAsync("/api/expedientes/clasificar",
            ApiFixture.Cuerpo("clasificacion", new { pacientesUuid = Array.Empty<string>() }))).StatusCode);

        Assert.Equal("ESTADO_INVALIDO", await Responsable.PostAsync("/api/depuraciones",
            ApiFixture.Cuerpo("depuracion", new { pacienteUuid = uuid, decision = "BAJA", procesoLegalAbierto = false })).ErrorAsync(HttpStatusCode.Conflict));
        Assert.Equal("ESTADO_INVALIDO", await Responsable.PostAsync("/api/depuraciones",
            ApiFixture.Cuerpo("depuracion", new { pacienteUuid = uuid, decision = "ARCHIVO_HISTORICO", procesoLegalAbierto = true })).ErrorAsync(HttpStatusCode.Conflict));
        Assert.Equal(HttpStatusCode.BadRequest, (await Responsable.PostAsync("/api/depuraciones",
            ApiFixture.Cuerpo("depuracion", new { pacienteUuid = uuid, decision = "QUEMAR" }))).StatusCode);
        Assert.Equal("SIN_PERMISO", await api.Usuario("EXP_MEDICO", Datos.Medico).GetAsync("/api/depuraciones/candidatos").ErrorAsync(HttpStatusCode.Forbidden));
    }

    [Fact]
    public async Task Solicitud_de_instancia_con_copia_pdf()
    {
        var uuid = await Datos.AbrirPacienteAsync(api);
        await Datos.RegistrarNotaAsync(api, "CE", uuid, tipoNota: "CONSULTA").OkAsync(HttpStatusCode.Created);

        var devuelta = await Responsable.PostAsync("/api/solicitudes-instancia", ApiFixture.Cuerpo("solicitudInstancia", new
        {
            pacienteUuid = uuid,
            solicitante = new { nombre = "Lic. Pérez", institucion = "Fiscalía" },
            fechaSolicitud = "2026-12-09"
        })).OkAsync(HttpStatusCode.Created);
        Assert.Equal("DEVUELTA", devuelta.Texto("estado"));

        var solicitud = await Responsable.PostAsync("/api/solicitudes-instancia", ApiFixture.Cuerpo("solicitudInstancia", new
        {
            pacienteUuid = uuid,
            solicitante = new { nombre = "Lic. Pérez", institucion = "Fiscalía" },
            fundamento = "Oficio 123/2026, art. 5 NOM-004",
            fechaSolicitud = "2026-12-09"
        })).OkAsync(HttpStatusCode.Created);
        var id = solicitud.Texto("id");
        Assert.StartsWith("EXP-SOL-", solicitud.Texto("folioSolicitud"));
        Assert.Contains((await Responsable.GetAsync("/api/solicitudes-instancia?estado=REGISTRADA").OkAsync()).AsArray(), s => s.Texto("id") == id);

        Assert.Equal("ESTADO_INVALIDO", await Responsable.PostAsync($"/api/solicitudes-instancia/{id}/copia", null).ErrorAsync(HttpStatusCode.Conflict));
        var aprobada = await Responsable.PostAsync($"/api/solicitudes-instancia/{id}/resolver",
            ApiFixture.Cuerpo("resolucion", new { aprobar = true, motivo = "Procede" })).OkAsync();
        Assert.Equal("APROBADA", aprobada.Texto("estado"));
        Assert.NotEmpty(aprobada["documentosIncluidos"]!.AsArray());

        var entregada = await Responsable.PostAsync($"/api/solicitudes-instancia/{id}/copia", null).OkAsync(HttpStatusCode.Created);
        Assert.Equal("ENTREGADA", entregada.Texto("estado"));
        Assert.StartsWith("EXP-COP-", entregada["entrega"].Texto("folioCopia"));

        var pdf = await Responsable.GetAsync($"/api/solicitudes-instancia/{id}/copia");
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType!.MediaType);
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString((await pdf.Content.ReadAsByteArrayAsync())[..4]));

        var otra = await Responsable.PostAsync("/api/solicitudes-instancia", ApiFixture.Cuerpo("solicitudInstancia", new
        {
            pacienteUuid = uuid, solicitante = new { nombre = "X", institucion = "Y" }, fundamento = "Z", fechaSolicitud = "2026-12-09"
        })).OkAsync(HttpStatusCode.Created);
        Assert.Equal(HttpStatusCode.BadRequest, (await Responsable.PostAsync($"/api/solicitudes-instancia/{otra.Texto("id")}/resolver",
            ApiFixture.Cuerpo("resolucion", new { aprobar = true, documentosIncluidos = new[] { "EXP-2026-999999" } }))).StatusCode);
        var rechazada = await Responsable.PostAsync($"/api/solicitudes-instancia/{otra.Texto("id")}/resolver",
            ApiFixture.Cuerpo("resolucion", new { aprobar = false, motivo = "Sin firma del juez" })).OkAsync();
        Assert.Equal("RECHAZADA", rechazada.Texto("estado"));
        Assert.Equal("RECURSO_NO_ENCONTRADO", await Responsable.GetAsync("/api/solicitudes-instancia/000000000000000000000000/copia")
            .ErrorAsync(HttpStatusCode.NotFound));
    }

    [Theory]
    [InlineData("expedientes-abiertos")]
    [InlineData("atenciones-por-servicio")]
    [InlineData("diagnosticos-frecuentes")]
    [InlineData("expedientes-incompletos")]
    public async Task Reportes_agregados_sin_identidad(string tipo)
    {
        var uuid = await Datos.AbrirPacienteAsync(api);
        await Datos.RegistrarNotaAsync(api, "CE", uuid, tipoNota: "CONSULTA", fechaHora: "2026-12-05T10:00:00", contenido: new
        {
            diagnosticos = new[] { new { codigoCie10 = "K35.8", descripcion = "Apendicitis", tipo = "PRINCIPAL", certeza = "DEFINITIVO" } }
        }).OkAsync(HttpStatusCode.Created);

        var reporte = await Responsable.GetAsync($"/api/reportes/{tipo}?desde=2026-01-01&hasta=2026-12-31").OkAsync();
        Assert.True(reporte["total"]!.GetValue<long>() > 0);
        Assert.DoesNotContain(uuid, reporte.ToJsonString());
    }

    [Fact]
    public async Task Reporte_invalido_da_400()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await Responsable.GetAsync("/api/reportes/pacientes-favoritos")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Responsable.GetAsync("/api/reportes/expedientes-abiertos?desde=2026-12-31&hasta=2026-01-01")).StatusCode);
    }

    [Fact]
    public async Task Respaldo_y_restauracion_verifican_integridad()
    {
        var admin = api.Usuario("EXP_ADMIN", Datos.Admin);
        var respaldo = await admin.PostAsync("/api/admin/respaldos", null).OkAsync(HttpStatusCode.Created);
        Assert.Equal("OK", respaldo.Texto("estado"));
        Assert.Equal(64, respaldo.Texto("sha256").Length);

        Assert.Contains((await admin.GetAsync("/api/admin/respaldos").OkAsync()).AsArray(), r => r.Texto("id") == respaldo.Texto("id"));

        var restauracion = await admin.PostAsync($"/api/admin/respaldos/{respaldo.Texto("id")}/restaurar", null).OkAsync();
        Assert.Equal("OK", restauracion.Texto("verificacionIntegridad"));

        // Tras restaurar, la API sigue respondiendo con los datos del respaldo.
        Assert.Equal(HttpStatusCode.OK, (await api.Servicio("CE").GetAsync($"/api/pacientes/{ApiFixture.PacienteDemo}")).StatusCode);
        Assert.Equal("RECURSO_NO_ENCONTRADO", await admin.PostAsync("/api/admin/respaldos/000000000000000000000000/restaurar", null)
            .ErrorAsync(HttpStatusCode.NotFound));
        Assert.Equal("SIN_PERMISO", await Responsable.PostAsync("/api/admin/respaldos", null).ErrorAsync(HttpStatusCode.Forbidden));
    }
}
