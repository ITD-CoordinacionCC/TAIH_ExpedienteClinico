using MongoDB.Bson;
using TAIH_ExpedienteClinico.Application.Comun.Abstracciones;
using TAIH_ExpedienteClinico.Application.Comun.Validacion;
using TAIH_ExpedienteClinico.Domain.Catalogos;
using TAIH_ExpedienteClinico.Domain.Entidades;
using TAIH_ExpedienteClinico.Domain.Reglas;

namespace TAIH_ExpedienteClinico.Application.Features.Documentos;

/// <summary>
/// Efectos secundarios de un documento firmado o registrado (CLAUDE.md 5.3 con los cambios de 13.7, 13.8 y 15.2):
/// <list type="bullet">
/// <item><c>contenido.signosVitales</c> → una fila en <c>mediciones</c>. Solo se leen <c>pesoKg</c> y <c>tallaCm</c>;
/// el resto se guarda tal cual. La fecha es <c>signosVitales.fechaToma</c> si viene y es válida; si no, la del documento.</item>
/// <item><c>contenido.diagnosticos</c> de cualquier documento clínico → colección <c>diagnosticos</c>, sin duplicar.
/// Los elementos que no tienen la forma esperada se ignoran: el documento nunca se rechaza por esto.</item>
/// </list>
/// Los borradores no generan efectos hasta firmarse (CU-25).
/// </summary>
public interface IEfectosDocumento
{
    Task AplicarAsync(Documento documento, CancellationToken ct);
}

public sealed class EfectosDocumento(
    IMedicionesRepositorio mediciones,
    IDiagnosticosRepositorio diagnosticos,
    ICatalogoCie10Lectura catalogo,
    IReloj reloj) : IEfectosDocumento
{
    public async Task AplicarAsync(Documento documento, CancellationToken ct)
    {
        await RegistrarMedicionAsync(documento, ct);

        if (documento.Categoria == CategoriasDocumento.Clinico)
        {
            await RegistrarDiagnosticosAsync(documento, ct);
        }
    }

    private async Task RegistrarMedicionAsync(Documento documento, CancellationToken ct)
    {
        if (!documento.Contenido.TryGetValue("signosVitales", out var valor) || valor is not BsonDocument signos)
        {
            return;
        }

        var fechaToma = Texto(signos, "fechaToma");
        await mediciones.InsertarAsync(new Medicion
        {
            PacienteUuid = documento.PacienteUuid,
            FechaHora = Formatos.EsFechaHoraLocal(fechaToma) ? fechaToma! : documento.FechaOrden,
            PesoKg = Numero(signos, "pesoKg"),
            TallaCm = Numero(signos, "tallaCm"),
            SignosVitales = signos,
            FolioDocumento = documento.FolioDocumento,
            ModuloOrigen = documento.ModuloOrigen,
            CreadoEn = reloj.AhoraUtc
        }, ct);
    }

    private async Task RegistrarDiagnosticosAsync(Documento documento, CancellationToken ct)
    {
        if (!documento.Contenido.TryGetValue("diagnosticos", out var valor) || valor is not BsonArray lista)
        {
            return;
        }

        var fecha = documento.FechaOrden[..10];
        foreach (var elemento in lista.OfType<BsonDocument>())
        {
            var codigo = Texto(elemento, "codigoCie10")?.Trim().ToUpperInvariant();
            var descripcion = Texto(elemento, "descripcion")?.Trim();
            if (string.IsNullOrEmpty(codigo) && string.IsNullOrEmpty(descripcion))
            {
                continue;
            }

            var enCatalogo = string.IsNullOrEmpty(codigo) ? null : await catalogo.ObtenerAsync(codigo, ct);
            var textoFinal = string.IsNullOrEmpty(descripcion) ? enCatalogo?.Descripcion ?? codigo! : descripcion;
            var normalizada = TextoNormalizado.ParaBusqueda(textoFinal);
            var tipo = EnCatalogo(Texto(elemento, "tipo"), TiposDiagnostico.Todos);
            var certeza = EnCatalogo(Texto(elemento, "certeza"), CertezasDiagnostico.Todos);
            var cronico = elemento.TryGetValue("cronico", out var c) && c.IsBoolean && c.AsBoolean;

            // 13.8: sin duplicados. Con código del catálogo se identifica por código; sin él, por la descripción normalizada.
            var existente = enCatalogo is not null
                ? await diagnosticos.ObtenerPorCodigoAsync(documento.PacienteUuid, enCatalogo.Codigo, ct)
                : await diagnosticos.ObtenerSinCodigoAsync(documento.PacienteUuid, normalizada, ct);

            if (existente is not null)
            {
                // Se actualiza con lo más reciente y se conserva "vigente" (solo el médico lo cambia).
                existente.Fecha = fecha;
                existente.FolioDocumento = documento.FolioDocumento;
                existente.Tipo = tipo ?? existente.Tipo;
                existente.Certeza = certeza ?? existente.Certeza;
                existente.Cronico = existente.Cronico || cronico;
                await diagnosticos.ReemplazarAsync(existente, ct);
                continue;
            }

            await diagnosticos.InsertarAsync(new Diagnostico
            {
                PacienteUuid = documento.PacienteUuid,
                CodigoCie10 = enCatalogo?.Codigo,
                Descripcion = textoFinal,
                DescripcionNormalizada = normalizada,
                Tipo = tipo,
                Certeza = certeza,
                Cronico = cronico,
                Vigente = true,
                EnRevision = enCatalogo is null,
                Fecha = fecha,
                FolioDocumento = documento.FolioDocumento,
                CreadoEn = reloj.AhoraUtc
            }, ct);
        }
    }

    private static string? EnCatalogo(string? valor, IReadOnlyList<string> catalogo) =>
        valor is not null && catalogo.Contains(valor) ? valor : null;

    private static double? Numero(BsonDocument documento, string campo) =>
        documento.TryGetValue(campo, out var valor) && valor.IsNumeric ? valor.ToDouble() : null;

    private static string? Texto(BsonDocument documento, string campo) =>
        documento.TryGetValue(campo, out var valor) && valor.IsString ? valor.AsString : null;
}
