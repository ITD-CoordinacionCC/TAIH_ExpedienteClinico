using System.Text.Json.Serialization;
using FluentValidation;
using MediatR;
using TAIH_ExpedienteClinico.Application.Comun.Abstracciones;
using TAIH_ExpedienteClinico.Application.Comun.Resultados;
using TAIH_ExpedienteClinico.Application.Comun.Seguridad;
using TAIH_ExpedienteClinico.Application.Comun.Validacion;

namespace TAIH_ExpedienteClinico.Application.Features.Gestion;

/// <summary>CU-30. Reportes agregados por periodo: nunca incluyen identidad de pacientes.</summary>
public sealed record GenerarReporteQuery(string Tipo, string? Desde, string? Hasta)
    : IRequest<Result<ReporteDto>>, IRequiereAutorizacion
{
    public const string ExpedientesAbiertos = "expedientes-abiertos";
    public const string AtencionesPorServicio = "atenciones-por-servicio";
    public const string DiagnosticosFrecuentes = "diagnosticos-frecuentes";
    public const string ExpedientesIncompletos = "expedientes-incompletos";
    public const int MaximoDiagnosticos = 20;

    public static readonly IReadOnlyList<string> Tipos =
        [ExpedientesAbiertos, AtencionesPorServicio, DiagnosticosFrecuentes, ExpedientesIncompletos];

    [JsonIgnore] public IReadOnlyCollection<string> PermisosUsuario => [Permisos.Reportes];
    [JsonIgnore] public IReadOnlyCollection<string> ModulosServicio => [];
}

/// <summary>Total = suma de las filas.</summary>
public sealed record ReporteDto(string Tipo, string Desde, string Hasta, long Total, IReadOnlyList<ConteoPorClave> Filas);

public sealed class GenerarReporteValidator : AbstractValidator<GenerarReporteQuery>
{
    public GenerarReporteValidator()
    {
        RuleFor(q => q.Tipo).EnCatalogo(GenerarReporteQuery.Tipos);
        RuleFor(q => q.Desde).EsFechaValida();
        RuleFor(q => q.Hasta).EsFechaValida();
        RuleFor(q => q)
            .Must(q => string.CompareOrdinal(q.Desde, q.Hasta) <= 0)
            .When(q => Formatos.EsFecha(q.Desde) && Formatos.EsFecha(q.Hasta))
            .OverridePropertyName("desde")
            .WithMessage("desde debe ser menor o igual que hasta.");
    }
}

public sealed class GenerarReporteHandler(IReportesLectura reportes, IReloj reloj)
    : IRequestHandler<GenerarReporteQuery, Result<ReporteDto>>
{
    public async Task<Result<ReporteDto>> Handle(GenerarReporteQuery request, CancellationToken cancellationToken)
    {
        var desde = Formatos.AFecha(request.Desde!);
        var hastaExclusivo = Formatos.AFecha(request.Hasta!).AddDays(1);
        var desdeUtc = reloj.AUtc(desde.ToDateTime(TimeOnly.MinValue));
        var hastaUtc = reloj.AUtc(hastaExclusivo.ToDateTime(TimeOnly.MinValue));
        var desdeTexto = desde.ToString(Formatos.FormatoFecha);
        var hastaTexto = hastaExclusivo.ToString(Formatos.FormatoFecha);

        var filas = request.Tipo switch
        {
            GenerarReporteQuery.ExpedientesAbiertos => await reportes.ExpedientesAbiertosPorEstadoAsync(desdeUtc, hastaUtc, cancellationToken),
            GenerarReporteQuery.AtencionesPorServicio => await reportes.AtencionesPorServicioAsync(desdeTexto, hastaTexto, cancellationToken),
            GenerarReporteQuery.DiagnosticosFrecuentes => await reportes.DiagnosticosFrecuentesAsync(desdeTexto, hastaTexto, GenerarReporteQuery.MaximoDiagnosticos, cancellationToken),
            _ => await reportes.ExpedientesIncompletosAsync(desdeUtc, hastaUtc, cancellationToken)
        };

        return Result<ReporteDto>.Exito(new ReporteDto(request.Tipo, request.Desde!, request.Hasta!, filas.Sum(f => f.Total), filas));
    }
}
