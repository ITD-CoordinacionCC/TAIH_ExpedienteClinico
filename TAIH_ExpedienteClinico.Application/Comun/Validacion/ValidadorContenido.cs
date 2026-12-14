using System.Text;
using System.Text.Json;

namespace TAIH_ExpedienteClinico.Application.Comun.Validacion;

/// <summary>Una falla de validación de <c>contenido</c>.</summary>
public sealed record FallaContenido(string Campo, string Mensaje, string Codigo);

/// <summary>
/// Valida el <c>contenido</c> libre de un documento (CLAUDE.md 5.2 con los cambios de 13.7 y 15.2):
/// objeto no nulo, tamaño máximo y rangos de <c>signosVitales.pesoKg</c> / <c>tallaCm</c>.
/// El resto de los signos vitales (glucosa, glasgow, presionSistolica…) se guarda tal cual, sin validar ni renombrar.
/// <c>diagnosticos</c> nunca rechaza un documento: si su formato no es válido, simplemente no se materializa (15.2).
/// </summary>
public static class ValidadorContenido
{
    public const double PesoMaximoKg = 700;
    public const double TallaMaximaCm = 300;

    public static IReadOnlyList<FallaContenido> Validar(JsonElement? contenido, int tamanoMaximoKb)
    {
        var fallas = new List<FallaContenido>();

        if (contenido is not { ValueKind: JsonValueKind.Object } objeto)
        {
            fallas.Add(new("contenido", "Debe ser un objeto JSON no nulo.", "CONTENIDO_INVALIDO"));
            return fallas;
        }

        if (Encoding.UTF8.GetByteCount(objeto.GetRawText()) > tamanoMaximoKb * 1024)
        {
            fallas.Add(new("contenido", $"Excede el tamaño máximo de {tamanoMaximoKb} KB.", "CONTENIDO_DEMASIADO_GRANDE"));
            return fallas;
        }

        if (objeto.TryGetProperty("signosVitales", out var signos) && signos.ValueKind != JsonValueKind.Null)
        {
            ValidarSignosVitales(signos, fallas);
        }

        return fallas;
    }

    private static void ValidarSignosVitales(JsonElement signos, List<FallaContenido> fallas)
    {
        if (signos.ValueKind != JsonValueKind.Object)
        {
            fallas.Add(new("contenido.signosVitales", "Debe ser un objeto.", "SIGNOS_VITALES_INVALIDOS"));
            return;
        }

        if (signos.TryGetProperty("pesoKg", out var peso))
        {
            ValidarRango(peso, "contenido.signosVitales.pesoKg", PesoMaximoKg, fallas);
        }

        if (signos.TryGetProperty("tallaCm", out var talla))
        {
            ValidarRango(talla, "contenido.signosVitales.tallaCm", TallaMaximaCm, fallas);
        }
    }

    private static void ValidarRango(JsonElement valor, string campo, double maximo, List<FallaContenido> fallas)
    {
        if (valor.ValueKind == JsonValueKind.Null)
        {
            return;
        }

        if (valor.ValueKind != JsonValueKind.Number || valor.GetDouble() <= 0 || valor.GetDouble() > maximo)
        {
            fallas.Add(new(campo, $"Debe ser un número mayor que 0 y menor o igual a {maximo}.", "SIGNOS_VITALES_FUERA_DE_RANGO"));
        }
    }
}
