using System.Net;
using System.Text.Json.Nodes;
using TAIH_ExpedienteClinico.IntegrationTests.Infraestructura;

namespace TAIH_ExpedienteClinico.IntegrationTests;

/// <summary>
/// Cambios del 10 de diciembre (CLAUDE.md 13 y 15): pacientes no identificados, tipos de documento nuevos,
/// resultados de Imagenología, fecha de toma de signos y diagnósticos de cualquier documento clínico.
/// </summary>
[Collection(ColeccionApi.Nombre)]
public sealed class CambiosDiciembreTests(ApiFixture api)
{
    private HttpClient Registro => api.Usuario("EXP_REGISTRO", Datos.Registro);
    private HttpClient Medico => api.Usuario("EXP_MEDICO", Datos.Medico);

    private async Task<JsonNode> AbrirNoIdentificadoAsync(string folio) =>
        await api.Servicio("URG").PostAsync("/api/pacientes", ApiFixture.Cuerpo("paciente", new
        {
            moduloOrigen = "URG",
            folioReferencia = folio,
            identificado = false,
            sexo = (string?)null,
            edadAproximadaAnios = 40,
            descripcion = "Masculino aprox. 40 años, ingresa por ambulancia, sin identificación"
        })).OkAsync(HttpStatusCode.Created);

    private static object Identidad(string curp) => new
    {
        nombre = "Juan",
        apellidoPaterno = "Pérez",
        apellidoMaterno = "Soto",
        curp,
        fechaNacimiento = "1986-03-04",
        sexo = "M"
    };

