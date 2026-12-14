using System.Globalization;
using TAIH_ExpedienteClinico.Application.Comun.Abstracciones;

namespace TAIH_ExpedienteClinico.Infrastructure.Servicios;

/// <summary>Hora del sistema convertida a la zona de Durango (America/Mexico_City), sin zona en el texto.</summary>
public sealed class RelojDurango(TimeProvider proveedor) : IReloj
{
    public const string ZonaHoraria = "America/Mexico_City";
    private static readonly TimeZoneInfo Zona = TimeZoneInfo.FindSystemTimeZoneById(ZonaHoraria);

    public DateTime AhoraUtc => proveedor.GetUtcNow().UtcDateTime;

    public DateOnly HoyLocal => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(AhoraUtc, Zona));

    public string ALocal(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Zona)
            .ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);

    public DateTime AUtc(DateTime local) =>
        TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), Zona);
}
