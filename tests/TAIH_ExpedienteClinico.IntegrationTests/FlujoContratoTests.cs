using System.Net;
using TAIH_ExpedienteClinico.IntegrationTests.Infraestructura;

namespace TAIH_ExpedienteClinico.IntegrationTests;

/// <summary>Flujo del contrato entre módulos: EXP-3 → EXP-5 → EXP-4 → EXP-9 → EXP-7, idempotencia y errores.</summary>
[Collection(ColeccionApi.Nombre)]
public sealed class FlujoContratoTests(ApiFixture api)
{
    private static string Curp(string sexo = "M") =>
        $"PRUE{Random.Shared.Next(100000, 999999)}{sexo}DGXYZ{(char)('A' + Random.Shared.Next(26))}{Random.Shared.Next(10)}";

    [Fact]
    public async Task Flujo_completo_de_consulta_externa()
    {
        var ce = api.Servicio("CE");
        var folio = "CE-" + Guid.NewGuid().ToString("N")[..10];

        // EXP-3: abrir expediente
        var abrir = await ce.PostAsync("/api/pacientes", ApiFixture.Cuerpo("paciente", new
        {
            moduloOrigen = "CE",
            folioReferencia = folio,
            nombre = "Ana",
            apellidoPaterno = "Pérez",
            apellidoMaterno = "Gómez",
            curp = Curp(),
            fechaNacimiento = "1985-05-20",
            sexo = "F",
            grupoSanguineo = (string?)null,
            rh = (string?)null,
            telefono = "6181112233"
        }));
        Assert.Equal(HttpStatusCode.Created, abrir.StatusCode);
        var expediente = (await ApiFixture.LeerAsync(abrir))["data"]!["attributes"]!;
        var uuid = expediente["pacienteUuid"]!.GetValue<string>();
        Assert.Equal("ACTIVO", expediente["estadoExpediente"]!.GetValue<string>());
        Assert.False(expediente["derechohabienciaValidada"]!.GetValue<bool>());

        // EXP-5: nota de consulta con signos vitales y diagnósticos
        var folioNota = "CE-NOTA-" + Guid.NewGuid().ToString("N")[..8];
        var nota = new
        {
            moduloOrigen = "CE",
            folioReferencia = folioNota,
            pacienteUuid = uuid,
            tipoDocumento = "NOTA_MEDICA",
            tipoNota = "CONSULTA",
            autorPersonalUuid = ApiFixture.MedicoDemo,
            fechaHora = "2026-12-10T09:00:00",
            contenido = new
            {
                motivoConsulta = "Dolor abdominal",
                signosVitales = new { pesoKg = 70.5, tallaCm = 160, frecuenciaCardiaca = 80, tensionArterial = "120/80" },
                diagnosticos = new object[]
                {
                    new { codigoCie10 = "K35.8", descripcion = "Apendicitis aguda", tipo = "PRINCIPAL", certeza = "PRESUNTIVO" },
                    new { codigoCie10 = "ZZZ.9", descripcion = "Texto libre", tipo = "SECUNDARIO", certeza = "PRESUNTIVO" }
                },
                receta = new { medicamentos = new[] { "Paracetamol" } }
            }
        };
        var registrar = await ce.PostAsync("/api/documentos-clinicos", ApiFixture.Cuerpo("documentoClinico", nota));
        Assert.Equal(HttpStatusCode.Created, registrar.StatusCode);
        var documento = (await ApiFixture.LeerAsync(registrar))["data"]!["attributes"]!;
        var folioDocumento = documento["folioDocumento"]!.GetValue<string>();
        Assert.Equal("FIRMADO", documento["estado"]!.GetValue<string>());
        Assert.StartsWith("EXP-", folioDocumento);

        // Idempotencia: el mismo POST devuelve 200 con el mismo folio
        var repetido = await ce.PostAsync("/api/documentos-clinicos", ApiFixture.Cuerpo("documentoClinico", nota));
        Assert.Equal(HttpStatusCode.OK, repetido.StatusCode);
        Assert.Equal(folioDocumento, (await ApiFixture.LeerAsync(repetido))["data"]!["attributes"]!["folioDocumento"]!.GetValue<string>());

        // EXP-4: resumen con peso, talla y diagnósticos (se lee de la réplica)
        var resumen = (await ApiFixture.LeerAsync(await ce.GetAsync($"/api/pacientes/{uuid}/resumen-clinico")))["data"]!["attributes"]!;
        Assert.Equal(70.5, resumen["pesoKg"]!.GetValue<double>());
        Assert.Equal("2026-12-10T09:00:00", resumen["fechaMedicionPeso"]!.GetValue<string>());
        var vigentes = resumen["diagnosticosVigentes"]!.AsArray();
        Assert.Equal(2, vigentes.Count);
        Assert.Contains(vigentes, d => d!["codigoCie10"]?.GetValue<string>() == "K35.8");
        Assert.Equal("CE", resumen["ultimaAtencion"]!["moduloOrigen"]!.GetValue<string>());

        // EXP-9 y EXP-7: CE ve su propia nota completa
        var lista = (await ApiFixture.LeerAsync(await ce.GetAsync($"/api/pacientes/{uuid}/documentos")))["data"]!["attributes"]!.AsArray();
        Assert.Single(lista);
        var completo = (await ApiFixture.LeerAsync(await ce.GetAsync($"/api/documentos-clinicos/{folioDocumento}")))["data"]!["attributes"]!;
        Assert.Equal("Paracetamol", completo["contenido"]!["receta"]!["medicamentos"]![0]!.GetValue<string>());

        // Visibilidad: Farmacia no ve la nota médica de CE (403) ni la recibe en EXP-9
        var farmacia = api.Servicio("FAR");
        Assert.Equal(HttpStatusCode.Forbidden, (await farmacia.GetAsync($"/api/documentos-clinicos/{folioDocumento}")).StatusCode);
        var listaFarmacia = (await ApiFixture.LeerAsync(await farmacia.GetAsync($"/api/pacientes/{uuid}/documentos")))["data"]!["attributes"]!.AsArray();
        Assert.Empty(listaFarmacia);
    }