    [Fact]
    public async Task Paciente_no_identificado_se_abre_recibe_atencion_y_despues_se_identifica()
    {
        var folio = "URG-20261210-" + Random.Shared.Next(10_000_000, 99_999_999);
        var abierto = await AbrirNoIdentificadoAsync(folio);
        var uuid = abierto.Texto("pacienteUuid");
        Assert.True(abierto["identidadProvisional"]!.GetValue<bool>());
        Assert.False(abierto["derechohabienciaValidada"]!.GetValue<bool>());

        // Idempotencia por moduloOrigen + folioReferencia también sin identidad.
        var repetido = await api.Servicio("URG").PostAsync("/api/pacientes", ApiFixture.Cuerpo("paciente", new
        {
            moduloOrigen = "URG", folioReferencia = folio, identificado = false
        })).OkAsync();
        Assert.Equal(uuid, repetido.Texto("pacienteUuid"));

        var ficha = await api.Servicio("CE").GetAsync($"/api/pacientes/{uuid}").OkAsync();
        Assert.Equal("NO IDENTIFICADO", ficha.Texto("nombre"));
        Assert.Equal(folio, ficha.Texto("apellidoPaterno"));
        Assert.Null(ficha["curp"]);

        // Recibe documentos y resumen como cualquier paciente; la edad es la aproximada.
        await Datos.RegistrarNotaAsync(api, "URG", uuid, tipoNota: "CONSULTA").OkAsync(HttpStatusCode.Created);
        var resumen = await api.Servicio("URG").GetAsync($"/api/pacientes/{uuid}/resumen-clinico").OkAsync();
        Assert.Equal(40, resumen["edadAnios"]!.GetValue<int>());
        Assert.True(resumen["edadAproximada"]!.GetValue<bool>());
        Assert.Null(resumen["fechaNacimiento"]);

        // CU-04 no aplica a un provisional: primero se completa la identidad.
        Assert.Equal("ESTADO_INVALIDO", await Registro.PutAsync($"/api/pacientes/{uuid}", ApiFixture.Cuerpo("paciente", new
        {
            nombre = "Juan", apellidoPaterno = "Pérez", fechaNacimiento = "1986-03-04", sexo = "M"
        })).ErrorAsync(HttpStatusCode.Conflict));

        // La CURP de otro expediente → 409 con el pacienteUuid existente (fusionar no está diseñado).
        var existente = await Datos.AbrirPacienteAsync(api);
        var curpExistente = (await Registro.GetAsync($"/api/pacientes/{existente}").OkAsync()).Texto("curp");
        var duplicado = await Registro.PutAsync($"/api/pacientes/{uuid}/identidad", ApiFixture.Cuerpo("paciente", Identidad(curpExistente)));
        Assert.Equal(HttpStatusCode.Conflict, duplicado.StatusCode);
        var error = (await ApiFixture.LeerAsync(duplicado))["errors"]![0]!;
        Assert.Equal("EXPEDIENTE_DUPLICADO", error.Texto("code"));
        Assert.Contains(existente, error.Texto("detail"));

        Assert.Equal(HttpStatusCode.Forbidden,
            (await Medico.PutAsync($"/api/pacientes/{uuid}/identidad", ApiFixture.Cuerpo("paciente", Identidad(Datos.Curp())))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await Registro.PutAsync($"/api/pacientes/{uuid}/identidad", ApiFixture.Cuerpo("paciente", new { nombre = "Juan" }))).StatusCode);

        var curp = Datos.Curp();
        var identificado = await Registro.PutAsync($"/api/pacientes/{uuid}/identidad", ApiFixture.Cuerpo("paciente", Identidad(curp))).OkAsync();
        Assert.False(identificado["identidadProvisional"]!.GetValue<bool>());
        Assert.Equal(curp, identificado.Texto("curp"));
        var historial = identificado["historialCambios"]!.AsArray().Select(c => c.Texto("campo")).ToList();
        Assert.Contains("curp", historial);
        Assert.Contains("identidadProvisional", historial);

        var encontrado = await api.Servicio("CE").GetAsync($"/api/pacientes?curp={curp}").OkAsync();
        Assert.Equal(uuid, encontrado[0].Texto("pacienteUuid"));

        // Ya identificado: otra vez /identidad → 409; las correcciones van por CU-04.
        Assert.Equal("ESTADO_INVALIDO", await Registro.PutAsync($"/api/pacientes/{uuid}/identidad",
            ApiFixture.Cuerpo("paciente", Identidad(Datos.Curp()))).ErrorAsync(HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task Varios_no_identificados_conviven_con_curp_nula_y_se_validan_sus_datos()
    {
        await AbrirNoIdentificadoAsync("URG-20261210-" + Random.Shared.Next(10_000_000, 99_999_999));
        await AbrirNoIdentificadoAsync("URG-20261210-" + Random.Shared.Next(10_000_000, 99_999_999));

        Assert.Equal(HttpStatusCode.BadRequest, (await api.Servicio("URG").PostAsync("/api/pacientes", ApiFixture.Cuerpo("paciente", new
        {
            moduloOrigen = "URG", folioReferencia = "URG-X-1", identificado = false, sexo = "H", edadAproximadaAnios = 200
        }))).StatusCode);

        // Identificado (o sin el campo) sigue exigiendo la identidad completa.
        Assert.Equal(HttpStatusCode.BadRequest, (await api.Servicio("URG").PostAsync("/api/pacientes", ApiFixture.Cuerpo("paciente", new
        {
            moduloOrigen = "URG", folioReferencia = "URG-X-2", identificado = true, nombre = "Ana"
        }))).StatusCode);
    }

    [Fact]
    public async Task Tipos_nuevos_de_Piso_y_Urgencias_con_fecha_de_toma_y_diagnosticos()
    {
        var uuid = await Datos.AbrirPacienteAsync(api);

        var resumenEstancia = await Datos.RegistrarNotaAsync(api, "HOS", uuid, "RESUMEN_ESTANCIA", null, new
        {
            fechaIngreso = "2026-12-01", fechaEgreso = "2026-12-05",
            signosVitales = new { pesoKg = 68.4, tallaCm = 171, fechaToma = "2026-12-04T07:30:00", presionSistolica = 118, saturacionO2 = 97 },
            diagnosticos = new[] { new { codigoCie10 = "K35.8", descripcion = "Apendicitis aguda", tipo = "PRINCIPAL", certeza = "DEFINITIVO" } }
        }, "2026-12-05T12:00:00").OkAsync(HttpStatusCode.Created);
        Assert.Equal("FIRMADO", resumenEstancia.Texto("estado"));

        var reporte = await Datos.RegistrarNotaAsync(api, "URG", uuid, "REPORTE_ATENCION_URGENCIAS", null, new
        {
            prioridadTriage = "AMARILLO",
            diagnosticos = "Diagnósticos finales: dolor abdominal resuelto" // texto libre: se guarda, no se materializa
        }, "2026-12-06T09:00:00").OkAsync(HttpStatusCode.Created);
        Assert.Equal("FIRMADO", reporte.Texto("estado"));

        // tipoNota solo con NOTA_MEDICA.
        Assert.Equal(HttpStatusCode.BadRequest,
            (await Datos.RegistrarNotaAsync(api, "HOS", uuid, "RESUMEN_ESTANCIA", "EVOLUCION")).StatusCode);

        var resumen = await Medico.GetAsync($"/api/pacientes/{uuid}/resumen-clinico").OkAsync();
        Assert.Equal(68.4, resumen["pesoKg"]!.GetValue<double>());
        Assert.Equal("2026-12-04T07:30:00", resumen.Texto("fechaMedicionPeso")); // fechaToma, no la fecha del documento
        Assert.Contains(resumen["diagnosticosVigentes"]!.AsArray(), d => d.Texto("codigoCie10") == "K35.8");

        var documentos = await Medico.GetAsync($"/api/pacientes/{uuid}/documentos?tipoDocumento=REPORTE_ATENCION_URGENCIAS").OkAsync();
        Assert.Equal("AMARILLO", documentos[0]!["contenido"].Texto("prioridadTriage"));
    }

    [Fact]
    public async Task Diagnosticos_se_listan_y_solo_el_medico_los_marca_no_vigentes_o_cronicos()
    {
        var uuid = await Datos.AbrirPacienteAsync(api);
        await Datos.RegistrarNotaAsync(api, "QX", uuid, "NOTA_POSTOPERATORIA", null, new
        {
            diagnosticos = new[] { new { codigoCie10 = "K35.8", descripcion = "Apendicitis aguda", tipo = "PRINCIPAL", certeza = "PRESUNTIVO" } }
        }).OkAsync(HttpStatusCode.Created);
        // El mismo diagnóstico en otra nota no se duplica.
        await Datos.RegistrarNotaAsync(api, "CE", uuid, "NOTA_MEDICA", "CONSULTA", new
        {
            diagnosticos = new[] { new { codigoCie10 = "K35.8", descripcion = "Apendicitis", tipo = "PRINCIPAL", certeza = "DEFINITIVO" } }
        }, "2026-12-09T10:00:00").OkAsync(HttpStatusCode.Created);

        var lista = (await Medico.GetAsync($"/api/pacientes/{uuid}/diagnosticos").OkAsync()).AsArray();
        var diagnostico = Assert.Single(lista);
        Assert.Equal("2026-12-09", diagnostico.Texto("fecha"));
        var id = diagnostico.Texto("id");

        Assert.Equal(HttpStatusCode.Forbidden, (await Registro.GetAsync($"/api/pacientes/{uuid}/diagnosticos")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await api.Usuario("EXP_RESPONSABLE", Datos.Responsable)
            .PatchAsync($"/api/pacientes/{uuid}/diagnosticos/{id}", ApiFixture.Cuerpo("diagnostico", new { vigente = false }))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Medico
            .PatchAsync($"/api/pacientes/{uuid}/diagnosticos/{id}", ApiFixture.Cuerpo("diagnostico", new { }))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Medico.PatchAsync($"/api/pacientes/{uuid}/diagnosticos/{"0123456789abcdef01234567"}",
            ApiFixture.Cuerpo("diagnostico", new { vigente = false }))).StatusCode);

        var cronico = await Medico.PatchAsync($"/api/pacientes/{uuid}/diagnosticos/{id}",
            ApiFixture.Cuerpo("diagnostico", new { vigente = false, cronico = true })).OkAsync();
        Assert.False(cronico["vigente"]!.GetValue<bool>());
        Assert.True(cronico["cronico"]!.GetValue<bool>());

        var resumen = await Medico.GetAsync($"/api/pacientes/{uuid}/resumen-clinico").OkAsync();
        Assert.Empty(resumen["diagnosticosVigentes"]!.AsArray());
        Assert.Contains(resumen["padecimientosCronicos"]!.AsArray(), d => d.Texto("codigoCie10") == "K35.8");

        // Una nota nueva con el mismo diagnóstico conserva "vigente = false" (solo el médico lo cambia).
        await Datos.RegistrarNotaAsync(api, "CE", uuid, "NOTA_MEDICA", "EVOLUCION", new
        {
            diagnosticos = new[] { new { codigoCie10 = "K35.8", descripcion = "Apendicitis" } }
        }, "2026-12-10T08:00:00").OkAsync(HttpStatusCode.Created);
        Assert.Empty((await Medico.GetAsync($"/api/pacientes/{uuid}/resumen-clinico").OkAsync())["diagnosticosVigentes"]!.AsArray());
    }

    private Task<HttpResponseMessage> ResultadoImagenologiaAsync(string uuid, string folio, string estado, object? referenciaImagenes) =>
        api.Servicio("IMG").PostAsync("/api/documentos-adjuntos", ApiFixture.Cuerpo("documentoAdjunto", new
        {
            moduloOrigen = "IMG",
            folioReferencia = folio,
            pacienteUuid = uuid,
            tipoDocumento = "RESULTADO_IMAGENOLOGIA",
            autorPersonalUuid = "c3d4e5f6-a7b8-4c9d-8e1f-2a3b4c5d6e7f",
            fechaDocumento = "2026-12-09",
            titulo = "Radiografía de tórax PA",
            folioOrden = folio,
            referenciaImagenes,
            contenido = new
            {
                estudio = "Radiografía de tórax PA",
                estado,
                informe = new { hallazgos = "Sin alteraciones", impresion = "Normal", firmadoEn = "2026-12-09T13:00:00" }
            },
            archivo = (object?)null
        }));

    [Fact]
    public async Task Imagenologia_solo_manda_resultados_informados_y_la_referencia_puede_ser_objeto()
    {
        var uuid = await Datos.AbrirPacienteAsync(api);
        var folio = "IMG-2026-" + Random.Shared.Next(100_000, 999_999);
        var referencia = new { pacs = "PACS-DGO", studyInstanceUid = "1.2.840.113619.2.55.3", visor = "http://pacs.local/visor/123" };

        Assert.Equal("RESULTADO_NO_INFORMADO",
            await ResultadoImagenologiaAsync(uuid, folio, "EN_PROCESO", referencia).ErrorAsync(HttpStatusCode.BadRequest));
        Assert.Equal("REFERENCIA_IMAGENES_INVALIDA",
            await ResultadoImagenologiaAsync(uuid, folio, "INFORMADA", 123).ErrorAsync(HttpStatusCode.BadRequest));

        await ResultadoImagenologiaAsync(uuid, folio, "INFORMADA", referencia).OkAsync(HttpStatusCode.Created);
        // La corrección es otro documento con otro folioReferencia; el original no cambia.
        await ResultadoImagenologiaAsync(uuid, folio + "-R1", "INFORMADA", "http://pacs.local/visor/123-r1").OkAsync(HttpStatusCode.Created);

        var documentos = (await api.Servicio("CE").GetAsync($"/api/pacientes/{uuid}/documentos?tipoDocumento=RESULTADO_IMAGENOLOGIA")
            .OkAsync()).AsArray();
        Assert.Equal(2, documentos.Count);
        var comoObjeto = documentos.Single(d => d!["referenciaImagenes"] is JsonObject)!;
        Assert.Equal("PACS-DGO", comoObjeto["referenciaImagenes"].Texto("pacs"));
        Assert.Contains(documentos, d => d!["referenciaImagenes"]?.GetValue<string>() == "http://pacs.local/visor/123-r1");
    }
}
