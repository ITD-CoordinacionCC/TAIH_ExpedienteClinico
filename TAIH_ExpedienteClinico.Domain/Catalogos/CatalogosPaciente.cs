namespace TAIH_ExpedienteClinico.Domain.Catalogos;

/// <summary>Valores permitidos de <c>sexo</c> (sección 8 del contrato).</summary>
public static class Sexos
{
    public const string Femenino = "F";
    public const string Masculino = "M";

    public static readonly IReadOnlyList<string> Todos = [Femenino, Masculino];
}

/// <summary>Valores permitidos de <c>grupoSanguineo</c>.</summary>
public static class GruposSanguineos
{
    public const string A = "A";
    public const string B = "B";
    public const string AB = "AB";
    public const string O = "O";

    public static readonly IReadOnlyList<string> Todos = [A, B, AB, O];
}

/// <summary>Valores permitidos de <c>rh</c>.</summary>
public static class FactoresRh
{
    public const string Positivo = "POSITIVO";
    public const string Negativo = "NEGATIVO";

    public static readonly IReadOnlyList<string> Todos = [Positivo, Negativo];
}

/// <summary>Estados del expediente (CU-19, CU-22, CU-24).</summary>
public static class EstadosExpediente
{
    public const string Activo = "ACTIVO";
    public const string Pasivo = "PASIVO";
    public const string Bloqueado = "BLOQUEADO";
    public const string EnDepuracion = "EN_DEPURACION";

    public static readonly IReadOnlyList<string> Todos = [Activo, Pasivo, Bloqueado, EnDepuracion];
}

/// <summary>Tipos de derechohabiente devueltos por Trabajo Social (TS-A).</summary>
public static class TiposDerechohabiente
{
    public const string Titular = "TITULAR";
    public const string Pensionado = "PENSIONADO";
    public const string Beneficiario = "BENEFICIARIO";

    public static readonly IReadOnlyList<string> Todos = [Titular, Pensionado, Beneficiario];
}

/// <summary>Gravedad de una alergia. Se usa GRAVE, no SEVERA (Farmacia debe mapear).</summary>
public static class GravedadesAlergia
{
    public const string Leve = "LEVE";
    public const string Moderada = "MODERADA";
    public const string Grave = "GRAVE";

    public static readonly IReadOnlyList<string> Todos = [Leve, Moderada, Grave];
}

/// <summary>Tipo de diagnóstico (CU-09).</summary>
public static class TiposDiagnostico
{
    public const string Principal = "PRINCIPAL";
    public const string Secundario = "SECUNDARIO";

    public static readonly IReadOnlyList<string> Todos = [Principal, Secundario];
}

/// <summary>Certeza del diagnóstico (CU-09).</summary>
public static class CertezasDiagnostico
{
    public const string Presuntivo = "PRESUNTIVO";
    public const string Definitivo = "DEFINITIVO";

    public static readonly IReadOnlyList<string> Todos = [Presuntivo, Definitivo];
}
