using System.Text;
using System.Text.Json;
using TAIH_ExpedienteClinico.Application.Comun.Validacion;
using TAIH_ExpedienteClinico.Application.Features.Documentos;
using TAIH_ExpedienteClinico.Application.Features.Pacientes;

namespace TAIH_ExpedienteClinico.UnitTests.Aplicacion;

public sealed class ValidadorContenidoTests
{
    private static IReadOnlyList<FallaContenido> Validar(string json, int kb = 1024) =>
        ValidadorContenido.Validar(JsonDocument.Parse(json).RootElement.Clone(), kb);

    private static string Codigo(string json) => Assert.Single(Validar(json)).Codigo;

    [Fact]
    public void Contenido_nulo_o_no_objeto_es_invalido()
    {
        Assert.Equal("CONTENIDO_INVALIDO", Assert.Single(ValidadorContenido.Validar(null, 1024)).Codigo);
        Assert.Equal("CONTENIDO_INVALIDO", Codigo("[1,2]"));
    }

    [Fact]
    public void Contenido_demasiado_grande()
    {
        var grande = "{\"texto\":\"" + new string('x', 2048) + "\"}";
        Assert.Equal("CONTENIDO_DEMASIADO_GRANDE", Assert.Single(Validar(grande, kb: 1)).Codigo);
    }

    [Fact]
    public void Contenido_valido_sin_signos_ni_diagnosticos_o_con_nulos()
    {
        Assert.Empty(Validar("{\"nota\":\"ok\"}"));
        Assert.Empty(Validar("{\"signosVitales\":null,\"diagnosticos\":null}"));
    }

    [Theory]
    [InlineData("{\"signosVitales\":\"alto\"}", "SIGNOS_VITALES_INVALIDOS")]
    [InlineData("{\"signosVitales\":{\"pesoKg\":0}}", "SIGNOS_VITALES_FUERA_DE_RANGO")]
    [InlineData("{\"signosVitales\":{\"pesoKg\":701}}", "SIGNOS_VITALES_FUERA_DE_RANGO")]
    [InlineData("{\"signosVitales\":{\"pesoKg\":\"70\"}}", "SIGNOS_VITALES_FUERA_DE_RANGO")]
    [InlineData("{\"signosVitales\":{\"tallaCm\":301}}", "SIGNOS_VITALES_FUERA_DE_RANGO")]
    public void Signos_vitales_invalidos(string json, string codigo) => Assert.Equal(codigo, Codigo(json));

    [Fact]
    public void Signos_vitales_validos_incluyen_limites_nulos_y_tension_como_texto() =>
        Assert.Empty(Validar("{\"signosVitales\":{\"pesoKg\":700,\"tallaCm\":null,\"tensionArterial\":\"120/80\",\"saturacion\":null,\"fc\":80}}"));

    /// <summary>13.7 y 15.2: los demás signos se guardan tal cual y los diagnósticos con otra forma nunca rechazan el documento.</summary>
    [Theory]
    [InlineData("{\"signosVitales\":{\"temperatura\":\"alta\",\"glasgow\":15,\"dolor\":true}}")]
    [InlineData("{\"diagnosticos\":{}}")]
    [InlineData("{\"diagnosticos\":\"Diagnósticos finales en texto libre\"}")]
    [InlineData("{\"diagnosticos\":[\"K35\"]}")]
    [InlineData("{\"diagnosticos\":[{\"tipo\":\"PRINCIPAL\"}]}")]
    [InlineData("{\"diagnosticos\":[{\"codigoCie10\":\"K35\",\"tipo\":\"OTRO\",\"certeza\":1}]}")]
    public void Otros_signos_y_diagnosticos_de_cualquier_forma_se_aceptan(string json) => Assert.Empty(Validar(json));

    [Fact]
    public void Diagnosticos_validos() =>
        Assert.Empty(Validar("{\"diagnosticos\":[{\"codigoCie10\":\"K35.8\",\"descripcion\":\"Apendicitis\",\"tipo\":\"PRINCIPAL\",\"certeza\":null},{\"descripcion\":\"Libre\"}]}"));
}

public sealed class ValidadorArchivoTests
{
    private static string B64(byte[] bytes) => Convert.ToBase64String(bytes);

    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7 contenido");
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A];
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00];

    [Theory]
    [InlineData("application/pdf", 0)]
    [InlineData("image/png", 1)]
    [InlineData("image/jpeg", 2)]
    public void Archivos_validos_por_firma(string tipo, int indice)
    {
        var bytes = new[] { Pdf, Png, Jpeg }[indice];
        Assert.Null(ValidadorArchivo.Validar(tipo, B64(bytes), 10));
    }

    [Fact]
    public void Rechaza_tipo_contenido_vacio_tamano_y_firma()
    {
        Assert.StartsWith("Tipo no permitido", ValidadorArchivo.Validar(null, B64(Pdf), 10));
        Assert.StartsWith("Tipo no permitido", ValidadorArchivo.Validar("text/plain", B64(Pdf), 10));
        Assert.StartsWith("contenidoBase64", ValidadorArchivo.Validar("application/pdf", "", 10));
        Assert.StartsWith("contenidoBase64", ValidadorArchivo.Validar("application/pdf", "no-es-base64!!", 10));
        Assert.StartsWith("El archivo excede", ValidadorArchivo.Validar("application/pdf", B64(new byte[1024 * 1024 + 1]), 1));
        Assert.StartsWith("El contenido no corresponde", ValidadorArchivo.Validar("image/png", B64(Jpeg), 10));
        Assert.StartsWith("El contenido no corresponde", ValidadorArchivo.Validar("image/jpeg", B64(Png), 10));
    }

    [Fact]
    public void Decodificar_devuelve_null_si_no_hay_datos() => Assert.Null(ValidadorArchivo.Decodificar(null));
}

public sealed class FormatosTests
{
    [Theory]
    [InlineData("a1b2c3d4-e5f6-4a7b-8c9d-0e1f2a3b4c5d", true)]
    [InlineData("A1B2C3D4-E5F6-4A7B-8C9D-0E1F2A3B4C5D", false)]
    [InlineData(null, false)]
    public void Uuid_en_minusculas(string? valor, bool valido) => Assert.Equal(valido, Formatos.EsUuid(valor));

    [Theory]
    [InlineData("2026-12-10T09:00:00", true)]
    [InlineData("2026-12-10T09:00:00Z", false)]
    [InlineData("2026-12-10T09:00:00-06:00", false)]
    [InlineData("2026-12-10", false)]
    public void Fecha_hora_local_sin_zona(string valor, bool valido) => Assert.Equal(valido, Formatos.EsFechaHoraLocal(valor));

    [Theory]
    [InlineData("1990-01-01", true)]
    [InlineData("1899-12-31", false)]
    [InlineData("2026-12-11", false)]
    [InlineData("10/12/1990", false)]
    [InlineData(null, false)]
    public void Fecha_de_nacimiento(string? fecha, bool valida) =>
        Assert.Equal(valida, ReglasPaciente.FechaNacimientoValida(fecha, new DateOnly(2026, 12, 10)));
}
