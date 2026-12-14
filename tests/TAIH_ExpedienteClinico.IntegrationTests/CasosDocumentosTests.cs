using System.Net;
using System.Text;
using TAIH_ExpedienteClinico.IntegrationTests.Infraestructura;

namespace TAIH_ExpedienteClinico.IntegrationTests;

/// <summary>Captura propia y firma (CU-07, CU-25), addendum (CU-26), adjuntos (EXP-6, CU-12/35/39) y emergencia (CU-18).</summary>
[Collection(ColeccionApi.Nombre)]
public sealed class CasosDocumentosTests(ApiFixture api)
{
    private HttpClient Medico => api.Usuario("EXP_MEDICO", Datos.Medico);
    private HttpClient OtroMedico => api.Usuario("EXP_MEDICO", Datos.OtroMedico);
    private HttpClient Responsable => api.Usuario("EXP_RESPONSABLE", Datos.Responsable);
    private HttpClient Enfermera => api.Usuario("EXP_ENFERMERIA", Datos.Enfermera);

    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj<<>>endobj\ntrailer<<>>\n%%EOF");

    [Fact]
    public async Task Borrador_se_edita_firma_y_corrige_con_addendum()
    {
        var uuid = await Datos.AbrirPacienteAsync(api);

        var borrador = await Medico.PostAsync("/api/documentos-clinicos", ApiFixture.Cuerpo("documentoClinico", new
        {
            pacienteUuid = uuid,
            tipoDocumento = "HISTORIA_CLINICA",
            fechaHora = "2026-12-09T12:00:00",
            contenido = new { padecimientoActual = "Cefalea" }
        })).OkAsync(HttpStatusCode.Created);
        Assert.Equal("BORRADOR", borrador.Texto("estado"));
        var folio = borrador.Texto("folioDocumento");

        Assert.Equal(HttpStatusCode.Forbidden, (await OtroMedico.GetAsync($"/api/documentos-clinicos/{folio}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Enfermera.GetAsync($"/api/documentos-clinicos/{folio}")).StatusCode);
        Assert.Equal("NO_ES_AUTOR", await OtroMedico.PutAsync($"/api/documentos-clinicos/{folio}",
            ApiFixture.Cuerpo("documentoClinico", new { contenido = new { x = 1 } })).ErrorAsync(HttpStatusCode.Forbidden));

        await Medico.PutAsync($"/api/documentos-clinicos/{folio}", ApiFixture.Cuerpo("documentoClinico", new
        {
            fechaHora = "2026-12-09T12:30:00",
            contenido = new { padecimientoActual = "Cefalea tensional", signosVitales = new { pesoKg = 80, tallaCm = 175 } }
        })).OkAsync();

        Assert.Equal("NO_ES_AUTOR", await OtroMedico.PostAsync($"/api/documentos-clinicos/{folio}/firmar", null).ErrorAsync(HttpStatusCode.Forbidden));
        var firmado = await Medico.PostAsync($"/api/documentos-clinicos/{folio}/firmar", null).OkAsync();
        Assert.Equal("FIRMADO", firmado.Texto("estado"));
        Assert.Equal("ESTADO_INVALIDO", await Medico.PostAsync($"/api/documentos-clinicos/{folio}/firmar", null).ErrorAsync(HttpStatusCode.Conflict));
        Assert.Equal("ESTADO_INVALIDO", await Medico.PutAsync($"/api/documentos-clinicos/{folio}",
            ApiFixture.Cuerpo("documentoClinico", new { contenido = new { x = 1 } })).ErrorAsync(HttpStatusCode.Conflict));
        Assert.Equal(80, (await Medico.GetAsync($"/api/pacientes/{uuid}/resumen-clinico").OkAsync())["pesoKg"]!.GetValue<double>());

        // CU-26: solicita el autor, autoriza el Responsable, captura el autor.
        var rutaSolicitud = $"/api/documentos-clinicos/{folio}/addendum-solicitudes";
        Assert.Equal("NO_ES_AUTOR", await OtroMedico.PostAsync(rutaSolicitud, ApiFixture.Cuerpo("addendumSolicitud", new { motivo = "Error" }))
            .ErrorAsync(HttpStatusCode.Forbidden));
        var solicitud = await Medico.PostAsync(rutaSolicitud, ApiFixture.Cuerpo("addendumSolicitud", new { motivo = "Faltó alergia" }))
            .OkAsync(HttpStatusCode.Created);
        var id = solicitud.Texto("id");
        Assert.Equal("REGISTRO_DUPLICADO", await Medico.PostAsync(rutaSolicitud, ApiFixture.Cuerpo("addendumSolicitud", new { motivo = "Otra" }))
            .ErrorAsync(HttpStatusCode.Conflict));

        Assert.Contains((await Responsable.GetAsync("/api/addendum-solicitudes?estado=PENDIENTE").OkAsync()).AsArray(), s => s.Texto("id") == id);
        Assert.Contains((await Medico.GetAsync("/api/addendum-solicitudes").OkAsync()).AsArray(), s => s.Texto("id") == id);
        Assert.Equal("ESTADO_INVALIDO", await Medico.PostAsync($"/api/addendum-solicitudes/{id}/addendum",
            ApiFixture.Cuerpo("addendum", new { texto = "Antes de autorizar" })).ErrorAsync(HttpStatusCode.Conflict));
        await Responsable.PostAsync($"/api/addendum-solicitudes/{id}/autorizar", null).OkAsync();
        Assert.Equal("NO_ES_AUTOR", await OtroMedico.PostAsync($"/api/addendum-solicitudes/{id}/addendum",
            ApiFixture.Cuerpo("addendum", new { texto = "Intruso" })).ErrorAsync(HttpStatusCode.Forbidden));
        await Medico.PostAsync($"/api/addendum-solicitudes/{id}/addendum", ApiFixture.Cuerpo("addendum", new { texto = "Alergia a sulfas." }))
            .OkAsync(HttpStatusCode.Created);

        var documento = await Medico.GetAsync($"/api/documentos-clinicos/{folio}").OkAsync();
        Assert.Equal("Cefalea tensional", documento["contenido"].Texto("padecimientoActual"));
        Assert.Equal("Alergia a sulfas.", documento["addenda"]![0].Texto("texto"));

        var otra = await Medico.PostAsync(rutaSolicitud, ApiFixture.Cuerpo("addendumSolicitud", new { motivo = "Segunda" })).OkAsync(HttpStatusCode.Created);
        Assert.Equal("DATOS_INVALIDOS", await Responsable.PostAsync($"/api/addendum-solicitudes/{otra.Texto("id")}/rechazar",
            ApiFixture.Cuerpo("rechazo", new { })).ErrorAsync(HttpStatusCode.BadRequest));
        var rechazada = await Responsable.PostAsync($"/api/addendum-solicitudes/{otra.Texto("id")}/rechazar",
            ApiFixture.Cuerpo("rechazo", new { motivoRechazo = "No procede" })).OkAsync();
        Assert.Equal("RECHAZADA", rechazada.Texto("estado"));
        Assert.Equal("RECURSO_NO_ENCONTRADO", await Responsable.PostAsync("/api/addendum-solicitudes/000000000000000000000000/autorizar", null)
            .ErrorAsync(HttpStatusCode.NotFound));
    }

    [Fact]
    public async Task Adjuntos_de_imagenologia_y_trabajo_social()
    {
        var uuid = await Datos.AbrirPacienteAsync(api);
        var img = api.Servicio("IMG");
        object Adjunto(string? folioReferencia = null, string tipo = "RESULTADO_LABORATORIO", string? paciente = null, object? archivo = null, bool sinArchivo = false) => new
        {
            moduloOrigen = "IMG",
            folioReferencia = folioReferencia ?? Datos.Folio("IMG"),
            pacienteUuid = paciente ?? uuid,
            tipoDocumento = tipo,
            autorPersonalUuid = "c3d4e5f6-a7b8-4c9d-8e1f-2a3b4c5d6e7f",
            fechaDocumento = "2026-12-09",
            titulo = "Biometría hemática",
            folioOrden = "CE-ORD-1",
            referenciaImagenes = (string?)null,
            contenido = new { hemoglobina = 13.5, leucocitos = 7200 },
            archivo = sinArchivo ? null : archivo ?? new { nombre = "bh.pdf", tipoMime = "application/pdf", contenidoBase64 = Convert.ToBase64String(Pdf) }
        };
        var adjunto = Adjunto(Datos.Folio("IMG"));

        var creado = await img.PostAsync("/api/documentos-adjuntos", ApiFixture.Cuerpo("documentoAdjunto", adjunto)).OkAsync(HttpStatusCode.Created);
        Assert.Equal("REGISTRADO", creado.Texto("estado"));
        var folio = creado.Texto("folioDocumento");
        Assert.Equal(folio, (await img.PostAsync("/api/documentos-adjuntos", ApiFixture.Cuerpo("documentoAdjunto", adjunto)).OkAsync()).Texto("folioDocumento"));

        // Resultados de estudios: los ve cualquier módulo de atención; se leen completos con EXP-9.
        var lista = (await api.Servicio("CE").GetAsync($"/api/pacientes/{uuid}/documentos?tipoDocumento=RESULTADO_LABORATORIO").OkAsync()).AsArray();
        Assert.Equal(13.5, lista[0]!["contenido"]!["hemoglobina"]!.GetValue<double>());
        Assert.Empty((await api.Servicio("CE").GetAsync($"/api/pacientes/{uuid}/documentos?desde=2027-01-01").OkAsync()).AsArray());

        var descarga = await Medico.GetAsync($"/api/documentos-clinicos/{folio}/archivo");
        Assert.Equal(HttpStatusCode.OK, descarga.StatusCode);
        Assert.Equal("application/pdf", descarga.Content.Headers.ContentType!.MediaType);
        Assert.Equal(Pdf, await descarga.Content.ReadAsByteArrayAsync());

        var sinArchivo = await Datos.RegistrarNotaAsync(api, "CE", uuid).OkAsync(HttpStatusCode.Created);
        Assert.Equal("ARCHIVO_NO_ENCONTRADO", await Medico.GetAsync($"/api/documentos-clinicos/{sinArchivo.Texto("folioDocumento")}/archivo")
            .ErrorAsync(HttpStatusCode.NotFound));

        // Archivo que dice ser PDF pero no lo es → 400; IMG no puede mandar notas de Trabajo Social → 400.
        Assert.Equal(HttpStatusCode.BadRequest, (await img.PostAsync("/api/documentos-adjuntos", ApiFixture.Cuerpo("documentoAdjunto", Adjunto(archivo: new { nombre = "x.pdf", tipoMime = "application/pdf", contenidoBase64 = Convert.ToBase64String("hola"u8.ToArray()) })))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await img.PostAsync("/api/documentos-adjuntos", ApiFixture.Cuerpo("documentoAdjunto", Adjunto(tipo: "NOTA_TRABAJO_SOCIAL", sinArchivo: true)))).StatusCode);

        var ts = api.Servicio("TS");
        var nota = await ts.PostAsync("/api/documentos-adjuntos", ApiFixture.Cuerpo("documentoAdjunto", new
        {
            moduloOrigen = "TS",
            folioReferencia = Datos.Folio("TS"),
            pacienteUuid = uuid,
            tipoDocumento = "NOTA_TRABAJO_SOCIAL",
            autorPersonalUuid = Datos.Medico,
            fechaDocumento = "2026-12-09",
            titulo = "Estudio socioeconómico",
            contenido = new { nivel = "2" }
        })).OkAsync(HttpStatusCode.Created);
        Assert.Equal(HttpStatusCode.OK, (await ts.GetAsync($"/api/documentos-clinicos/{nota.Texto("folioDocumento")}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ts.GetAsync($"/api/documentos-clinicos/{folio}")).StatusCode);
        Assert.Equal("MODULO_NO_COINCIDE", await ts.PostAsync("/api/documentos-adjuntos", ApiFixture.Cuerpo("documentoAdjunto", Adjunto())).ErrorAsync(HttpStatusCode.Forbidden));
        Assert.Equal("PACIENTE_NO_ENCONTRADO", await img.PostAsync("/api/documentos-adjuntos", ApiFixture.Cuerpo("documentoAdjunto", Adjunto(paciente: "00000000-0000-4000-8000-000000000000"))).ErrorAsync(HttpStatusCode.NotFound));
    }

    [Fact]
    public async Task Acceso_de_emergencia_y_revision()
    {
        var uuid = await Datos.AbrirPacienteAsync(api);
        Assert.Equal("DATOS_INVALIDOS", await Medico.PostAsync("/api/accesos-emergencia", ApiFixture.Cuerpo("accesoEmergencia", new { pacienteUuid = uuid }))
            .ErrorAsync(HttpStatusCode.BadRequest));
        var acceso = await Medico.PostAsync("/api/accesos-emergencia", ApiFixture.Cuerpo("accesoEmergencia", new { pacienteUuid = uuid, motivo = "Paciente inconsciente" }))
            .OkAsync(HttpStatusCode.Created);
        Assert.True(acceso["vigente"]!.GetValue<bool>());

        var pendientes = (await Responsable.GetAsync("/api/accesos-emergencia?estado=PENDIENTE").OkAsync()).AsArray();
        Assert.Contains(pendientes, a => a.Texto("id") == acceso.Texto("id"));
        var revisado = await Responsable.PostAsync($"/api/accesos-emergencia/{acceso.Texto("id")}/revisar",
            ApiFixture.Cuerpo("revision", new { comentario = "Justificado" })).OkAsync();
        Assert.Equal("REVISADO", revisado.Texto("estadoRevision"));
        Assert.Equal("ESTADO_INVALIDO", await Responsable.PostAsync($"/api/accesos-emergencia/{acceso.Texto("id")}/revisar",
            ApiFixture.Cuerpo("revision", new { comentario = "Otra vez" })).ErrorAsync(HttpStatusCode.Conflict));
        Assert.Equal("SIN_PERMISO", await Medico.GetAsync("/api/accesos-emergencia").ErrorAsync(HttpStatusCode.Forbidden));
    }
}