    [Fact]
    public async Task Abrir_expediente_repetido_es_idempotente_y_curp_duplicada_da_409()
    {
        var urg = api.Servicio("URG");
        var curp = Curp("H");
        var cuerpo = new { moduloOrigen = "URG", folioReferencia = "URG-" + Guid.NewGuid().ToString("N")[..8], nombre = "Luis", apellidoPaterno = "Soto", curp, fechaNacimiento = "1970-01-01", sexo = "M" };

        var primero = await urg.PostAsync("/api/pacientes", ApiFixture.Cuerpo("paciente", cuerpo));
        var segundo = await urg.PostAsync("/api/pacientes", ApiFixture.Cuerpo("paciente", cuerpo));
        var otraPeticion = await urg.PostAsync("/api/pacientes", ApiFixture.Cuerpo("paciente", cuerpo with { }));

        Assert.Equal(HttpStatusCode.Created, primero.StatusCode);
        Assert.Equal(HttpStatusCode.OK, segundo.StatusCode);

        var duplicada = await urg.PostAsync("/api/pacientes", ApiFixture.Cuerpo("paciente", new
        {
            moduloOrigen = "URG", folioReferencia = "URG-" + Guid.NewGuid().ToString("N")[..8], nombre = "Luis", apellidoPaterno = "Soto",
            curp, fechaNacimiento = "1970-01-01", sexo = "M"
        }));
        Assert.Equal(HttpStatusCode.Conflict, duplicada.StatusCode);
        Assert.Equal("EXPEDIENTE_DUPLICADO", (await ApiFixture.LeerAsync(duplicada))["errors"]![0]!["code"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.OK, otraPeticion.StatusCode);
    }

    [Fact]
    public async Task Errores_en_formato_del_contrato()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.SinToken().GetAsync("/api/pacientes?curp=X")).StatusCode);

        var ts = api.Servicio("TS");
        var resumen = await ts.GetAsync($"/api/pacientes/{ApiFixture.PacienteDemo}/resumen-clinico");
        Assert.Equal(HttpStatusCode.Forbidden, resumen.StatusCode);

        var sinFiltro = await ts.GetAsync("/api/pacientes");
        Assert.Equal(HttpStatusCode.BadRequest, sinFiltro.StatusCode);
        Assert.Equal("FILTRO_REQUERIDO", (await ApiFixture.LeerAsync(sinFiltro))["errors"]![0]!["code"]!.GetValue<string>());

        var noExiste = await ts.GetAsync("/api/pacientes/00000000-0000-4000-8000-000000000000");
        Assert.Equal(HttpStatusCode.NotFound, noExiste.StatusCode);
        Assert.Equal("PACIENTE_NO_ENCONTRADO", (await ApiFixture.LeerAsync(noExiste))["errors"]![0]!["code"]!.GetValue<string>());

        var ficha = (await ApiFixture.LeerAsync(await ts.GetAsync($"/api/pacientes/{ApiFixture.PacienteDemo}")))["data"]!["attributes"]!;
        Assert.Equal("6181234567", ficha["contacto"]!["telefono"]!.GetValue<string>());

        var fichaCe = (await ApiFixture.LeerAsync(await api.Servicio("CE").GetAsync($"/api/pacientes/{ApiFixture.PacienteDemo}")))["data"]!["attributes"]!;
        Assert.Null(fichaCe["contacto"]);
        Assert.Null(fichaCe["domicilio"]);
    }
}
