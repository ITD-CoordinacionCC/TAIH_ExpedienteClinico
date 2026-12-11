'use strict';

/**
 * Cliente de la API de Expediente Clínico.
 * - Envía y recibe el formato del contrato: { data: { type, attributes } } y { errors: [...] }.
 * - Con SSO (cfg.sso) el token se queda en el servidor de la página: aquí solo hay una cookie HttpOnly y las llamadas
 *   van a /api del mismo sitio. Sin SSO se usa un token de pruebas pegado a mano, solo en memoria de esta pestaña:
 *   nunca en localStorage ni sessionStorage ni en la URL (CLAUDE.md 14.5).
 */
const Api = (() => {
  const cfg = window.EXP_CONFIG || {};
  const sso = cfg.sso === true;
  const base = sso ? '' : (cfg.apiBaseUrl || `${location.protocol}//${location.hostname}:${cfg.puertoApi || 5104}`).replace(/\/$/, '');
  let tokenActual = null;
  let sesionSso = null;

  /** Error de la API con la lista de errores del contrato. */
  class ErrorApi extends Error {
    constructor(estado, errores) {
      super(errores.map(e => e.detail || e.title).join(' ') || `Error ${estado}`);
      this.estado = estado;
      this.errores = errores;
      this.codigo = errores[0]?.code;
    }
  }

  const token = () => tokenActual;

  /** Un claim puede venir como texto o como lista (14.2): siempre se lee completo. */
  const lista = valor => (Array.isArray(valor) ? valor : valor ? [valor] : []).map(String);

  function decodificar(jwt) {
    try {
      const carga = jwt.split('.')[1].replace(/-/g, '+').replace(/_/g, '/');
      const json = decodeURIComponent(atob(carga).split('').map(c => '%' + c.charCodeAt(0).toString(16).padStart(2, '0')).join(''));
      return JSON.parse(json);
    } catch {
      return null;
    }
  }

  /** Datos de la sesión actual (claims del token) o null si no hay sesión vigente. */
  function sesion() {
    const jwt = token();
    const datos = sso ? sesionSso : jwt && decodificar(jwt);
    if (!datos || (datos.exp && datos.exp * 1000 < Date.now())) {
      return null;
    }
    // Roles de Expediente: los que empiezan con EXP_, y el claim modulo debe contener EXP (14.2).
    const modulos = lista(datos.modulo);
    const roles = modulos.includes('EXP') ? lista(datos.rol).filter(r => r.startsWith('EXP_')) : [];
    return { roles, modulos, personalUuid: datos.personalUuid, sub: datos.sub, nombre: datos.nombre, expira: datos.exp ? new Date(datos.exp * 1000) : null };
  }

  function guardarToken(jwt) {
    const limpio = jwt.trim().replace(/^Bearer\s+/i, '');
    if (!decodificar(limpio)) {
      throw new Error('El texto no parece un JWT válido.');
    }
    tokenActual = limpio;
    const datos = sesion();
    if (!datos || datos.roles.length === 0) {
      tokenActual = null;
      throw new Error(datos ? 'El token no trae el módulo EXP con un rol EXP_* (Registro, Médico, Enfermería, Responsable o Administrador).'
        : 'El token está vencido.');
    }
  }

  const cerrarSesion = () => { tokenActual = null; sesionSso = null; };

  /** Con SSO pregunta al servidor de la página quién inició sesión. */
  async function cargarSesion() {
    if (!sso) return;
    const datos = await fetch('/sesion', { cache: 'no-store' }).then(r => r.json()).catch(() => null);
    sesionSso = datos?.autenticado ? datos : null;
  }

  /** Cierra la sesión en Expediente y en Seguridad. */
  function salir() {
    cerrarSesion();
    const formulario = Object.assign(document.createElement('form'), { method: 'post', action: '/sesion/salir' });
    document.body.append(formulario);
    formulario.submit();
  }

  const encabezadosAuth = () => sso ? { 'X-Expediente': '1' } : token() ? { Authorization: `Bearer ${token()}` } : {};

  /** Con SSO: hay sesión de Seguridad, aunque el usuario no tenga un rol EXP_*. */
  const autenticado = () => sesionSso !== null;

  async function solicitar(metodo, ruta, atributos, tipo) {
    const opciones = { method: metodo, headers: { Accept: 'application/json', ...encabezadosAuth() } };
    if (atributos !== undefined) {
      opciones.headers['Content-Type'] = 'application/json';
      opciones.body = JSON.stringify({ data: { type: tipo || 'peticion', attributes: atributos } });
    }

    let respuesta;
    try {
      respuesta = await fetch(base + ruta, opciones);
    } catch {
      throw new ErrorApi(0, [{ code: 'SIN_CONEXION', title: 'Sin conexión', detail: `No se pudo contactar la API en ${base || location.origin}. ¿Está corriendo?` }]);
    }

    const esJson = (respuesta.headers.get('content-type') || '').includes('json');
    const cuerpo = esJson ? await respuesta.json() : null;

    if (respuesta.status === 401) {
      cerrarSesion();
      window.dispatchEvent(new Event('sesion-expirada'));
    }
    if (!respuesta.ok) {
      throw new ErrorApi(respuesta.status, cuerpo?.errors || [{ code: 'ERROR', title: `Error ${respuesta.status}`, detail: respuesta.statusText }]);
    }
    return { estado: respuesta.status, datos: cuerpo?.data?.attributes };
  }

  /** Descarga un archivo (PDF, imagen). Usa el nombre de Content-Disposition si el navegador puede leerlo. */
  async function descargar(ruta, nombrePorDefecto) {
    const respuesta = await fetch(base + ruta, { headers: encabezadosAuth() });
    if (!respuesta.ok) {
      const cuerpo = (respuesta.headers.get('content-type') || '').includes('json') ? await respuesta.json() : null;
      throw new ErrorApi(respuesta.status, cuerpo?.errors || []);
    }
    const disposicion = respuesta.headers.get('content-disposition') || '';
    const nombre = /filename\*?=(?:UTF-8'')?"?([^";]+)"?/i.exec(disposicion)?.[1] || nombrePorDefecto;
    const url = URL.createObjectURL(await respuesta.blob());
    const enlace = Object.assign(document.createElement('a'), { href: url, download: decodeURIComponent(nombre) });
    enlace.click();
    setTimeout(() => URL.revokeObjectURL(url), 5000);
  }

  return {
    base,
    sso,
    cargarSesion,
    autenticado,
    salir,
    ErrorApi,
    sesion,
    guardarToken,
    cerrarSesion,
    descargar,
    get: ruta => solicitar('GET', ruta).then(r => r.datos),
    post: (ruta, atributos, tipo) => solicitar('POST', ruta, atributos ?? undefined, tipo),
    put: (ruta, atributos, tipo) => solicitar('PUT', ruta, atributos, tipo),
    patch: (ruta, atributos, tipo) => solicitar('PATCH', ruta, atributos, tipo)
  };
})();
