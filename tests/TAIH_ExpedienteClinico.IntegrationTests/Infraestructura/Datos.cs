using System.Net;
using System.Text.Json.Nodes;

namespace TAIH_ExpedienteClinico.IntegrationTests.Infraestructura;

/// <summary>Datos y atajos compartidos por las pruebas de integración.</summary>
public static class Datos
{
    public const string Medico = ApiFixture.MedicoDemo;
    public const string OtroMedico = "e5f6a7b8-c9d0-4e1f-8a2b-3c4d5e6f7a8b";
    public const string Registro = "d4e5f6a7-b8c9-4d0e-8f1a-2b3c4d5e6f70";
    public const string Responsable = "f6a7b8c9-d0e1-4f2a-8b3c-4d5e6f7a8b9c";
    public const string Enfermera = "a7b8c9d0-e1f2-4a3b-8c4d-5e6f7a8b9c0d";
    public const string Admin = "b8c9d0e1-f2a3-4b4c-8d5e-6f7a8b9c0d1e";

    /// <summary>CURP válida y única; el prefijo decide la respuesta del TS-A simulado (VENC, NOEX, CAID).</summary>
    public static string Curp(string prefijo = "PRUE") =>
        $"{prefijo}{Random.Shared.Next(100000, 999999)}HDGXYZ{(char)('A' + Random.Shared.Next(26))}{Random.Shared.Next(10)}";

    public static string Folio(string modulo) => $"{modulo}-{Guid.NewGuid():N}"[..20];

    public static JsonNode Atributos(this JsonNode respuesta) => respuesta["data"]!["attributes"]!;

    public static string Texto(this JsonNode? nodo, string campo) => nodo![campo]!.GetValue<string>();

    public static async Task<JsonNode> OkAsync(this Task<HttpResponseMessage> tarea, HttpStatusCode esperado = HttpStatusCode.OK)
    {
        var respuesta = await tarea;
        var cuerpo = await respuesta.Content.ReadAsStringAsync();
        Assert.True(respuesta.StatusCode == esperado, $"Se esperaba {(int)esperado} y llegó {(int)respuesta.StatusCode}: {cuerpo}");
        return (JsonNode.Parse(cuerpo) ?? throw new InvalidOperationException("Respuesta vacía.")).Atributos();
    }

    public static async Task<string> ErrorAsync(this Task<HttpResponseMessage> tarea, HttpStatusCode esperado)
    {
        var respuesta = await tarea;
        var cuerpo = await respuesta.Content.ReadAsStringAsync();
        Assert.True(respuesta.StatusCode == esperado, $"Se esperaba {(int)esperado} y llegó {(int)respuesta.StatusCode}: {cuerpo}");
        return JsonNode.Parse(cuerpo)!["errors"]![0]!["code"]!.GetValue<string>();
    }

    /// <summary>Abre un expediente con token de servicio de Urgencias y devuelve su pacienteUuid.</summary>
    public static async Task<string> AbrirPacienteAsync(ApiFixture api, string nombre = "Paciente")
    {
        var datos = await api.Servicio("URG").PostAsync("/api/pacientes", ApiFixture.Cuerpo("paciente", new
        {
            moduloOrigen = "URG",
            folioReferencia = Folio("URG"),
            nombre,
            apellidoPaterno = "Prueba",
            apellidoMaterno = "Integración",
            curp = Curp(),
            fechaNacimiento = "1980-07-15",
            sexo = "F",
            grupoSanguineo = "A",
            rh = "NEGATIVO",
            telefono = "6180000000"
        })).OkAsync(HttpStatusCode.Created);
        return datos.Texto("pacienteUuid");
    }

    public static Task<HttpResponseMessage> RegistrarNotaAsync(ApiFixture api, string modulo, string pacienteUuid, string tipoDocumento = "NOTA_MEDICA",
        string? tipoNota = "EVOLUCION", object? contenido = null, string fechaHora = "2026-12-08T10:00:00") =>
        api.Servicio(modulo).PostAsync("/api/documentos-clinicos", ApiFixture.Cuerpo("documentoClinico", new
        {
            moduloOrigen = modulo,
            folioReferencia = Folio(modulo),
            pacienteUuid,
            tipoDocumento,
            tipoNota,
            autorPersonalUuid = Medico,
            fechaHora,
            contenido = contenido ?? new { nota = "Evolución estable" }
        }));
}
