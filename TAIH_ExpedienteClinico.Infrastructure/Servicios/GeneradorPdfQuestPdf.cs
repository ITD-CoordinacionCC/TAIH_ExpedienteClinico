using MongoDB.Bson;
using MongoDB.Bson.IO;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using TAIH_ExpedienteClinico.Application.Comun.Abstracciones;
using TAIH_ExpedienteClinico.Domain.Entidades;

namespace TAIH_ExpedienteClinico.Infrastructure.Servicios;

/// <summary>Copia del expediente en PDF con folio (CU-28, antes CU-29). Incluye los documentos completos y sus addenda.</summary>
public sealed class GeneradorPdfQuestPdf : IGeneradorPdf
{
    private static readonly JsonWriterSettings JsonLegible = new() { OutputMode = JsonOutputMode.RelaxedExtendedJson, Indent = true };

    static GeneradorPdfQuestPdf() => QuestPDF.Settings.License = LicenseType.Community;

    public byte[] GenerarCopia(CopiaExpediente copia) =>
        Document.Create(contenedor => contenedor.Page(pagina =>
        {
            pagina.Size(PageSizes.Letter);
            pagina.Margin(36);
            pagina.DefaultTextStyle(t => t.FontSize(9));

            pagina.Header().Column(columna =>
            {
                columna.Item().Text("Hospitalin TAI · Expediente Clínico").SemiBold().FontSize(14);
                columna.Item().Text($"Copia de expediente · Folio {copia.FolioCopia} · Generada {copia.GeneradaEn}");
                columna.Item().PaddingVertical(4).LineHorizontal(1);
            });

            pagina.Content().Column(columna =>
            {
                columna.Spacing(6);
                Seccion(columna, "Solicitud", [
                    $"Folio de solicitud: {copia.Solicitud.FolioSolicitud}",
                    $"Solicitante: {copia.Solicitud.Solicitante.Nombre} ({copia.Solicitud.Solicitante.Institucion})",
                    $"Fundamento: {copia.Solicitud.Fundamento}",
                    $"Fecha de solicitud: {copia.Solicitud.FechaSolicitud}"
                ]);
                Seccion(columna, "Paciente", [
                    $"{copia.Paciente.NombreCompleto} · Expediente {copia.Paciente.NumeroExpediente}",
                    $"CURP {copia.Paciente.Curp} · Nacimiento {copia.Paciente.FechaNacimiento} · Sexo {copia.Paciente.Sexo}"
                ]);

                columna.Item().Text($"Documentos incluidos ({copia.Documentos.Count})").SemiBold().FontSize(11);
                foreach (var documento in copia.Documentos)
                {
                    Documento(columna, documento);
                }
            });

            pagina.Footer().AlignCenter().Text(texto =>
            {
                texto.Span($"{copia.FolioCopia} · Página ");
                texto.CurrentPageNumber();
                texto.Span(" de ");
                texto.TotalPages();
            });
        })).GeneratePdf();

    private static void Seccion(ColumnDescriptor columna, string titulo, IEnumerable<string> renglones)
    {
        columna.Item().Text(titulo).SemiBold().FontSize(11);
        foreach (var renglon in renglones)
        {
            columna.Item().Text(renglon);
        }
    }

    private static void Documento(ColumnDescriptor columna, Documento documento)
    {
        columna.Item().Border(0.5f).Padding(6).Column(c =>
        {
            c.Item().Text($"{documento.FolioDocumento} · {documento.TipoDocumento}{(documento.TipoNota is null ? string.Empty : $" ({documento.TipoNota})")}").SemiBold();
            c.Item().Text($"Fecha {documento.FechaOrden} · Origen {documento.ModuloOrigen} · Autor {documento.AutorPersonalUuid} · Estado {documento.Estado}");
            if (documento.Titulo is not null)
            {
                c.Item().Text($"Título: {documento.Titulo}");
            }

            c.Item().PaddingTop(3).Text(documento.Contenido.ToJson(JsonLegible)).FontSize(7);

            foreach (var addendum in documento.Addenda)
            {
                c.Item().PaddingTop(3).Text($"Addendum ({addendum.FechaHora:yyyy-MM-dd HH:mm} UTC, autor {addendum.AutorPersonalUuid}, autorizó {addendum.AutorizadoPorPersonalUuid}): {addendum.Texto}").Italic();
            }
        });
    }
}
