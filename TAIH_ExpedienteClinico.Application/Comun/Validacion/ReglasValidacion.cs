using System.Globalization;
using System.Text.RegularExpressions;
using FluentValidation;

namespace TAIH_ExpedienteClinico.Application.Comun.Validacion;

/// <summary>Formatos del contrato (CLAUDE.md 3 y 5.2).</summary>
public static partial class Formatos
{
    public const string FormatoFecha = "yyyy-MM-dd";
    public const string FormatoFechaHora = "yyyy-MM-ddTHH:mm:ss";
    public const int LongitudMaximaFolio = 30;

    [GeneratedRegex("^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$")]
    public static partial Regex Uuid();

    [GeneratedRegex(@"^[A-Z]{4}\d{6}[HM][A-Z]{2}[B-DF-HJ-NP-TV-Z]{3}[A-Z0-9]\d$")]
    public static partial Regex Curp();

    [GeneratedRegex(@"^\d{10}$")]
    public static partial Regex Telefono();

    public static bool EsUuid(string? valor) => valor is not null && Uuid().IsMatch(valor);

    public static bool EsFecha(string? valor) =>
        DateOnly.TryParseExact(valor, FormatoFecha, CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    /// <summary>Fecha y hora local sin zona: rechaza <c>Z</c> y offsets.</summary>
    public static bool EsFechaHoraLocal(string? valor) =>
        DateTime.TryParseExact(valor, FormatoFechaHora, CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    public static DateOnly AFecha(string valor) =>
        DateOnly.ParseExact(valor, FormatoFecha, CultureInfo.InvariantCulture);

    public static DateTime AFechaHora(string valor) =>
        DateTime.ParseExact(valor, FormatoFechaHora, CultureInfo.InvariantCulture);
}

/// <summary>Reglas de FluentValidation reutilizables.</summary>
public static class ReglasValidacion
{
    public static IRuleBuilderOptions<T, string?> EsUuidValido<T>(this IRuleBuilder<T, string?> regla) =>
        regla.Must(Formatos.EsUuid)
            .WithMessage("Debe ser un UUID de 36 caracteres en minúsculas con guiones.")
            .WithErrorCode("UUID_INVALIDO");

    public static IRuleBuilderOptions<T, string?> EsFechaValida<T>(this IRuleBuilder<T, string?> regla) =>
        regla.Must(Formatos.EsFecha)
            .WithMessage("Debe tener formato yyyy-MM-dd.")
            .WithErrorCode("FECHA_INVALIDA");

    public static IRuleBuilderOptions<T, string?> EsFechaHoraLocalValida<T>(this IRuleBuilder<T, string?> regla) =>
        regla.Must(Formatos.EsFechaHoraLocal)
            .WithMessage("Debe tener formato yyyy-MM-ddTHH:mm:ss, en hora local, sin 'Z' ni offset.")
            .WithErrorCode("FECHA_INVALIDA");

    /// <summary>No vacío, máximo 30 caracteres y empieza con el código del módulo (<c>QX-...</c>).</summary>
    public static IRuleBuilderOptions<T, string?> EsFolioReferenciaDe<T>(this IRuleBuilder<T, string?> regla, Func<T, string?> modulo) =>
        regla.Must((peticion, folio) =>
                !string.IsNullOrWhiteSpace(folio)
                && folio.Length <= Formatos.LongitudMaximaFolio
                && modulo(peticion) is { Length: > 0 } codigo
                && folio.StartsWith(codigo + "-", StringComparison.Ordinal))
            .WithMessage("Debe tener máximo 30 caracteres y empezar con el código del módulo de origen (por ejemplo QX-...).")
            .WithErrorCode("FOLIO_REFERENCIA_INVALIDO");

    public static IRuleBuilderOptions<T, string?> EsCurpValida<T>(this IRuleBuilder<T, string?> regla) =>
        regla.Must(c => c is not null && Formatos.Curp().IsMatch(c))
            .WithMessage("Debe ser una CURP válida de 18 caracteres en mayúsculas.")
            .WithErrorCode("CURP_INVALIDA");

    public static IRuleBuilderOptions<T, string?> EsTelefonoValido<T>(this IRuleBuilder<T, string?> regla) =>
        regla.Must(t => t is null || Formatos.Telefono().IsMatch(t))
            .WithMessage("Debe tener 10 dígitos.")
            .WithErrorCode("TELEFONO_INVALIDO");

    public static IRuleBuilderOptions<T, string?> EnCatalogo<T>(this IRuleBuilder<T, string?> regla, IReadOnlyList<string> catalogo) =>
        regla.Must(v => v is not null && catalogo.Contains(v))
            .WithMessage($"Valores permitidos: {string.Join(", ", catalogo)}.")
            .WithErrorCode("VALOR_FUERA_DE_CATALOGO");
}
