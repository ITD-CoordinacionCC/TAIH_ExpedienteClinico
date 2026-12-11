using System.Reflection;
using System.Text.RegularExpressions;
using TAIH_ExpedienteClinico.Domain.Catalogos;
using TAIH_ExpedienteClinico.Domain.Entidades;
using TAIH_ExpedienteClinico.Domain.Reglas;

namespace TAIH_ExpedienteClinico.UnitTests.Dominio;

public sealed class CatalogosTests
{
    public static TheoryData<string> Catalogos()
    {
        var datos = new TheoryData<string>();
        foreach (var tipo in typeof(Sexos).Assembly.GetTypes()
                     .Where(t => t.Namespace == typeof(Sexos).Namespace && t.GetField("Todos", BindingFlags.Public | BindingFlags.Static) is not null))
        {
            datos.Add(tipo.Name);
        }

        return datos;
    }

    /// <summary>Contrato, sección de convenciones: enums en UPPER_SNAKE sin acentos (MIME y F/M incluidos en su forma).</summary>
    [Theory]
    [MemberData(nameof(Catalogos))]
    public void Valores_de_catalogo_respetan_el_formato_del_contrato(string nombre)
    {
        var tipo = typeof(Sexos).Assembly.GetTypes().Single(t => t.Name == nombre && t.Namespace == typeof(Sexos).Namespace);
        var valores = (IReadOnlyList<string>)tipo.GetField("Todos", BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!;

        Assert.NotEmpty(valores);
        Assert.Equal(valores.Count, valores.Distinct().Count());
        var formato = nombre == nameof(TiposMimePermitidos) ? new Regex("^[a-z]+/[a-z]+$") : new Regex("^[A-Z][A-Z0-9_]*$");
        Assert.All(valores, v => Assert.Matches(formato, v));
    }

    [Fact]
    public void Modulos_usan_HOS_para_piso_y_TS_no_lee_resumen()
    {
        Assert.Equal("HOS", Modulos.PisoHospitalario); // 14.6
        Assert.Equal(["URG", "HOS", "QX"], Modulos.QueRegistranFallecimiento);
        Assert.Equal("ALM", Modulos.Almacen);
        Assert.DoesNotContain(Modulos.TrabajoSocial, Modulos.QueLeenResumen);
        Assert.Equal(Modulos.QueConsultanPacientes, Modulos.QueConsultanDocumentos);
    }
}

public sealed class PacienteTests
{
    [Theory]
    [InlineData(EstadosExpediente.Activo, true)]
    [InlineData(EstadosExpediente.Pasivo, true)]
    [InlineData(EstadosExpediente.Bloqueado, false)]
    [InlineData(EstadosExpediente.EnDepuracion, false)]
    public void Solo_bloqueado_y_en_depuracion_no_son_editables(string estado, bool editable)
    {
        var paciente = new Paciente { EstadoExpediente = estado };
        Assert.Equal(editable, paciente.EsEditable);
        Assert.Equal(editable ? RestriccionEscritura.Ninguna : RestriccionEscritura.ExpedienteNoEditable, paciente.RestriccionParaDocumentos());
    }

    [Fact]
    public void Fallecido_tiene_prioridad_sobre_el_estado()
    {
        var paciente = new Paciente { EstadoExpediente = EstadosExpediente.Bloqueado, Fallecido = true };
        Assert.Equal(RestriccionEscritura.PacienteFallecido, paciente.RestriccionParaDocumentos());
    }

    [Theory]
    [InlineData("1990-01-01", "2026-12-10", 36)]
    [InlineData("1990-12-11", "2026-12-10", 35)]
    [InlineData("1990-12-10", "2026-12-10", 36)]
    public void Edad_cumplida(string nacimiento, string hoy, int esperada)
    {
        var paciente = new Paciente { FechaNacimiento = nacimiento };
        Assert.Equal(esperada, paciente.EdadEn(DateOnly.Parse(hoy)));
    }

