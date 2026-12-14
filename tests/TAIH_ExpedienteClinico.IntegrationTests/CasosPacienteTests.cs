using System.Net;
using TAIH_ExpedienteClinico.IntegrationTests.Infraestructura;

namespace TAIH_ExpedienteClinico.IntegrationTests;

/// <summary>CU-01/02 desde Registro, CU-03, CU-04, CU-06, CU-21, alergias (CU-07) y padecimientos crónicos (CU-09).</summary>
[Collection(ColeccionApi.Nombre)]
public sealed class CasosPacienteTests(ApiFixture api)
{
    private HttpClient Registro => api.Usuario("EXP_REGISTRO", Datos.Registro);
    private HttpClient Medico => api.Usuario("EXP_MEDICO", Datos.Medico);

    private static object Alta(string curp, bool continuar = false) => new
    {
        nombre = "Rosa",
        apellidoPaterno = "Núñez",
        apellidoMaterno = "Ávila",
        curp,
        fechaNacimiento = "1992-02-29",
        sexo = "F",
        telefono = "6181231234",
        correo = "rosa@example.com",
        domicilio = new { calle = "Juárez", numero = "10", colonia = "Centro", municipio = "Durango", estado = "Durango", codigoPostal = "34000" },
        personaResponsable = new { nombre = "Luis Núñez", parentesco = "Hermano", telefono = "6189998877" },
        continuarSinValidar = continuar
    };

