'use strict';

/** Enrutador por hash (#/ruta), menú según permisos del rol y manejo de la sesión. */
const App = (() => {
  const { esc, puede, render } = Ui;

  const MENU = [
    ['#/pacientes', 'Pacientes', 'PACIENTE_BUSCAR'],
    ['#/pacientes/nuevo', 'Abrir expediente', 'PACIENTE_CREAR'],
    ['#/addenda', 'Mis addenda', 'ADDENDUM_SOLICITAR'],
    ['#/responsable/addenda', 'Responsable', 'ADDENDUM_AUTORIZAR', 'EMERGENCIA_REVISAR', 'CLASIFICAR', 'DEPURAR', 'SOLICITUD_ATENDER'],
    ['#/reportes', 'Reportes', 'REPORTES'],
    ['#/admin', 'Respaldos', 'RESPALDAR']
  ];

  /** Rutas: patrón → [vista, permisos que la muestran (vacío = cualquier sesión)]. */
  const RUTAS = [
    [/^\/?$/, () => VistasPacientes.inicio()],
    [/^\/pacientes$/, () => VistasPacientes.buscar(), 'PACIENTE_BUSCAR'],
    [/^\/pacientes\/nuevo$/, () => VistasPacientes.nuevo(), 'PACIENTE_CREAR'],
    [/^\/pacientes\/([0-9a-f-]{36})(?:\/([a-z-]+))?$/, m => VistasPacientes.paciente(m[1], m[2])],
    [/^\/documentos\/([^/]+)$/, m => VistasDocumentos.ver(decodeURIComponent(m[1]))],
    [/^\/addenda$/, () => VistasDocumentos.misAddenda(), 'ADDENDUM_SOLICITAR'],
    [/^\/responsable(?:\/([a-z-]+))?$/, m => VistasGestion.responsable(m[1]), 'ADDENDUM_AUTORIZAR', 'EMERGENCIA_REVISAR', 'CLASIFICAR', 'DEPURAR', 'SOLICITUD_ATENDER'],
    [/^\/reportes$/, () => VistasGestion.reportes(), 'REPORTES'],
    [/^\/admin$/, () => VistasGestion.respaldos(), 'RESPALDAR']
  ];

  function pintarMenu() {
    const s = Api.sesion();
    const ruta = location.hash.split('?')[0];
    document.getElementById('menu-opciones').innerHTML = s
      ? MENU.filter(([, , ...permisos]) => puede(...permisos)).map(([href, titulo]) => `
          <li class="nav-item"><a class="nav-link ${ruta === href ? 'active' : ''}" href="${href}">${esc(titulo)}</a></li>`).join('')
      : '';
    document.getElementById('menu-sesion').innerHTML = s
      ? `<span title="personalUuid ${esc(s.personalUuid || '')}">${esc([s.nombre, Ui.nombreRoles(s.roles)].filter(Boolean).join(' · '))}</span>
         <button class="btn btn-sm btn-outline-light" id="btn-salir">Salir</button>`
      : '';
    document.getElementById('btn-salir')?.addEventListener('click', () => {
      if (Api.sso) {
        Api.salir();
        return;
      }
      Api.cerrarSesion();
      location.hash = '#/login';
      navegar();
    });
  }

  async function navegar() {
    const ruta = (location.hash.replace(/^#/, '') || '/').split('?')[0];
    bootstrap.Modal.getInstance(document.getElementById('modal'))?.hide();
    pintarMenu();

    if (!Api.sesion()?.roles.length) {
      VistasPacientes.login();
      return;
    }
    if (ruta === '/login') {
      location.hash = '#/';
      return;
    }

    for (const [patron, vista, ...permisos] of RUTAS) {
      const coincidencia = patron.exec(ruta);
      if (!coincidencia) continue;
      if (permisos.length && !puede(...permisos)) {
        render('<div class="alert alert-warning">Su rol no tiene permiso para esta sección.</div>');
        return;
      }
      try {
        await vista(coincidencia);
      } catch (error) {
        render(Ui.errorHtml(error));
      }
      return;
    }
    render('<div class="alert alert-secondary">Página no encontrada. <a href="#/">Ir al inicio</a></div>');
  }

  /** Tras guardar el token: se queda en la ruta pedida o va al inicio (hashchange navega solo si el hash cambia). */
  function sesionIniciada() {
    if (location.hash.startsWith('#/login')) {
      location.hash = '#/';
    } else {
      navegar();
    }
  }

  window.addEventListener('hashchange', navegar);
  window.addEventListener('sesion-expirada', () => {
    Ui.aviso('La sesión expiró. Inicie sesión de nuevo.', 'warning');
    // Después de que la vista que hizo la llamada termine de mostrar su error.
    setTimeout(navegar, 0);
  });
  document.addEventListener('DOMContentLoaded', async () => {
    await Api.cargarSesion();
    navegar();
  });

  return { sesionIniciada, navegar };
})();
