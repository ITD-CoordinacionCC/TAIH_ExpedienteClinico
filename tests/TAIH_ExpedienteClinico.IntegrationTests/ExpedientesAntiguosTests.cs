using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;
using TAIH_ExpedienteClinico.Domain.Entidades;
using TAIH_ExpedienteClinico.Infrastructure.Persistencia;
using TAIH_ExpedienteClinico.IntegrationTests.Infraestructura;

namespace TAIH_ExpedienteClinico.IntegrationTests;

/// <summary>CU-22 y CU-24 con expedientes sin actividad desde 2019; formato del cuerpo; endpoint de tokens fuera de desarrollo.</summary>
[Collection(ColeccionApi.Nombre)]
public sealed class ExpedientesAntiguosTests(ApiFixture api)
{
    private HttpClient Responsable => api.Usuario("EXP_RESPONSABLE", Datos.Responsable);

    /// <summary>Simula un expediente cuya última actividad fue hace años (escribe directo en el primario).</summary>
    private async Task<string> PacienteAntiguoAsync()
    {
        var uuid = await Datos.AbrirPacienteAsync(api, "Antiguo");
        var contexto = api.Fabrica.Services.GetRequiredService<MongoContexto>();
        await contexto.Escritura.GetCollection<Paciente>(NombresColecciones.Pacientes).UpdateOneAsync(
            p => p.PacienteUuid == uuid,
            Builders<Paciente>.Update.Set(p => p.UltimaActividad, new DateTime(2019, 3, 1, 12, 0, 0, DateTimeKind.Utc)));
        return uuid;
    }

    [Fact]
    public async Task Pasivo_vuelve_a_activo_con_una_nueva_atencion()
    {
        var uuid = await PacienteAntiguoAsync();

        var propuesta = (await Responsable.GetAsync("/api/expedientes/propuesta-pasivos").OkAsync()).AsArray();
        var candidato = Assert.Single(propuesta, p => p.Texto("pacienteUuid") == uuid);
        Assert.True(candidato!["diasSinActividad"]!.GetValue<int>() > 730);

        var clasificacion = await Responsable.PostAsync("/api/expedientes/clasificar",
            ApiFixture.Cuerpo("clasificacion", new { pacientesUuid = new[] { uuid, uuid } })).OkAsync();
        Assert.Equal(1, clasificacion["pasadosAPasivo"]!.GetValue<long>());
        Assert.Equal("PASIVO", (await api.Servicio("CE").GetAsync($"/api/pacientes/{uuid}").OkAsync()).Texto("estadoExpediente"));

        await Datos.RegistrarNotaAsync(api, "CE", uuid, tipoNota: "CONSULTA").OkAsync(HttpStatusCode.Created);
        Assert.Equal("ACTIVO", (await api.Servicio("CE").GetAsync($"/api/pacientes/{uuid}").OkAsync()).Texto("estadoExpediente"));
    }

    [Fact]
    public async Task Depuracion_genera_acta_y_deja_el_expediente_consultable_pero_no_editable()
    {
        var uuid = await PacienteAntiguoAsync();
        Assert.Contains((await Responsable.GetAsync("/api/depuraciones/candidatos").OkAsync()).AsArray(), p => p.Texto("pacienteUuid") == uuid);

        var acta = await Responsable.PostAsync("/api/depuraciones",
            ApiFixture.Cuerpo("depuracion", new { pacienteUuid = uuid, decision = "ARCHIVO_HISTORICO", procesoLegalAbierto = false })).OkAsync(HttpStatusCode.Created);
        Assert.StartsWith("EXP-DEP-", acta.Texto("folioActa"));
        Assert.Equal("2019-03-01", acta.Texto("ultimoActoMedico"));
        Assert.Equal("EN_DEPURACION", acta.Texto("estadoExpediente"));

        Assert.Equal("ESTADO_INVALIDO", await Responsable.PostAsync("/api/depuraciones",
            ApiFixture.Cuerpo("depuracion", new { pacienteUuid = uuid, decision = "BAJA" })).ErrorAsync(HttpStatusCode.Conflict));
        Assert.Equal("EXPEDIENTE_NO_EDITABLE", await Datos.RegistrarNotaAsync(api, "URG", uuid).ErrorAsync(HttpStatusCode.Conflict));
        Assert.Equal("EXPEDIENTE_NO_EDITABLE", await api.Usuario("EXP_REGISTRO", Datos.Registro).PutAsync($"/api/pacientes/{uuid}",
            ApiFixture.Cuerpo("paciente", new { nombre = "X", apellidoPaterno = "Y", fechaNacimiento = "1980-07-15", sexo = "F" })).ErrorAsync(HttpStatusCode.Conflict));
        Assert.Equal(HttpStatusCode.OK, (await api.Servicio("URG").GetAsync($"/api/pacientes/{uuid}/resumen-clinico")).StatusCode);
        Assert.Equal("PACIENTE_NO_ENCONTRADO", await Responsable.PostAsync("/api/depuraciones",
            ApiFixture.Cuerpo("depuracion", new { pacienteUuid = "00000000-0000-4000-8000-000000000000", decision = "BAJA" })).ErrorAsync(HttpStatusCode.NotFound));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"data\":{\"type\":\"paciente\"}}")]
    [InlineData("{\"data\":")]
    public async Task Cuerpo_sin_la_forma_del_contrato_da_400(string cuerpo)
    {
        var respuesta = await api.Servicio("CE").PostAsync("/api/pacientes", new StringContent(cuerpo, System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal("CUERPO_INVALIDO", await Task.FromResult(respuesta).ErrorAsync(HttpStatusCode.BadRequest));
    }
}