    [Fact]
    public async Task Registro_valida_derechohabiencia_antes_de_abrir()
    {
        Assert.Equal("DERECHOHABIENCIA_NO_VIGENTE",
            await Registro.PostAsync("/api/pacientes", ApiFixture.Cuerpo("paciente", Alta(Datos.Curp("VENC")))).ErrorAsync(HttpStatusCode.Conflict));
        Assert.Equal("DERECHOHABIENCIA_NO_VIGENTE",
            await Registro.PostAsync("/api/pacientes", ApiFixture.Cuerpo("paciente", Alta(Datos.Curp("NOEX")))).ErrorAsync(HttpStatusCode.Conflict));

        var caida = Datos.Curp("CAID");
        Assert.Equal("DERECHOHABIENCIA_NO_DISPONIBLE",
            await Registro.PostAsync("/api/pacientes", ApiFixture.Cuerpo("paciente", Alta(caida))).ErrorAsync(HttpStatusCode.Conflict));
        var pendiente = await Registro.PostAsync("/api/pacientes", ApiFixture.Cuerpo("paciente", Alta(caida, continuar: true))).OkAsync(HttpStatusCode.Created);
        Assert.False(pendiente["derechohabienciaValidada"]!.GetValue<bool>());

        var curp = Datos.Curp();
        var abierto = await Registro.PostAsync("/api/pacientes", ApiFixture.Cuerpo("paciente", Alta(curp))).OkAsync(HttpStatusCode.Created);
        Assert.True(abierto["derechohabienciaValidada"]!.GetValue<bool>());
        Assert.Equal("EXPEDIENTE_DUPLICADO",
            await Registro.PostAsync("/api/pacientes", ApiFixture.Cuerpo("paciente", Alta(curp))).ErrorAsync(HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task Registro_busca_edita_y_ve_ficha_completa_con_historial()
    {
        var curp = Datos.Curp();
        var abierto = await Registro.PostAsync("/api/pacientes", ApiFixture.Cuerpo("paciente", Alta(curp))).OkAsync(HttpStatusCode.Created);
        var uuid = abierto.Texto("pacienteUuid");
        var numero = abierto.Texto("numeroExpediente");

        var porNombre = await Registro.GetAsync("/api/pacientes?nombre=nunez avi").OkAsync();
        Assert.Contains(porNombre.AsArray(), p => p.Texto("pacienteUuid") == uuid);
        Assert.Single((await Registro.GetAsync($"/api/pacientes?numeroExpediente={numero}").OkAsync()).AsArray());
        Assert.Single((await Registro.GetAsync($"/api/pacientes?curp={curp}").OkAsync()).AsArray());
        await Registro.GetAsync("/api/pacientes?nombre=ab").ErrorAsync(HttpStatusCode.BadRequest);

        var editado = await Registro.PutAsync($"/api/pacientes/{uuid}", ApiFixture.Cuerpo("paciente", new
        {
            nombre = "Rosa María",
            apellidoPaterno = "Núñez",
            apellidoMaterno = "Ávila",
            fechaNacimiento = "1992-02-29",
            sexo = "F",
            grupoSanguineo = "O",
            rh = "POSITIVO",
            contacto = new { telefono = "6180001111", correo = "rosa.maria@example.com" },
            domicilio = new { calle = "Hidalgo", numero = "5", colonia = "Centro", municipio = "Durango", estado = "Durango", codigoPostal = "34000" }
        })).OkAsync();
        Assert.Equal("Rosa María", editado.Texto("nombre"));

        var ficha = await Registro.GetAsync($"/api/pacientes/{uuid}").OkAsync();
        Assert.Equal("Hidalgo", ficha["domicilio"].Texto("calle"));
        Assert.NotEmpty(ficha["historialCambios"]!.AsArray());

        Assert.Equal("SIN_PERMISO", await Registro.GetAsync($"/api/pacientes/{uuid}/resumen-clinico").ErrorAsync(HttpStatusCode.Forbidden));
        Assert.Equal("PACIENTE_NO_ENCONTRADO", await Registro.PutAsync("/api/pacientes/00000000-0000-4000-8000-000000000000",
            ApiFixture.Cuerpo("paciente", new { nombre = "X", apellidoPaterno = "Y", fechaNacimiento = "1990-01-01", sexo = "M" })).ErrorAsync(HttpStatusCode.NotFound));
    }

    [Fact]
    public async Task Medico_ve_historial_de_atenciones_con_diagnostico_principal()
    {
        var uuid = await Datos.AbrirPacienteAsync(api);
        await Datos.RegistrarNotaAsync(api, "CE", uuid, tipoNota: "CONSULTA", fechaHora: "2026-12-01T09:00:00", contenido: new
        {
            diagnosticos = new[] { new { codigoCie10 = "E11.9", descripcion = "Diabetes", tipo = "PRINCIPAL", certeza = "DEFINITIVO" } }
        }).OkAsync(HttpStatusCode.Created);
        await Datos.RegistrarNotaAsync(api, "HOS", uuid, "NOTA_ENFERMERIA", null, fechaHora: "2026-12-02T09:00:00",
            contenido: new { signosVitales = new { pesoKg = 60.2, tallaCm = 158, temperatura = 36.5 } }).OkAsync(HttpStatusCode.Created);

        // Mismo diagnóstico en una nota posterior: se actualiza el vigente, no se duplica.
        await Datos.RegistrarNotaAsync(api, "CE", uuid, tipoNota: "EVOLUCION", fechaHora: "2026-11-01T09:00:00", contenido: new
        {
            diagnosticos = new[] { new { codigoCie10 = "e11.9", descripcion = "Diabetes", tipo = "PRINCIPAL", certeza = "DEFINITIVO" } }
        }).OkAsync(HttpStatusCode.Created);
        Assert.Single((await Medico.GetAsync($"/api/pacientes/{uuid}/resumen-clinico").OkAsync())["diagnosticosVigentes"]!.AsArray());

        var historial = (await Medico.GetAsync($"/api/pacientes/{uuid}/historial-atenciones").OkAsync()).AsArray();
        Assert.Equal(3, historial.Count);
        Assert.Equal("HOS", historial[0].Texto("servicio"));
        Assert.Equal("E11.9", historial[1]!["diagnosticoPrincipal"].Texto("codigoCie10"));
        Assert.NotNull(historial[1]!["medicoNombre"]);

        var historialRegistro = (await Registro.GetAsync($"/api/pacientes/{uuid}/historial-atenciones").OkAsync()).AsArray();
        Assert.Null(historialRegistro[1]!["diagnosticoPrincipal"]);

        var resumen = await Medico.GetAsync($"/api/pacientes/{uuid}/resumen-clinico").OkAsync();
        Assert.Equal(60.2, resumen["pesoKg"]!.GetValue<double>());
    }

    [Fact]
    public async Task Alergias_y_padecimientos_cronicos()
    {
        var uuid = await Datos.AbrirPacienteAsync(api);
        var ruta = $"/api/pacientes/{uuid}/alergias";

        var alergia = await Medico.PostAsync(ruta, ApiFixture.Cuerpo("alergia", new { sustancia = "Penicilina", reaccion = "Urticaria", gravedad = "GRAVE" }))
            .OkAsync(HttpStatusCode.Created);
        var id = alergia.Texto("id");
        Assert.Equal("REGISTRO_DUPLICADO", await Medico.PostAsync(ruta, ApiFixture.Cuerpo("alergia", new { sustancia = "PENICILÍNA", gravedad = "LEVE" }))
            .ErrorAsync(HttpStatusCode.Conflict));
        Assert.Equal("VALOR_FUERA_DE_CATALOGO", await Medico.PostAsync(ruta, ApiFixture.Cuerpo("alergia", new { sustancia = "Polen", gravedad = "SEVERA" }))
            .ErrorAsync(HttpStatusCode.BadRequest));

        Assert.Single((await Medico.GetAsync(ruta).OkAsync()).AsArray());
        var inactiva = await Medico.PatchAsync($"{ruta}/{id}", ApiFixture.Cuerpo("alergia", new { activa = false })).OkAsync();
        Assert.False(inactiva["activa"]!.GetValue<bool>());
        Assert.Empty((await Medico.GetAsync($"/api/pacientes/{uuid}/resumen-clinico").OkAsync())["alergias"]!.AsArray());

        var reactivada = await Medico.PostAsync(ruta, ApiFixture.Cuerpo("alergia", new { sustancia = "penicilina", gravedad = "MODERADA" })).OkAsync();
        Assert.True(reactivada["activa"]!.GetValue<bool>());
        Assert.Equal("RECURSO_NO_ENCONTRADO", await Medico.PatchAsync($"{ruta}/000000000000000000000000",
            ApiFixture.Cuerpo("alergia", new { activa = false })).ErrorAsync(HttpStatusCode.NotFound));

        var cronicos = $"/api/pacientes/{uuid}/padecimientos-cronicos";
        var conCodigo = await Medico.PostAsync(cronicos, ApiFixture.Cuerpo("padecimientoCronico", new { codigoCie10 = "E11" })).OkAsync(HttpStatusCode.Created);
        Assert.False(conCodigo["enRevision"]!.GetValue<bool>());
        var libre = await Medico.PostAsync(cronicos, ApiFixture.Cuerpo("padecimientoCronico", new { descripcion = "Fibromialgia" })).OkAsync(HttpStatusCode.Created);
        Assert.True(libre["enRevision"]!.GetValue<bool>());
        var resumen = await Medico.GetAsync($"/api/pacientes/{uuid}/resumen-clinico").OkAsync();
        Assert.Equal(2, resumen["padecimientosCronicos"]!.AsArray().Count);

        var cie = (await Medico.GetAsync("/api/catalogos/cie10?q=diabetes").OkAsync()).AsArray();
        Assert.NotEmpty(cie);
        Assert.Equal("DATOS_INVALIDOS", await Medico.GetAsync("/api/catalogos/cie10?q=a").ErrorAsync(HttpStatusCode.BadRequest));
    }

    /// <summary>/health no pide token. Expediente ya no emite tokens (14.1: Seguridad es el único emisor).</summary>
    [Fact]
    public async Task Salud_sin_token_y_sin_emisor_de_tokens_propio()
    {
        var anonimo = api.SinToken();
        Assert.Equal(HttpStatusCode.OK, (await anonimo.GetAsync("/health")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await anonimo.PostAsync("/api/dev/tokens", ApiFixture.Cuerpo("token", new { rol = "EXP_MEDICO", modulo = "EXP" }))).StatusCode);
    }
}
