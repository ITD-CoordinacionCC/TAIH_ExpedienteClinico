'use strict';

/** Vistas de gestión: Responsable del expediente (CU-18, 22, 24, 26, 28), reportes (CU-30) y respaldos (CU-23). */
const VistasGestion = (() => {
  const { esc, render, aviso, cargando, tabla, opciones, puede, alEnviar, mostrarError, badgeEstado } = Ui;

  const PESTANAS_RESPONSABLE = [
    ['addenda', 'Addenda', 'ADDENDUM_AUTORIZAR'],
    ['emergencias', 'Accesos de emergencia', 'EMERGENCIA_REVISAR'],
    ['pasivos', 'Activo / pasivo', 'CLASIFICAR'],
    ['depuracion', 'Depuración', 'DEPURAR'],
    ['solicitudes', 'Solicitudes de instancias', 'SOLICITUD_ATENDER']
  ];

  const REPORTES = {
    'expedientes-abiertos': 'Expedientes abiertos',
    'atenciones-por-servicio': 'Atenciones por servicio',
    'diagnosticos-frecuentes': 'Diagnósticos frecuentes',
    'expedientes-incompletos': 'Expedientes incompletos'
  };

  const uuidCorto = uuid => `<a class="uuid" href="#/pacientes/${esc(uuid)}">${esc(String(uuid).slice(0, 8))}…</a>`;

  /** Ejecuta una acción de un botón de tabla y recarga la pestaña; los errores van al contenedor indicado. */
  const accion = (contenedorError, fn, recargar) => async () => {
    try {
      await fn();
      recargar();
    } catch (error) {
      mostrarError(contenedorError, error);
    }
  };

  async function responsable(pestana) {
    const visibles = PESTANAS_RESPONSABLE.filter(([, , permiso]) => puede(permiso));
    const actual = visibles.find(([clave]) => clave === pestana) ? pestana : visibles[0]?.[0];
    render(`
      <h1 class="h3">Responsable del expediente</h1>
      <ul class="nav nav-tabs mb-3">${visibles.map(([clave, titulo]) => `
        <li class="nav-item"><a class="nav-link ${clave === actual ? 'active' : ''}" href="#/responsable/${clave}">${esc(titulo)}</a></li>`).join('')}</ul>
      <div id="error-gestion"></div>
      <div id="pestana">${cargando()}</div>`);

    const destino = document.getElementById('pestana');
    const recargar = () => responsable(actual);
    const vistas = { addenda, emergencias, pasivos, depuracion, solicitudes };
    try {
      await vistas[actual](destino, recargar);
    } catch (error) {
      mostrarError(destino, error);
    }
  }

  async function addenda(destino, recargar) {
    const lista = await Api.get('/api/addendum-solicitudes?estado=PENDIENTE');
    destino.innerHTML = `<p class="text-body-secondary">Solicitudes pendientes. El autor captura el texto después de la autorización.</p>` + tabla([
      { titulo: 'Fecha', campo: 'creadoEn' },
      { titulo: 'Documento', html: s => `<a href="#/documentos/${esc(s.folioDocumento)}">${esc(s.folioDocumento)}</a>` },
      { titulo: 'Solicita (autor)', html: s => `<span class="uuid">${esc(s.solicitadaPorPersonalUuid)}</span>` },
      { titulo: 'Motivo', campo: 'motivo' },
      { titulo: '', html: s => `<div class="btn-group btn-group-sm">
          <button class="btn btn-success" data-autorizar="${esc(s.id)}">Autorizar</button>
          <button class="btn btn-outline-danger" data-rechazar="${esc(s.id)}">Rechazar</button></div>` }
    ], lista, { vacio: 'No hay solicitudes pendientes.' });

    destino.querySelectorAll('[data-autorizar]').forEach(b => b.addEventListener('click',
      accion('error-gestion', () => Api.post(`/api/addendum-solicitudes/${b.dataset.autorizar}/autorizar`).then(() => aviso('Solicitud autorizada.')), recargar)));

    destino.querySelectorAll('[data-rechazar]').forEach(b => b.addEventListener('click', () => {
      const cuerpo = Ui.modal('Rechazar solicitud de addendum', `
        <form><label class="form-label" for="r-motivo">Motivo del rechazo *</label>
        <textarea class="form-control" id="r-motivo" name="motivoRechazo" rows="3" required></textarea>
        <button class="btn btn-danger mt-3" type="submit">Rechazar</button></form><div id="error-rechazo" class="mt-2"></div>`);
      alEnviar(cuerpo.querySelector('form'), 'error-rechazo', async datos => {
        await Api.post(`/api/addendum-solicitudes/${b.dataset.rechazar}/rechazar`, datos, 'solicitudAddendum');
        Ui.cerrarModal();
        aviso('Solicitud rechazada.');
        recargar();
      });
    }));
  }

  async function emergencias(destino, recargar) {
    const lista = await Api.get('/api/accesos-emergencia?estado=PENDIENTE');
    destino.innerHTML = `<p class="text-body-secondary">Accesos excepcionales pendientes de revisión. Vencen solos al llegar a su hora de expiración.</p>` + tabla([
      { titulo: 'Inicio', campo: 'inicio' },
      { titulo: 'Expira', html: a => `${esc(a.expiraEn)} ${a.vigente ? '<span class="badge text-bg-warning">vigente</span>' : '<span class="badge text-bg-secondary">vencido</span>'}` },
      { titulo: 'Paciente', html: a => uuidCorto(a.pacienteUuid) },
      { titulo: 'Solicitante', html: a => `<span class="uuid">${esc(a.personalUuid)}</span> <span class="small">${esc(a.rol)}</span>` },
      { titulo: 'Motivo', campo: 'motivo' },
      { titulo: '', html: a => `<button class="btn btn-sm btn-primary" data-revisar="${esc(a.id)}">Revisar</button>` }
    ], lista, { vacio: 'No hay accesos pendientes de revisión.' });

    destino.querySelectorAll('[data-revisar]').forEach(b => b.addEventListener('click', () => {
      const cuerpo = Ui.modal('Revisar acceso de emergencia', `
        <form><label class="form-label" for="e-comentario">Comentario de revisión</label>
        <textarea class="form-control" id="e-comentario" name="comentario" rows="3"></textarea>
        <button class="btn btn-primary mt-3" type="submit">Marcar como revisado</button></form><div id="error-revision" class="mt-2"></div>`);
      alEnviar(cuerpo.querySelector('form'), 'error-revision', async datos => {
        await Api.post(`/api/accesos-emergencia/${b.dataset.revisar}/revisar`, datos, 'accesoEmergencia');
        Ui.cerrarModal();
        aviso('Acceso revisado.');
        recargar();
      });
    }));
  }

  async function pasivos(destino, recargar) {
    const lista = await Api.get('/api/expedientes/propuesta-pasivos');
    destino.innerHTML = `<p class="text-body-secondary">Propuesta del sistema: expedientes activos sin actividad en el periodo configurado. Siguen siendo consultables; una nueva atención los vuelve a ACTIVO.</p>` +
      tabla([
        { titulo: '', html: (c, i) => `<input class="form-check-input" type="checkbox" checked data-uuid="${esc(c.pacienteUuid)}" aria-label="Seleccionar">` },
        { titulo: 'Expediente', html: c => `<a href="#/pacientes/${esc(c.pacienteUuid)}">${esc(c.numeroExpediente)}</a>` },
        { titulo: 'Paciente', campo: 'nombreCompleto' },
        { titulo: 'Última actividad', campo: 'ultimaActividad' },
        { titulo: 'Días sin actividad', campo: 'diasSinActividad' }
      ], lista, { vacio: 'No hay expedientes para proponer como pasivos.' }) +
      (lista.length ? '<button class="btn btn-primary" id="btn-clasificar">Pasar seleccionados a PASIVO</button>' : '');

    document.getElementById('btn-clasificar')?.addEventListener('click', accion('error-gestion', async () => {
      const pacientesUuid = [...destino.querySelectorAll('[data-uuid]:checked')].map(c => c.dataset.uuid);
      const { datos } = await Api.post('/api/expedientes/clasificar', { pacientesUuid }, 'clasificacion');
      aviso(`${datos.pasadosAPasivo} de ${datos.solicitados} expedientes pasaron a PASIVO.`);
    }, recargar));
  }

  async function depuracion(destino, recargar) {
    const lista = await Api.get('/api/depuraciones/candidatos');
    destino.innerHTML = `<p class="text-body-secondary">Expedientes con el plazo de conservación cumplido (NOM-004: 5 años desde el último acto médico). Con proceso legal abierto no se depura.</p>` + tabla([
      { titulo: 'Expediente', html: c => `<a href="#/pacientes/${esc(c.pacienteUuid)}">${esc(c.numeroExpediente)}</a>` },
      { titulo: 'Paciente', campo: 'nombreCompleto' },
      { titulo: 'Estado', html: c => badgeEstado(c.estadoExpediente) },
      { titulo: 'Último acto médico', campo: 'ultimaActividad' },
      { titulo: '', html: c => `<button class="btn btn-sm btn-outline-danger" data-depurar="${esc(c.pacienteUuid)}" data-numero="${esc(c.numeroExpediente)}">Autorizar depuración</button>` }
    ], lista, { vacio: 'No hay expedientes con plazo cumplido.' });

    destino.querySelectorAll('[data-depurar]').forEach(b => b.addEventListener('click', () => {
      const cuerpo = Ui.modal(`Depurar ${b.dataset.numero}`, `
        <form>
          <label class="form-label" for="d-decision">Decisión</label>
          <select class="form-select" id="d-decision" name="decision">${opciones(['ARCHIVO_HISTORICO', 'BAJA'], 'ARCHIVO_HISTORICO')}</select>
          <div class="form-check mt-3"><input class="form-check-input" type="checkbox" id="d-legal" name="procesoLegalAbierto">
            <label class="form-check-label" for="d-legal">Tiene proceso legal abierto</label></div>
          <p class="small text-body-secondary mt-2">Se genera un acta y el expediente queda EN_DEPURACION (consultable, no editable).</p>
          <button class="btn btn-danger" type="submit">Generar acta</button>
        </form><div id="error-depuracion" class="mt-2"></div>`);
      alEnviar(cuerpo.querySelector('form'), 'error-depuracion', async datos => {
        const { datos: acta } = await Api.post('/api/depuraciones', { pacienteUuid: b.dataset.depurar, ...datos }, 'depuracion');
        Ui.cerrarModal();
        aviso(`Acta ${acta.folioActa} generada.`);
        recargar();
      });
    }));
  }

  async function solicitudes(destino, recargar) {
    const lista = await Api.get('/api/solicitudes-instancia');
    destino.innerHTML = `
      <details class="card card-body mb-3"><summary class="fw-semibold">Registrar solicitud</summary>
        <form id="form-instancia" class="row g-3 mt-1">
          <div class="col-md-6"><label class="form-label" for="i-paciente">pacienteUuid *</label><input class="form-control uuid" id="i-paciente" name="pacienteUuid" required></div>
          <div class="col-md-3"><label class="form-label" for="i-fecha">Fecha de solicitud *</label><input class="form-control" type="date" id="i-fecha" name="fechaSolicitud" value="${Ui.hoy()}" required></div>
          <div class="col-md-6"><label class="form-label" for="i-nombre">Solicitante *</label><input class="form-control" id="i-nombre" name="nombre" required></div>
          <div class="col-md-6"><label class="form-label" for="i-institucion">Institución *</label><input class="form-control" id="i-institucion" name="institucion" required></div>
          <div class="col-12"><label class="form-label" for="i-fundamento">Fundamento legal</label>
            <textarea class="form-control" id="i-fundamento" name="fundamento" rows="2"></textarea>
            <div class="form-text">Sin fundamento la solicitud queda DEVUELTA.</div></div>
          <div class="col-12"><button class="btn btn-primary" type="submit">Registrar</button></div>
        </form><div id="error-instancia" class="mt-2"></div></details>` + tabla([
      { titulo: 'Folio', campo: 'folioSolicitud' },
      { titulo: 'Fecha', campo: 'fechaSolicitud' },
      { titulo: 'Paciente', html: s => uuidCorto(s.pacienteUuid) },
      { titulo: 'Solicitante', html: s => `${esc(s.solicitante?.nombre)}<div class="small text-body-secondary">${esc(s.solicitante?.institucion)}</div>` },
      { titulo: 'Fundamento', campo: 'fundamento' },
      { titulo: 'Estado', html: s => badgeEstado(s.estado) + (s.motivoResolucion ? `<div class="small">${esc(s.motivoResolucion)}</div>` : '') },
      { titulo: '', html: botonesSolicitud }
    ], lista, { vacio: 'No hay solicitudes registradas.' });

    alEnviar(document.getElementById('form-instancia'), 'error-instancia', async datos => {
      const { datos: creada } = await Api.post('/api/solicitudes-instancia', {
        pacienteUuid: datos.pacienteUuid, fechaSolicitud: datos.fechaSolicitud, fundamento: datos.fundamento,
        solicitante: { nombre: datos.nombre, institucion: datos.institucion }
      }, 'solicitudInstancia');
      aviso(`Solicitud ${creada.folioSolicitud} registrada (${creada.estado}).`);
      recargar();
    });

    destino.querySelectorAll('[data-resolver]').forEach(b => b.addEventListener('click', () => resolverSolicitud(lista[b.dataset.resolver], recargar)));
    destino.querySelectorAll('[data-copia]').forEach(b => b.addEventListener('click',
      accion('error-gestion', () => Api.post(`/api/solicitudes-instancia/${b.dataset.copia}/copia`).then(() => aviso('Copia en PDF generada y entrega registrada.')), recargar)));
    destino.querySelectorAll('[data-descargar]').forEach(b => b.addEventListener('click', () =>
      Api.descargar(`/api/solicitudes-instancia/${b.dataset.descargar}/copia`, `${b.dataset.folio}.pdf`).catch(e => mostrarError('error-gestion', e))));

    function botonesSolicitud(s) {
      const i = lista.indexOf(s);
      if (s.estado === 'REGISTRADA') return `<button class="btn btn-sm btn-primary" data-resolver="${i}">Resolver</button>`;
      if (s.estado === 'APROBADA') return `<button class="btn btn-sm btn-success" data-copia="${esc(s.id)}">Generar copia PDF</button>`;
      if (s.estado === 'ENTREGADA') return `<button class="btn btn-sm btn-outline-secondary" data-descargar="${esc(s.id)}" data-folio="${esc(s.entrega?.folioCopia || s.folioSolicitud)}">Descargar copia</button>`;
      return '';
    }
  }

  async function resolverSolicitud(solicitud, recargar) {
    const cuerpo = Ui.modal(`Resolver ${solicitud.folioSolicitud}`, cargando('Cargando documentos del paciente…'));
    let documentos = [];
    try {
      documentos = await Api.get(`/api/pacientes/${solicitud.pacienteUuid}/documentos`);
    } catch (error) {
      cuerpo.innerHTML = Ui.errorHtml(error);
      return;
    }
    cuerpo.innerHTML = `
      <form>
        <p class="small mb-2">Fundamento: ${esc(solicitud.fundamento)}</p>
        <fieldset class="mb-3"><legend class="fs-6">Documentos a incluir en la copia</legend>
          ${documentos.length ? documentos.map((d, i) => `
            <div class="form-check"><input class="form-check-input" type="checkbox" id="doc-${i}" value="${esc(d.folioDocumento)}" checked>
            <label class="form-check-label" for="doc-${i}">${esc(d.folioDocumento)} · ${esc(d.tipoDocumento)} · ${esc(d.fechaHora || d.fechaDocumento)}</label></div>`).join('')
            : '<p class="text-body-secondary small">El paciente no tiene documentos.</p>'}
        </fieldset>
        <label class="form-label" for="res-motivo">Motivo (obligatorio si se rechaza)</label>
        <textarea class="form-control" id="res-motivo" name="motivo" rows="2"></textarea>
        <div class="d-flex gap-2 mt-3">
          <button class="btn btn-success" type="submit" data-aprobar="true">Aprobar</button>
          <button class="btn btn-outline-danger" type="submit" data-aprobar="false">Rechazar</button>
        </div>
      </form><div id="error-resolver" class="mt-2"></div>`;

    const formulario = cuerpo.querySelector('form');
    formulario.addEventListener('submit', async evento => {
      evento.preventDefault();
      const aprobar = evento.submitter?.dataset.aprobar === 'true';
      const documentosIncluidos = [...formulario.querySelectorAll('input[type=checkbox]:checked')].map(c => c.value);
      try {
        await Api.post(`/api/solicitudes-instancia/${solicitud.id}/resolver`,
          { aprobar, motivo: formulario.motivo.value.trim() || null, documentosIncluidos: aprobar ? documentosIncluidos : [] }, 'solicitudInstancia');
        Ui.cerrarModal();
        aviso(aprobar ? 'Solicitud aprobada.' : 'Solicitud rechazada.');
        recargar();
      } catch (error) {
        mostrarError('error-resolver', error);
      }
    });
  }

  /** CU-30. Reportes agregados, exportables a CSV. */
  function reportes() {
    const inicioAnio = `${new Date().getFullYear()}-01-01`;
    render(`
      <h1 class="h3">Reportes</h1>
      <p class="text-body-secondary">Datos agregados, sin identidad de pacientes.</p>
      <form id="form-reporte" class="row g-2 align-items-end mb-3">
        <div class="col-md-4"><label class="form-label" for="rp-tipo">Reporte</label>
          <select class="form-select" id="rp-tipo" name="tipo">${Object.entries(REPORTES).map(([v, t]) => `<option value="${v}">${esc(t)}</option>`).join('')}</select></div>
        <div class="col-md-3"><label class="form-label" for="rp-desde">Desde</label><input class="form-control" type="date" id="rp-desde" name="desde" value="${inicioAnio}"></div>
        <div class="col-md-3"><label class="form-label" for="rp-hasta">Hasta</label><input class="form-control" type="date" id="rp-hasta" name="hasta" value="${Ui.hoy()}"></div>
        <div class="col-md-2"><button class="btn btn-primary w-100" type="submit">Generar</button></div>
      </form>
      <div id="resultado-reporte"></div>`);

    alEnviar(document.getElementById('form-reporte'), 'resultado-reporte', async datos => {
      const consulta = new URLSearchParams(Object.entries({ desde: datos.desde, hasta: datos.hasta }).filter(([, v]) => v)).toString();
      const reporte = await Api.get(`/api/reportes/${datos.tipo}${consulta ? '?' + consulta : ''}`);
      const destino = document.getElementById('resultado-reporte');
      destino.innerHTML = `
        <div class="d-flex justify-content-between align-items-center mb-2">
          <h2 class="h5 mb-0">${esc(REPORTES[reporte.tipo] || reporte.tipo)} · ${esc(reporte.desde)} a ${esc(reporte.hasta)} · total ${esc(reporte.total)}</h2>
          <button class="btn btn-sm btn-outline-secondary" id="btn-csv">Exportar CSV</button></div>` +
        tabla([{ titulo: 'Clave', campo: 'clave' }, { titulo: 'Descripción', campo: 'descripcion' }, { titulo: 'Total', campo: 'total' }],
          reporte.filas, { vacio: 'Sin datos en el periodo.' });
      document.getElementById('btn-csv').addEventListener('click', () => exportarCsv(reporte));
    });
  }

  function exportarCsv(reporte) {
    const celda = v => `"${String(v ?? '').replace(/"/g, '""')}"`;
    const lineas = [['clave', 'descripcion', 'total'], ...reporte.filas.map(f => [f.clave, f.descripcion, f.total])].map(l => l.map(celda).join(','));
    const url = URL.createObjectURL(new Blob(['﻿' + lineas.join('\r\n')], { type: 'text/csv;charset=utf-8' }));
    Object.assign(document.createElement('a'), { href: url, download: `${reporte.tipo}_${reporte.desde}_${reporte.hasta}.csv` }).click();
    setTimeout(() => URL.revokeObjectURL(url), 5000);
  }

  /** CU-23. Respaldos y restauración. */
  async function respaldos() {
    render(`
      <div class="d-flex justify-content-between align-items-center mb-3">
        <h1 class="h3 mb-0">Respaldos</h1>
        <button class="btn btn-primary" id="btn-respaldar">Generar respaldo</button></div>
      <p class="text-body-secondary">Los respaldos contienen datos de pacientes: se guardan fuera del repositorio. Tras restaurar se verifica la integridad (conteo y hash).</p>
      <div id="error-respaldos"></div><div id="lista-respaldos">${cargando()}</div>`);

    const boton = document.getElementById('btn-respaldar');
    boton.addEventListener('click', async () => {
      boton.disabled = true;
      try {
        const { datos } = await Api.post('/api/admin/respaldos');
        aviso(datos.estado === 'OK' ? 'Respaldo generado.' : `Respaldo fallido: ${datos.detalleError}`, datos.estado === 'OK' ? 'success' : 'danger');
        respaldos();
      } catch (error) {
        mostrarError('error-respaldos', error);
        boton.disabled = false;
      }
    });

    const lista = await Api.get('/api/admin/respaldos');
    const destino = document.getElementById('lista-respaldos');
    destino.innerHTML = tabla([
      { titulo: 'Fecha', campo: 'fecha' },
      { titulo: 'Tipo', campo: 'tipo' },
      { titulo: 'Estado', html: r => badgeEstado(r.estado) + (r.detalleError ? `<div class="small text-danger">${esc(r.detalleError)}</div>` : '') },
      { titulo: 'Tamaño', html: r => (r.tamanoBytes ? `${Math.ceil(r.tamanoBytes / 1024)} KB` : '—') },
      { titulo: 'SHA-256', html: r => `<span class="uuid small">${esc(String(r.sha256 || '').slice(0, 16))}</span>` },
      { titulo: 'Restaurado', html: r => (r.restauradoEn ? `${esc(r.restauradoEn)} ${badgeEstado(r.verificacionIntegridad)}` : '—') },
      { titulo: '', html: r => (r.estado === 'OK' ? `<button class="btn btn-sm btn-outline-danger" data-restaurar="${esc(r.id)}">Restaurar</button>` : '') }
    ], lista, { vacio: 'No hay respaldos.' });

    destino.querySelectorAll('[data-restaurar]').forEach(b => b.addEventListener('click', async () => {
      if (!confirm('La restauración reemplaza los datos actuales con los del respaldo. ¿Continuar?')) return;
      b.disabled = true;
      try {
        const { datos } = await Api.post(`/api/admin/respaldos/${b.dataset.restaurar}/restaurar`);
        aviso(`Restaurado. Verificación de integridad: ${datos.verificacionIntegridad}.`, datos.verificacionIntegridad === 'OK' ? 'success' : 'warning');
        respaldos();
      } catch (error) {
        mostrarError('error-respaldos', error);
        b.disabled = false;
      }
    }));
  }

  return { responsable, reportes, respaldos };
})();
