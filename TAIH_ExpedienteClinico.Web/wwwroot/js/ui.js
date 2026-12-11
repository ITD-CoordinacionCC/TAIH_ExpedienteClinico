'use strict';

/** Utilidades de interfaz: escape de HTML, avisos, modal, formularios y permisos por rol. */
const Ui = (() => {
  const contenido = () => document.getElementById('contenido');

  /** Escapa texto para insertarlo en HTML (todo dato de la API pasa por aquí). */
  const esc = valor => String(valor ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));

  const vacio = valor => (valor === null || valor === undefined || valor === '' ? '<span class="text-body-secondary">—</span>' : esc(valor));

  function render(html) {
    contenido().innerHTML = html;
    contenido().focus();
  }

  function aviso(mensaje, tipo = 'success') {
    const id = 'aviso-' + Date.now();
    document.getElementById('avisos').insertAdjacentHTML('beforeend', `
      <div id="${id}" class="toast align-items-center text-bg-${tipo} border-0" role="status" aria-live="polite">
        <div class="d-flex"><div class="toast-body">${esc(mensaje)}</div>
        <button type="button" class="btn-close btn-close-white me-2 m-auto" data-bs-dismiss="toast" aria-label="Cerrar"></button></div>
      </div>`);
    const elemento = document.getElementById(id);
    elemento.addEventListener('hidden.bs.toast', () => elemento.remove());
    new bootstrap.Toast(elemento, { delay: 4500 }).show();
  }

  /** Alerta con los errores del contrato ({ code, title, detail }). */
  function errorHtml(error) {
    const errores = error?.errores?.length ? error.errores : [{ code: 'ERROR', title: 'Error', detail: error?.message || String(error) }];
    return `<div class="alert alert-danger" role="alert"><ul class="mb-0 ps-3">${errores
      .map(e => `<li><strong>${esc(e.title)}</strong>${e.detail ? ': ' + esc(e.detail) : ''} <span class="badge text-bg-light">${esc(e.code)}</span></li>`)
      .join('')}</ul></div>`;
  }

  function mostrarError(destino, error) {
    const elemento = typeof destino === 'string' ? document.getElementById(destino) : destino;
    if (elemento) {
      elemento.innerHTML = errorHtml(error);
    } else {
      aviso(error.message, 'danger');
    }
  }

  const cargando = (texto = 'Cargando…') =>
    `<div class="d-flex align-items-center gap-2 text-body-secondary"><div class="spinner-border spinner-border-sm" role="status"></div>${esc(texto)}</div>`;

  let modalBs;
  function modal(titulo, cuerpoHtml) {
    document.getElementById('modal-titulo').textContent = titulo;
    document.getElementById('modal-cuerpo').innerHTML = cuerpoHtml;
    modalBs ??= new bootstrap.Modal(document.getElementById('modal'));
    modalBs.show();
    return document.getElementById('modal-cuerpo');
  }
  const cerrarModal = () => modalBs?.hide();

  /** Lee un formulario: inputs vacíos → null; checkboxes → bool; number → número. */
  function leerFormulario(formulario) {
    const datos = {};
    for (const campo of formulario.elements) {
      if (!campo.name || campo.disabled) continue;
      if (campo.type === 'checkbox') datos[campo.name] = campo.checked;
      else if (campo.type === 'number') datos[campo.name] = campo.value === '' ? null : Number(campo.value);
      else datos[campo.name] = campo.value.trim() === '' ? null : campo.value.trim();
    }
    return datos;
  }

  /** Envía un formulario con botón deshabilitado mientras espera; muestra errores en el contenedor indicado. */
  function alEnviar(formulario, contenedorError, accion) {
    formulario.addEventListener('submit', async evento => {
      evento.preventDefault();
      const boton = formulario.querySelector('[type=submit]');
      const errores = typeof contenedorError === 'string' ? document.getElementById(contenedorError) : contenedorError;
      if (errores) errores.innerHTML = '';
      boton && (boton.disabled = true);
      try {
        await accion(leerFormulario(formulario));
      } catch (error) {
        mostrarError(errores, error);
      } finally {
        boton && (boton.disabled = false);
      }
    });
  }

  /** input datetime-local ("2026-12-10T09:00") → contrato ("2026-12-10T09:00:00"). */
  const aFechaHora = valor => (valor && valor.length === 16 ? valor + ':00' : valor);
  const ahoraLocal = () => {
    const d = new Date();
    d.setMinutes(d.getMinutes() - d.getTimezoneOffset());
    return d.toISOString().slice(0, 16);
  };
  const hoy = () => ahoraLocal().slice(0, 10);

  const badgeEstado = estado => {
    const clases = {
      ACTIVO: 'success', PASIVO: 'secondary', BLOQUEADO: 'dark', EN_DEPURACION: 'warning',
      BORRADOR: 'warning', FIRMADO: 'success', REGISTRADO: 'info',
      PENDIENTE: 'warning', AUTORIZADA: 'primary', RECHAZADA: 'danger', CAPTURADA: 'success', REVISADO: 'success',
      REGISTRADA: 'info', APROBADA: 'primary', ENTREGADA: 'success', DEVUELTA: 'secondary', OK: 'success', FALLIDO: 'danger'
    };
    return `<span class="badge text-bg-${clases[estado] || 'light'}">${esc(estado)}</span>`;
  };

  const badgeGravedad = g => `<span class="badge text-bg-${{ GRAVE: 'danger', MODERADA: 'warning', LEVE: 'secondary' }[g] || 'light'}">${esc(g)}</span>`;

  const json = valor => `<pre class="json bg-body-secondary rounded p-2 mb-0">${esc(JSON.stringify(valor, null, 2))}</pre>`;

  function tabla(columnas, filas, opciones = {}) {
    if (!filas.length) return `<p class="text-body-secondary">${esc(opciones.vacio || 'Sin registros.')}</p>`;
    return `<div class="table-responsive"><table class="table table-sm table-hover align-middle ${opciones.clic ? 'tabla-clic' : ''}">
      <thead><tr>${columnas.map(c => `<th scope="col">${esc(c.titulo)}</th>`).join('')}</tr></thead>
      <tbody>${filas.map((f, i) => `<tr data-indice="${i}">${columnas.map(c => `<td>${c.html ? c.html(f) : vacio(f[c.campo])}</td>`).join('')}</tr>`).join('')}</tbody>
    </table></div>`;
  }

  function opciones(valores, seleccionado, conVacio = false) {
    return (conVacio ? '<option value="">—</option>' : '') +
      valores.map(v => `<option value="${esc(v)}" ${v === seleccionado ? 'selected' : ''}>${esc(v)}</option>`).join('');
  }

  /** Permisos por rol (tabla 6.2 de CLAUDE.md). Solo decide qué se muestra; la API vuelve a validar todo. */
  const PERMISOS = {
    EXP_REGISTRO: ['PACIENTE_BUSCAR', 'PACIENTE_CREAR', 'PACIENTE_EDITAR', 'FICHA_LEER', 'HISTORIAL_LEER', 'ADJUNTO_REGISTRAR', 'FALLECIMIENTO_REGISTRAR'],
    EXP_MEDICO: ['PACIENTE_BUSCAR', 'FICHA_LEER', 'HISTORIA_ESCRIBIR', 'NOTA_MEDICA_ESCRIBIR', 'CONSENTIMIENTO_REGISTRAR', 'ADJUNTO_REGISTRAR',
      'DOCUMENTO_LEER', 'RESUMEN_LEER', 'HISTORIAL_LEER', 'FIRMAR', 'ADDENDUM_SOLICITAR', 'EMERGENCIA_SOLICITAR', 'FALLECIMIENTO_REGISTRAR'],
    EXP_ENFERMERIA: ['PACIENTE_BUSCAR', 'NOTA_ENFERMERIA_ESCRIBIR', 'RESUMEN_LEER', 'DOCUMENTO_LEER', 'FIRMAR', 'ADDENDUM_SOLICITAR'],
    EXP_RESPONSABLE: ['PACIENTE_BUSCAR', 'FICHA_LEER', 'DOCUMENTO_LEER', 'CLASIFICAR', 'DEPURAR', 'ADDENDUM_AUTORIZAR', 'EMERGENCIA_REVISAR',
      'SOLICITUD_ATENDER', 'REPORTES'],
    EXP_ADMIN: ['RESPALDAR']
  };

  /** Unión de los permisos de todos los roles EXP_* del token. */
  const puede = (...permisos) => {
    const roles = Api.sesion()?.roles || [];
    return permisos.some(p => roles.some(rol => (PERMISOS[rol] || []).includes(p)));
  };

  const NOMBRES_ROL = {
    EXP_REGISTRO: 'Registro', EXP_MEDICO: 'Médico', EXP_ENFERMERIA: 'Enfermería', EXP_RESPONSABLE: 'Responsable del expediente', EXP_ADMIN: 'Administrador'
  };

  const nombreRoles = roles => (roles || []).map(r => NOMBRES_ROL[r] || r).join(' · ');

  return {
    esc, vacio, render, aviso, errorHtml, mostrarError, cargando, modal, cerrarModal, leerFormulario, alEnviar,
    aFechaHora, ahoraLocal, hoy, badgeEstado, badgeGravedad, json, tabla, opciones, puede, PERMISOS, NOMBRES_ROL, nombreRoles
  };
})();