    [Fact]
    public void Nombre_completo_y_de_busqueda_omiten_vacios_y_acentos()
    {
        var paciente = new Paciente { Nombre = "María", ApellidoPaterno = "López", ApellidoMaterno = null };
        paciente.ActualizarNombreBusqueda();
        Assert.Equal("María López", paciente.NombreCompleto);
        Assert.Equal("MARIA LOPEZ", paciente.NombreBusqueda);
    }
}

public sealed class DocumentoTests
{
    [Fact]
    public void Firmar_un_borrador_lo_vuelve_inalterable()
    {
        var ahora = new DateTime(2026, 12, 10, 15, 0, 0, DateTimeKind.Utc);
        var documento = new Documento { FolioDocumento = "EXP-2026-000001", Estado = EstadosDocumento.Borrador };

        documento.Firmar("medico", ahora);

        Assert.Equal(EstadosDocumento.Firmado, documento.Estado);
        Assert.Equal(ahora, documento.FirmadoEn);
        Assert.Equal("medico", documento.FirmadoPorPersonalUuid);
        Assert.False(documento.EsBorrador);
        Assert.Throws<InvalidOperationException>(() => documento.Firmar("medico", ahora));
    }

    [Theory]
    [InlineData("2026-12-10T09:00:00", null, "2026-12-10T09:00:00")]
    [InlineData(null, "2026-12-09", "2026-12-09")]
    [InlineData(null, null, "")]
    public void Fecha_de_orden_usa_fecha_hora_o_fecha_documento(string? fechaHora, string? fechaDocumento, string esperada) =>
        Assert.Equal(esperada, new Documento { FechaHora = fechaHora, FechaDocumento = fechaDocumento }.FechaOrden);
}

public sealed class FoliosTests
{
    [Theory]
    [InlineData(Folios.SerieExpediente, "EXP-2026-000045")]
    [InlineData(Folios.SerieDocumento, "EXP-2026-000045")]
    [InlineData(Folios.SerieSolicitud, "EXP-SOL-2026-000045")]
    [InlineData(Folios.SerieDepuracion, "EXP-DEP-2026-000045")]
    [InlineData(Folios.SerieCopia, "EXP-COP-2026-000045")]
    public void Formato_con_prefijo_anio_y_seis_digitos(string serie, string esperado)
    {
        var folio = Folios.Formatear(serie, 2026, 45);
        Assert.Equal(esperado, folio);
        Assert.True(folio.Length <= 30);
    }

    [Fact]
    public void Serie_desconocida_falla_y_llave_de_contador_es_serie_anio()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Folios.Prefijo("otra"));
        Assert.Equal("documento-2026", Folios.LlaveContador(Folios.SerieDocumento, 2026));
    }
}

public sealed class ReglasDocumentosTests
{
    [Theory]
    [InlineData(Modulos.Imagenologia, 2)]
    [InlineData(Modulos.TrabajoSocial, 1)]
    [InlineData(Modulos.Expediente, 4)]
    [InlineData(Modulos.Farmacia, 0)]
    public void Tipos_de_adjunto_por_modulo(string modulo, int cantidad) =>
        Assert.Equal(cantidad, ReglasDocumentos.TiposAdjuntoPermitidos(modulo).Count);

    [Theory]
    [InlineData("CE", "CE", TiposDocumento.NotaMedica, EstadosDocumento.Firmado, true)]       // lo propio
    [InlineData("CE", "URG", TiposDocumento.NotaMedica, EstadosDocumento.Firmado, false)]     // nota de otro módulo
    [InlineData("FAR", "IMG", TiposDocumento.ResultadoLaboratorio, EstadosDocumento.Registrado, true)]
    [InlineData("TS", "IMG", TiposDocumento.ResultadoLaboratorio, EstadosDocumento.Registrado, false)]
    [InlineData("EXP", "EXP", TiposDocumento.NotaMedica, EstadosDocumento.Borrador, false)]   // borradores nunca
    public void Visibilidad_por_modulo(string modulo, string origen, string tipo, string estado, bool visible) =>
        Assert.Equal(visible, ReglasDocumentos.ModuloPuedeVer(modulo, new Documento { ModuloOrigen = origen, TipoDocumento = tipo, Estado = estado }));
}

public sealed class TextoNormalizadoTests
{
    [Theory]
    [InlineData("Ñúñez  Ávila", "NUNEZ AVILA")]
    [InlineData("", "")]
    public void Para_busqueda(string entrada, string esperado) => Assert.Equal(esperado, TextoNormalizado.ParaBusqueda(entrada));

    [Fact]
    public void Para_comparar_y_sin_acentos()
    {
        Assert.Equal("penicilina", TextoNormalizado.ParaComparar(" PENICILÍNA "));
        Assert.Equal("Cafe", TextoNormalizado.SinAcentos("Café"));
    }
}
