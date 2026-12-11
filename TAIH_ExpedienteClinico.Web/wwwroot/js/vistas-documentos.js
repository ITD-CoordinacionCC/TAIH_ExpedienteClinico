'use strict';

/** Vistas de documentos clínicos: lista (EXP-9), consulta (EXP-7), captura y firma (CU-07 a CU-11, CU-25), adjuntos (CU-12) y addendum (CU-26). */
const VistasDocumentos = (() => {
  const { esc, vacio, render, aviso, cargando, tabla, opciones, puede, alEnviar, mostrarError, badgeEstado, json } = Ui;

  const TIPOS_CLINICOS = [
    { tipo: 'HISTORIA_CLINICA', permiso: 'HISTORIA_ESCRIBIR' },
    { tipo: 'NOTA_MEDICA', permiso: 'NOTA_MEDICA_ESCRIBIR' },
    { tipo: 'NOTA_ENFERMERIA', permiso: 'NOTA_ENFERMERIA_ESCRIBIR' },
    { tipo: 'CONSENTIMIENTO', permiso: 'CONSENTIMIENTO_REGISTRAR' },
    { tipo: 'NOTA_ANESTESICA', permiso: 'NOTA_MEDICA_ESCRIBIR' },
    { tipo: 'NOTA_POSTOPERATORIA', permiso: 'NOTA_MEDICA_ESCRIBIR' },
    { tipo: 'INCIDENCIA_QUIRURGICA', permiso: 'NOTA_MEDICA_ESCRIBIR' }
  ];
  const TIPOS_NOTA = ['CONSULTA', 'EVOLUCION', 'INTERCONSULTA', 'REFERENCIA'];
  const TIPOS_ADJUNTO = ['RESULTADO_IMAGENOLOGIA', 'RESULTADO_LABORATORIO', 'NOTA_TRABAJO_SOCIAL', 'OTRO'];
  // Tipos que solo llegan de otros módulos (Piso y Urgencias, 13.7 y 15.2): se pueden filtrar, no capturar aquí.
  const TIPOS_RECIBIDOS = ['RESUMEN_ESTANCIA', 'REPORTE_ATENCION_URGENCIAS'];
  const TODOS_LOS_TIPOS = [...TIPOS_CLINICOS.map(t => t.tipo), ...TIPOS_RECIBIDOS, 'FALLECIMIENTO', ...TIPOS_ADJUNTO];

  /** referenciaImagenes llega como texto (URL) o como objeto de Imagenología (13.4): se muestra tal cual. */
  function referenciaImagenes(valor) {
    if (valor == null || valor === '') {
      return vacio(null);
    }
    if (typeof valor === 'object') {
      return json(valor);
    }
    return /^https?:\/\//i.test(valor)
      ? `<a href="${esc(valor)}" target="_blank" rel="noopener">${esc(valor)}</a>`
      : esc(valor);
  }

  const SIGNOS = { pesoKg: null, tallaCm: null, temperatura: null, frecuenciaCardiaca: null, frecuenciaRespiratoria: null, tensionArterial: '120/80', saturacion: null };
  const DIAGNOSTICO = { codigoCie10: '', descripcion: '', tipo: 'PRINCIPAL', certeza: 'PRESUNTIVO' };

  /** Plantilla de "contenido" por tipo (CU-07 a CU-11). Se guarda completo, tal como se capture. */
  const PLANTILLAS = {
    HISTORIA_CLINICA: {
      antecedentesHeredofamiliares: '', antecedentesPersonalesPatologicos: '', antecedentesPersonalesNoPatologicos: '',
      padecimientoActual: '', interrogatorioPorAparatosYSistemas: '', exploracionFisica: '', signosVitales: SIGNOS,
      diagnosticos: [DIAGNOSTICO], pronostico: '', indicaciones: ''
    },
    NOTA_MEDICA: { motivo: '', evolucion: '', exploracionFisica: '', signosVitales: SIGNOS, diagnosticos: [DIAGNOSTICO], tratamiento: '', procedimientos: '', indicaciones: '' },
    NOTA_ENFERMERIA: { signosVitales: SIGNOS, observaciones: '', cuidados: '' },
    CONSENTIMIENTO: { procedimiento: '', firmadoPor: 'PACIENTE', representanteLegal: null, motivoNoFirmaPaciente: null, testigos: [''], folioProcedimiento: null },
    NOTA_ANESTESICA: { tipoAnestesia: '', descripcion: '', signosVitales: SIGNOS },
    NOTA_POSTOPERATORIA: { procedimientoRealizado: '', hallazgos: '', diagnosticos: [DIAGNOSTICO], indicaciones: '' },
    INCIDENCIA_QUIRURGICA: { tipoIncidencia: '', descripcion: '', accionesTomadas: '' }
  };

  async function pestanaDocumentos(uuid, destino) {
    destino.innerHTML = `
      <form id="form-filtro" class="row g-2 align-items-end mb-3">
        <div class="col-md-4"><label class="form-label" for="fd-tipo">Tipo</label><select class="form-select" id="fd-tipo" name="tipoDocumento">${opciones(TODOS_LOS_TIPOS, null, true)}</select></div>
        <div class="col-md-3"><label class="form-label" for="fd-desde">Desde</label><input class="form-control" type="date" id="fd-desde" name="desde"></div>
        <div class="col-md-2"><button class="btn btn-outline-primary w-100" type="submit">Filtrar</button></div>
      </form>
      <div id="lista-documentos">${cargando()}</div>`;

    const listar = async filtros => {
      const consulta = new URLSearchParams(Object.entries(filtros).filter(([, v]) => v)).toString();
      const documentos = await Api.get(`/api/pacientes/${uuid}/documentos${consulta ? '?' + consulta : ''}`);
      const lista = document.getElementById('lista-documentos');
      lista.innerHTML = tabla([
        { titulo: 'Fecha', html: d => esc(d.fechaHora || d.fechaDocumento) },
        { titulo: 'Tipo', html: d => `${esc(d.tipoDocumento)}${d.tipoNota ? ` <span class="text-body-secondary">(${esc(d.tipoNota)})</span>` : ''}${d.titulo ? `<div class="small">${esc(d.titulo)}</div>` : ''}` },
        { titulo: 'Origen', campo: 'moduloOrigen' },
        { titulo: 'Folio', campo: 'folioDocumento' },
        { titulo: 'Estado', html: d => badgeEstado(d.estado) + (d.addenda.length ? ` <span class="badge text-bg-light">${d.addenda.length} addenda</span>` : '') }
      ], documentos, { clic: true, vacio: 'Sin documentos visibles para su rol.' });
      lista.querySelectorAll('tbody tr').forEach(fila =>
        fila.addEventListener('click', () => (location.hash = `#/documentos/${documentos[fila.dataset.indice].folioDocumento}`)));
    };

    alEnviar(document.getElementById('form-filtro'), 'lista-documentos', listar);
    await listar({});
  }

  async function ver(folio) {
    render(cargando());
    let d;
    try {
      d = await Api.get(`/api/documentos-clinicos/${encodeURIComponent(folio)}`);
    } catch (error) {
      render(Ui.errorHtml(error));
      return;
    }
    const s = Api.sesion();
    const esAutor = d.autorPersonalUuid === s.personalUuid;
    const puedeEditar = d.estado === 'BORRADOR' && esAutor;

    render(`
      <nav aria-label="breadcrumb"><ol class="breadcrumb">
        <li class="breadcrumb-item"><a href="#/pacientes/${esc(d.pacienteUuid)}/documentos">Paciente</a></li>
        <li class="breadcrumb-item active" aria-current="page">${esc(d.folioDocumento)}</li></ol></nav>
      <div class="d-flex flex-wrap justify-content-between align-items-start gap-2 mb-3">
        <div><h1 class="h3 mb-1">${esc(d.tipoDocumento)} ${d.tipoNota ? `<small class="text-body-secondary">${esc(d.tipoNota)}</small>` : ''} ${badgeEstado(d.estado)}</h1>
          <div class="small text-body-secondary">${esc(d.fechaHora || d.fechaDocumento)} · origen ${esc(d.moduloOrigen)} (${esc(d.folioReferencia)}) ·
            autor <span class="uuid">${esc(d.autorPersonalUuid)}</span>${d.firmadoEn ? ` · firmado ${esc(d.firmadoEn)}` : ''}</div></div>
        <div class="d-flex gap-2">
          ${d.archivo ? '<button class="btn btn-outline-secondary" id="btn-archivo">Descargar archivo</button>' : ''}
          ${puedeEditar && puede('FIRMAR') ? '<button class="btn btn-success" id="btn-firmar">Firmar y cerrar</button>' : ''}
          ${d.estado === 'FIRMADO' && esAutor && puede('ADDENDUM_SOLICITAR') ? '<button class="btn btn-outline-primary" id="btn-addendum">Solicitar addendum</button>' : ''}
        </div>
      </div>
      <div id="error-documento"></div>
      ${d.titulo || d.folioOrden || d.referenciaImagenes ? `<dl class="row small">
        <dt class="col-sm-3">Título</dt><dd class="col-sm-9">${vacio(d.titulo)}</dd>
        <dt class="col-sm-3">Orden de origen</dt><dd class="col-sm-9">${vacio(d.folioOrden)}</dd>
        <dt class="col-sm-3">Imágenes (en Imagenología)</dt><dd class="col-sm-9">${referenciaImagenes(d.referenciaImagenes)}</dd></dl>` : ''}
      ${puedeEditar ? `
        <form id="form-borrador" class="mb-3">
          <label class="form-label" for="b-contenido">Contenido (borrador editable)</label>
          <textarea class="form-control codigo" id="b-contenido" name="contenido" rows="16">${esc(JSON.stringify(d.contenido, null, 2))}</textarea>
          <button class="btn btn-primary mt-2" type="submit">Guardar borrador</button>
        </form>` : `<h2 class="h6">Contenido</h2>${json(d.contenido)}`}
      ${d.archivo ? `<p class="small mt-2">Archivo: ${esc(d.archivo.nombre)} (${esc(d.archivo.tipoMime)}, ${Math.ceil(d.archivo.tamanoBytes / 1024)} KB) · SHA-256 <span class="uuid">${esc(d.archivo.sha256)}</span></p>` : ''}
      <h2 class="h6 mt-4">Addenda</h2>
      ${tabla([
        { titulo: 'Fecha', campo: 'fechaHora' }, { titulo: 'Texto', campo: 'texto' }, { titulo: 'Motivo', campo: 'motivo' },
        { titulo: 'Autorizó', html: a => `<span class="uuid">${esc(a.autorizadoPorPersonalUuid)}</span>` }
      ], d.addenda, { vacio: 'Sin addenda. El original nunca se modifica.' })}`);

    document.getElementById('btn-archivo')?.addEventListener('click', () =>
      Api.descargar(`/api/documentos-clinicos/${encodeURIComponent(folio)}/archivo`, d.archivo.nombre).catch(e => mostrarError('error-documento', e)));

    document.getElementById('btn-firmar')?.addEventListener('click', async () => {
      if (!confirm('Al firmar, la nota queda inalterable. ¿Continuar?')) return;
      try {
        await Api.post(`/api/documentos-clinicos/${encodeURIComponent(folio)}/firmar`);
        aviso('Documento firmado.');
        ver(folio);
      } catch (error) {
        mostrarError('error-documento', error);
      }
    });

    document.getElementById('btn-addendum')?.addEventListener('click', () => {
      const cuerpo = Ui.modal('Solicitar addendum', `
        <p class="small text-body-secondary">Lo autoriza el Responsable del expediente; después usted captura el texto.</p>
        <form id="form-solicitud"><label class="form-label" for="s-motivo">Motivo *</label>
        <textarea class="form-control" id="s-motivo" name="motivo" rows="3" required></textarea>
        <button class="btn btn-primary mt-3" type="submit">Enviar solicitud</button></form><div id="error-solicitud" class="mt-2"></div>`);
      alEnviar(cuerpo.querySelector('form'), 'error-solicitud', async datos => {
        await Api.post(`/api/documentos-clinicos/${encodeURIComponent(folio)}/addendum-solicitudes`, datos, 'addendumSolicitud');
        Ui.cerrarModal();
        aviso('Solicitud enviada al Responsable.');
      });
    });

    const formBorrador = document.getElementById('form-borrador');
    if (formBorrador) {
      alEnviar(formBorrador, 'error-documento', async datos => {
        await Api.put(`/api/documentos-clinicos/${encodeURIComponent(folio)}`,
          { tipoNota: d.tipoNota, fechaHora: d.fechaHora, contenido: leerJson(datos.contenido) }, 'documentoClinico');
        aviso('Borrador guardado.');
      });
    }
  }

  function leerJson(texto) {
    try {
      return JSON.parse(texto || '{}');
    } catch (error) {
      throw new Error(`El contenido no es JSON válido: ${error.message}`);
    }
  }

  function pestanaNuevo(uuid, destino) {
    const tipos = TIPOS_CLINICOS.filter(t => puede(t.permiso)).map(t => t.tipo);
    destino.innerHTML = `
      <p class="text-body-secondary">La nota se guarda como <strong>BORRADOR</strong>; al firmarla queda inalterable y se registran sus signos vitales y diagnósticos.</p>
      <form id="form-nota" class="card card-body"><div class="row g-3">
        <div class="col-md-4"><label class="form-label" for="n-tipo">Tipo de documento</label><select class="form-select" id="n-tipo" name="tipoDocumento">${opciones(tipos, tipos[0])}</select></div>
        <div class="col-md-4"><label class="form-label" for="n-nota">Tipo de nota</label><select class="form-select" id="n-nota" name="tipoNota">${opciones(TIPOS_NOTA, 'CONSULTA')}</select></div>
        <div class="col-md-4"><label class="form-label" for="n-fecha">Fecha y hora</label><input class="form-control" type="datetime-local" id="n-fecha" name="fechaHora" required value="${Ui.ahoraLocal()}"></div>
        <div class="col-12"><label class="form-label" for="n-contenido">Contenido</label>
          <textarea class="form-control codigo" id="n-contenido" name="contenido" rows="18"></textarea>
          <div class="form-text">JSON. Peso en (0, 700] kg y talla en (0, 300] cm; tensión arterial como "120/80". Deje en null lo que no aplique.</div></div>
      </div><div class="mt-3"><button class="btn btn-primary" type="submit">Guardar borrador</button></div></form>
      <div id="error-nota" class="mt-2"></div>`;

    const formulario = document.getElementById('form-nota');
    const ajustar = () => {
      const esNotaMedica = formulario.tipoDocumento.value === 'NOTA_MEDICA';
      formulario.tipoNota.disabled = !esNotaMedica;
      formulario.contenido.value = JSON.stringify(PLANTILLAS[formulario.tipoDocumento.value], null, 2);
    };
    formulario.tipoDocumento.addEventListener('change', ajustar);
    ajustar();

    alEnviar(formulario, 'error-nota', async datos => {
      const contenido = leerJson(datos.contenido);
      const { datos: creado } = await Api.post('/api/documentos-clinicos', {
        pacienteUuid: uuid,
        tipoDocumento: datos.tipoDocumento,
        tipoNota: datos.tipoDocumento === 'NOTA_MEDICA' ? datos.tipoNota : null,
        fechaHora: Ui.aFechaHora(datos.fechaHora),
        contenido
      }, 'documentoClinico');
      aviso(`Borrador ${creado.folioDocumento} guardado.`);
      location.hash = `#/documentos/${creado.folioDocumento}`;
    });
  }

  function pestanaAdjuntar(uuid, destino) {
    destino.innerHTML = `
      <form id="form-adjunto" class="card card-body"><div class="row g-3">
        <div class="col-md-4"><label class="form-label" for="ad-tipo">Tipo</label><select class="form-select" id="ad-tipo" name="tipoDocumento">${opciones(TIPOS_ADJUNTO, 'OTRO')}</select></div>
        <div class="col-md-3"><label class="form-label" for="ad-fecha">Fecha del documento</label><input class="form-control" type="date" id="ad-fecha" name="fechaDocumento" required value="${Ui.hoy()}"></div>
        <div class="col-md-5"><label class="form-label" for="ad-titulo">Título</label><input class="form-control" id="ad-titulo" name="titulo" required></div>
        <div class="col-md-4"><label class="form-label" for="ad-orden">Folio de la orden (opcional)</label><input class="form-control" id="ad-orden" name="folioOrden"></div>
        <div class="col-md-8"><label class="form-label" for="ad-archivo">Archivo (PDF, PNG o JPEG; máx. 10 MB)</label><input class="form-control" type="file" id="ad-archivo" accept="application/pdf,image/png,image/jpeg"></div>
        <div class="col-12"><label class="form-label" for="ad-contenido">Contenido / descripción (JSON)</label>
          <textarea class="form-control codigo" id="ad-contenido" name="contenido" rows="5">{\n  "descripcion": ""\n}</textarea></div>
      </div><div class="mt-3"><button class="btn btn-primary" type="submit">Adjuntar</button></div></form>
      <div id="error-adjunto" class="mt-2"></div>`;

    alEnviar(document.getElementById('form-adjunto'), 'error-adjunto', async datos => {
      const archivo = document.getElementById('ad-archivo').files[0];
      const cuerpo = {
        pacienteUuid: uuid, tipoDocumento: datos.tipoDocumento, fechaDocumento: datos.fechaDocumento, titulo: datos.titulo,
        folioOrden: datos.folioOrden, referenciaImagenes: null, contenido: leerJson(datos.contenido),
        archivo: archivo ? { nombre: archivo.name, tipoMime: archivo.type, contenidoBase64: await aBase64(archivo) } : null
      };
      const { datos: creado } = await Api.post('/api/documentos-adjuntos', cuerpo, 'documentoAdjunto');
      aviso(`Adjunto ${creado.folioDocumento} registrado.`);
      location.hash = `#/documentos/${creado.folioDocumento}`;
    });
  }

  const aBase64 = archivo => new Promise((resolver, rechazar) => {
    const lector = new FileReader();
    lector.onload = () => resolver(String(lector.result).split(',')[1]);
    lector.onerror = () => rechazar(new Error('No se pudo leer el archivo.'));
    lector.readAsDataURL(archivo);
  });

  /** Solicitudes de addendum del autor (CU-26): ver estado y capturar el texto cuando el Responsable autoriza. */
  async function misAddenda() {
    render(`<h1 class="h3">Mis solicitudes de addendum</h1><div id="error-addenda"></div><div id="lista-addenda">${cargando()}</div>`);
    const solicitudes = await Api.get('/api/addendum-solicitudes');
    const lista = document.getElementById('lista-addenda');
    lista.innerHTML = tabla([
      { titulo: 'Fecha', campo: 'creadoEn' },
      { titulo: 'Documento', html: s => `<a href="#/documentos/${esc(s.folioDocumento)}">${esc(s.folioDocumento)}</a>` },
      { titulo: 'Motivo', campo: 'motivo' },
      { titulo: 'Estado', html: s => badgeEstado(s.estado) + (s.motivoRechazo ? `<div class="small">${esc(s.motivoRechazo)}</div>` : '') },
      { titulo: '', html: s => (s.estado === 'AUTORIZADA' ? `<button class="btn btn-sm btn-primary" data-capturar="${esc(s.id)}">Capturar addendum</button>` : '') }
    ], solicitudes, { vacio: 'No tiene solicitudes.' });

    lista.querySelectorAll('[data-capturar]').forEach(boton => boton.addEventListener('click', () => {
      const cuerpo = Ui.modal('Capturar addendum', `
        <form><label class="form-label" for="ad-texto">Texto del addendum *</label>
        <textarea class="form-control" id="ad-texto" name="texto" rows="5" required></textarea>
        <button class="btn btn-primary mt-3" type="submit">Guardar addendum</button></form><div id="error-captura" class="mt-2"></div>`);
      alEnviar(cuerpo.querySelector('form'), 'error-captura', async datos => {
        await Api.post(`/api/addendum-solicitudes/${boton.dataset.capturar}/addendum`, datos, 'addendum');
        Ui.cerrarModal();
        aviso('Addendum agregado al documento.');
        misAddenda();
      });
    }));
  }

  return { pestanaDocumentos, pestanaNuevo, pestanaAdjuntar, ver, misAddenda };
})();
