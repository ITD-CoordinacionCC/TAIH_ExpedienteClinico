using System.Text.Json.Serialization;
using FluentValidation;
using MediatR;
using TAIH_ExpedienteClinico.Application.Comun.Abstracciones;
using TAIH_ExpedienteClinico.Application.Comun.Resultados;
using TAIH_ExpedienteClinico.Application.Comun.Seguridad;
using TAIH_ExpedienteClinico.Domain.Catalogos;
using TAIH_ExpedienteClinico.Domain.Reglas;

namespace TAIH_ExpedienteClinico.Application.Features.Pacientes;

/// <summary>EXP-1 / CU-03. Busca por CURP, número de expediente, número de afiliación o nombre (prefijo).</summary>
public sealed record BuscarPacientesQuery(string? Curp, string? NumeroExpediente, string? NumeroAfiliacion, string? Nombre)
    : IRequest<Result<IReadOnlyList<PacienteEncontradoDto>>>, IRequiereAutorizacion
{
    public const int MaximoResultados = 50;
    public const int LongitudMinimaNombre = 3;

    [JsonIgnore] public IReadOnlyCollection<string> PermisosUsuario => [Permisos.PacienteBuscar];
    [JsonIgnore] public IReadOnlyCollection<string> ModulosServicio => Modulos.QueConsultanPacientes;
}

public sealed class BuscarPacientesValidator : AbstractValidator<BuscarPacientesQuery>
{
    public BuscarPacientesValidator()
    {
        RuleFor(q => q)
            .Must(q => !string.IsNullOrWhiteSpace(q.Curp) || !string.IsNullOrWhiteSpace(q.NumeroExpediente)
                       || !string.IsNullOrWhiteSpace(q.NumeroAfiliacion) || !string.IsNullOrWhiteSpace(q.Nombre))
            .WithName("filtros")
            .OverridePropertyName("filtros")
            .WithMessage("Indique al menos un filtro: curp, numeroExpediente, numeroAfiliacion o nombre.")
            .WithErrorCode("FILTRO_REQUERIDO");

        RuleFor(q => q.Nombre)
            .Must(n => TextoNormalizado.SinAcentos(n!).Length >= BuscarPacientesQuery.LongitudMinimaNombre)
            .When(q => !string.IsNullOrWhiteSpace(q.Nombre))
            .WithMessage($"El nombre debe tener al menos {BuscarPacientesQuery.LongitudMinimaNombre} caracteres.");
    }
}

public sealed class BuscarPacientesHandler(IPacientesLectura pacientes)
    : IRequestHandler<BuscarPacientesQuery, Result<IReadOnlyList<PacienteEncontradoDto>>>
{
    public async Task<Result<IReadOnlyList<PacienteEncontradoDto>>> Handle(BuscarPacientesQuery request, CancellationToken cancellationToken)
    {
        var palabras = string.IsNullOrWhiteSpace(request.Nombre)
            ? []
            : TextoNormalizado.ParaBusqueda(request.Nombre).Split(' ', StringSplitOptions.RemoveEmptyEntries);

        var filtro = new FiltroPacientes(
            Limpiar(request.Curp)?.ToUpperInvariant(),
            Limpiar(request.NumeroExpediente)?.ToUpperInvariant(),
            Limpiar(request.NumeroAfiliacion),
            palabras);

        var encontrados = await pacientes.BuscarAsync(filtro, BuscarPacientesQuery.MaximoResultados, cancellationToken);
        return Result<IReadOnlyList<PacienteEncontradoDto>>.Exito(encontrados.Select(MapeoPaciente.AEncontrado).ToList());
    }

    private static string? Limpiar(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
}
