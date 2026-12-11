using System.Globalization;
using System.Text;

namespace TAIH_ExpedienteClinico.Domain.Reglas;

/// <summary>Normalización de texto para búsquedas y comparaciones sin acentos.</summary>
public static class TextoNormalizado
{
    /// <summary>Quita acentos y diéresis (la Ñ se conserva como N), recorta y colapsa espacios.</summary>
    public static string SinAcentos(string texto)
    {
        var descompuesto = texto.Trim().Normalize(NormalizationForm.FormD);
        var resultado = new StringBuilder(descompuesto.Length);
        var espacioPrevio = false;

        foreach (var caracter in descompuesto)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(caracter) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsWhiteSpace(caracter))
            {
                if (!espacioPrevio)
                {
                    resultado.Append(' ');
                }

                espacioPrevio = true;
                continue;
            }

            resultado.Append(caracter);
            espacioPrevio = false;
        }

        return resultado.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>Mayúsculas sin acentos (búsqueda de pacientes por nombre).</summary>
    public static string ParaBusqueda(string texto) => SinAcentos(texto).ToUpperInvariant();

    /// <summary>Minúsculas sin acentos (sustancias de alergias).</summary>
    public static string ParaComparar(string texto) => SinAcentos(texto).ToLowerInvariant();
}
