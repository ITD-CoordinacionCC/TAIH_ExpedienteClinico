'use strict';

/** Vistas: inicio de sesión, búsqueda y alta de pacientes, y la página del paciente con sus pestañas. */
const VistasPacientes = (() => {
  const { esc, vacio, render, aviso, cargando, tabla, opciones, puede, alEnviar, mostrarError, badgeEstado, badgeGravedad } = Ui;

  const ERRORES_INICIO = {
    'sin-rol': 'Su usuario no tiene un rol en Expediente Clínico. Solicítelo a Seguridad Informática.',
    'sin-seguridad': 'Seguridad no está disponible en este momento. Inténtelo más tarde.',
    'inicio-sesion': 'No se pudo completar el inicio de sesión con Seguridad. Inténtelo de nuevo.'
  };

  function login() {
    if (Api.sso) {
      const motivo = new URLSearchParams(location.search).get('error');
      const error = ERRORES_INICIO[motivo];
      // En Seguridad hay una sesión abierta sin rol aquí: sin salir de ella, volvería a rechazarlo.
      const conSesion = Api.autenticado() || motivo === 'sin-rol';
      render(`
        <div class="row justify-content-center"><div class="col-lg-5">
          <div class="card"><div class="card-body text-center p-4">
            <h1 class="h3 mb-3">Expediente Clínico</h1>
            ${error || conSesion ? `<div class="alert alert-warning text-start">${esc(error || ERRORES_INICIO['sin-rol'])}</div>` : ''}
            <p class="text-body-secondary">Entre con su usuario del hospital. La contraseña se escribe en la página de Seguridad.</p>
            <a class="btn btn-primary btn-lg" href="/sesion/entrar">Iniciar sesión</a>
            ${conSesion ? '<button class="btn btn-link d-block mx-auto mt-2" id="btn-otra-cuenta">Salir y usar otra cuenta</button>' : ''}
          </div></div>
        </div></div>`);
      document.getElementById('btn-otra-cuenta')?.addEventListener('click', Api.salir);
      return;
    }
    render(`
      <div class="row justify-content-center"><div class="col-lg-7">
        <h1 class="h3 mb-3">Iniciar sesión</h1>
        <div class="card"><div class="card-body">
          <form id="form-token">
            <label class="form-label" for="token">Token JWT emitido por Seguridad</label>
            <textarea class="form-control codigo" id="token" name="token" rows="4" required placeholder="eyJhbGciOiJSUzI1NiIs..."></textarea>
            <div class="form-text">El token se guarda solo en la memoria de esta pestaña: al recargar o cerrar la página hay que volver a pegarlo.
              El inicio de sesión con Seguridad se activa al configurar <span class="codigo">SEG_CLIENT_SECRET</span>.</div>
            <button class="btn btn-primary mt-3" type="submit">Entrar</button>
          </form>
          <div id="error-token" class="mt-2"></div>
        </div></div>
        <p class="small text-body-secondary mt-3">API: <span class="uuid">${esc(Api.base)}</span></p>
      </div></div>`);

    alEnviar(document.getElementById('form-token'), 'error-token', async datos => {
      Api.guardarToken(datos.token || '');
      App.sesionIniciada();
    });
  }

  function inicio() {
    const s = Api.sesion();
    const tarjetas = [
      ['PACIENTE_BUSCAR', '#/pacientes', 'Buscar paciente', 'Por CURP, número de expediente, afiliación o nombre.'],
      ['PACIENTE_CREAR', '#/pacientes/nuevo', 'Abrir expediente', 'Valida derechohabiencia con Trabajo Social y abre el expediente.'],
      ['ADDENDUM_SOLICITAR', '#/addenda', 'Mis solicitudes de addendum', 'Correcciones de notas firmadas.'],
      ['ADDENDUM_AUTORIZAR', '#/responsable/addenda', 'Responsable del expediente', 'Addenda, emergencias, pasivos, depuración y solicitudes de instancias.'],
      ['REPORTES', '#/reportes', 'Reportes', 'Datos agregados sin identidad de pacientes.'],
      ['RESPALDAR', '#/admin', 'Respaldos', 'Generar, listar y restaurar respaldos de la base.']
    ].filter(([permiso]) => puede(permiso));

    render(`
      <h1 class="h3">Hola, ${esc(Ui.nombreRoles(s.roles))}</h1>
      <p class="text-body-secondary">Módulo Expediente Clínico · Hospitalin TAI</p>
      <div class="row g-3">${tarjetas.map(([, href, titulo, texto]) => `
        <div class="col-md-6 col-lg-4"><a class="card h-100 text-decoration-none" href="${href}"><div class="card-body">
          <h2 class="h5">${esc(titulo)}</h2><p class="mb-0 text-body-secondary">${esc(texto)}</p></div></a></div>`).join('')}
      </div>`);
  }

  async function buscar() {
    const parametros = new URLSearchParams(location.hash.split('?')[1] || '');
    render(`
      <div class="d-flex justify-content-between align-items-center mb-3">
        <h1 class="h3 mb-0">Buscar paciente</h1>
        ${puede('PACIENTE_CREAR') ? '<a class="btn btn-primary" href="#/pacientes/nuevo">Abrir expediente</a>' : ''}
      </div>
      <form id="form-buscar" class="card card-body mb-3"><div class="row g-2">
        <div class="col-md-3"><label class="form-label" for="b-curp">CURP</label><input class="form-control text-uppercase" id="b-curp" name="curp" maxlength="18" value="${esc(parametros.get('curp'))}"></div>
        <div class="col-md-3"><label class="form-label" for="b-exp">Número de expediente</label><input class="form-control" id="b-exp" name="numeroExpediente" placeholder="EXP-2026-000001" value="${esc(parametros.get('numeroExpediente'))}"></div>
        <div class="col-md-2"><label class="form-label" for="b-af">Afiliación</label><input class="form-control" id="b-af" name="numeroAfiliacion" value="${esc(parametros.get('numeroAfiliacion'))}"></div>
        <div class="col-md-4"><label class="form-label" for="b-nombre">Nombre (mín. 3 letras)</label><input class="form-control" id="b-nombre" name="nombre" value="${esc(parametros.get('nombre'))}"></div>
      </div><div class="mt-3"><button class="btn btn-primary" type="submit">Buscar</button></div></form>
      <div id="resultados"></div>`);

    const formulario = document.getElementById('form-buscar');
    alEnviar(formulario, 'resultados', async datos => {
      const consulta = new URLSearchParams(Object.entries(datos).filter(([, v]) => v)).toString();
      history.replaceState(null, '', `#/pacientes?${consulta}`);
      await mostrarResultados(consulta);
    });
    if ([...parametros.values()].some(Boolean)) {
      await mostrarResultados(parametros.toString());
    }
  }

  async function mostrarResultados(consulta) {
    const destino = document.getElementById('resultados');
    destino.innerHTML = cargando('Buscando…');
    try {
      const pacientes = await Api.get(`/api/pacientes?${consulta}`);
      destino.innerHTML = tabla([
        { titulo: 'Nombre', campo: 'nombreCompleto' },
        { titulo: 'Expediente', campo: 'numeroExpediente' },
        { titulo: 'CURP', campo: 'curp' },
        { titulo: 'Nacimiento', campo: 'fechaNacimiento' },
        { titulo: 'Sexo', campo: 'sexo' }
      ], pacientes, { clic: true, vacio: 'No se encontraron pacientes.' });
      destino.querySelectorAll('tbody tr').forEach(fila =>
        fila.addEventListener('click', () => (location.hash = `#/pacientes/${pacientes[fila.dataset.indice].pacienteUuid}`)));
    } catch (error) {
      mostrarError(destino, error);
    }
  }

  function camposIdentidad(p = {}) {
    return `
      <div class="col-md-4"><label class="form-label" for="f-nombre">Nombre *</label><input class="form-control" id="f-nombre" name="nombre" required value="${esc(p.nombre)}"></div>
      <div class="col-md-4"><label class="form-label" for="f-ap">Apellido paterno *</label><input class="form-control" id="f-ap" name="apellidoPaterno" required value="${esc(p.apellidoPaterno)}"></div>
      <div class="col-md-4"><label class="form-label" for="f-am">Apellido materno</label><input class="form-control" id="f-am" name="apellidoMaterno" value="${esc(p.apellidoMaterno)}"></div>
      <div class="col-md-3"><label class="form-label" for="f-nac">Fecha de nacimiento *</label><input class="form-control" type="date" id="f-nac" name="fechaNacimiento" required value="${esc(p.fechaNacimiento)}"></div>
      <div class="col-md-3"><label class="form-label" for="f-sexo">Sexo *</label><select class="form-select" id="f-sexo" name="sexo" required>${opciones(['F', 'M'], p.sexo)}</select></div>
      <div class="col-md-3"><label class="form-label" for="f-grupo">Grupo sanguíneo</label><select class="form-select" id="f-grupo" name="grupoSanguineo">${opciones(['A', 'B', 'AB', 'O'], p.grupoSanguineo, true)}</select></div>
      <div class="col-md-3"><label class="form-label" for="f-rh">Rh</label><select class="form-select" id="f-rh" name="rh">${opciones(['POSITIVO', 'NEGATIVO'], p.rh, true)}</select></div>`;
  }

  /** Identidad completa para un paciente provisional (15.5). Si la CURP ya tiene expediente, la API responde 409. */
  function camposIdentificar(p = {}) {
    return `
      <div class="col-12"><div class="alert alert-info small mb-0">Paciente no identificado${p.descripcion ? `: ${esc(p.descripcion)}` : ''}
        ${p.edadAproximadaAnios != null ? ` (edad aproximada ${esc(p.edadAproximadaAnios)} años)` : ''}.
        Si la CURP ya tiene otro expediente no se fusionan: avise al Responsable del expediente.</div></div>
      <div class="col-md-4"><label class="form-label" for="i-nombre">Nombre *</label><input class="form-control" id="i-nombre" name="nombre" required></div>
      <div class="col-md-4"><label class="form-label" for="i-ap">Apellido paterno *</label><input class="form-control" id="i-ap" name="apellidoPaterno" required></div>
      <div class="col-md-4"><label class="form-label" for="i-am">Apellido materno</label><input class="form-control" id="i-am" name="apellidoMaterno"></div>
      <div class="col-md-4"><label class="form-label" for="i-curp">CURP *</label><input class="form-control text-uppercase" id="i-curp" name="curp" required maxlength="18" minlength="18"></div>
      <div class="col-md-4"><label class="form-label" for="i-nac">Fecha de nacimiento *</label><input class="form-control" type="date" id="i-nac" name="fechaNacimiento" required></div>
      <div class="col-md-4"><label class="form-label" for="i-sexo">Sexo *</label><select class="form-select" id="i-sexo" name="sexo" required>${opciones(['F', 'M'], p.sexo)}</select></div>`;
  }

  function camposContacto(p = {}) {
    const d = p.domicilio || {};
    const r = p.personaResponsable || {};
    return `
      <div class="col-12"><h2 class="h6 mt-2">Domicilio (solo lo ve Expediente)</h2></div>
      <div class="col-md-4"><label class="form-label" for="d-calle">Calle</label><input class="form-control" id="d-calle" name="calle" value="${esc(d.calle)}"></div>
      <div class="col-md-2"><label class="form-label" for="d-num">Número</label><input class="form-control" id="d-num" name="numero" value="${esc(d.numero)}"></div>
      <div class="col-md-3"><label class="form-label" for="d-col">Colonia</label><input class="form-control" id="d-col" name="colonia" value="${esc(d.colonia)}"></div>
      <div class="col-md-3"><label class="form-label" for="d-cp">Código postal</label><input class="form-control" id="d-cp" name="codigoPostal" value="${esc(d.codigoPostal)}"></div>
      <div class="col-md-6"><label class="form-label" for="d-mun">Municipio</label><input class="form-control" id="d-mun" name="municipio" value="${esc(d.municipio)}"></div>
      <div class="col-md-6"><label class="form-label" for="d-edo">Estado</label><input class="form-control" id="d-edo" name="estado" value="${esc(d.estado)}"></div>
      <div class="col-12"><h2 class="h6 mt-2">Persona responsable</h2></div>
      <div class="col-md-5"><label class="form-label" for="r-nombre">Nombre</label><input class="form-control" id="r-nombre" name="responsableNombre" value="${esc(r.nombre)}"></div>
      <div class="col-md-3"><label class="form-label" for="r-par">Parentesco</label><input class="form-control" id="r-par" name="responsableParentesco" value="${esc(r.parentesco)}"></div>
      <div class="col-md-4"><label class="form-label" for="r-tel">Teléfono (10 dígitos)</label><input class="form-control" id="r-tel" name="responsableTelefono" pattern="\\d{10}" value="${esc(r.telefono)}"></div>`;
  }

  /** Agrupa los campos planos del formulario en domicilio y personaResponsable. */
  function agrupar(datos) {
    const domicilio = { calle: datos.calle, numero: datos.numero, colonia: datos.colonia, municipio: datos.municipio, estado: datos.estado, codigoPostal: datos.codigoPostal };
    const responsable = { nombre: datos.responsableNombre, parentesco: datos.responsableParentesco, telefono: datos.responsableTelefono };
    ['calle', 'numero', 'colonia', 'municipio', 'estado', 'codigoPostal', 'responsableNombre', 'responsableParentesco', 'responsableTelefono'].forEach(c => delete datos[c]);
    datos.domicilio = Object.values(domicilio).some(Boolean) ? domicilio : null;
    datos.personaResponsable = responsable.nombre ? responsable : null;
    return datos;
  }

  function nuevo() {
    render(`
      <h1 class="h3">Abrir expediente</h1>
      <p class="text-body-secondary">Se consulta la derechohabiencia con Trabajo Social antes de abrir (CU-01). Solo se rechaza una CURP repetida.</p>
      <form id="form-nuevo" class="card card-body"><div class="row g-3">
        <div class="col-md-4"><label class="form-label" for="f-curp">CURP *</label><input class="form-control text-uppercase" id="f-curp" name="curp" required maxlength="18" minlength="18"></div>
        <div class="col-md-4"><label class="form-label" for="f-af">Número de afiliación</label><input class="form-control" id="f-af" name="numeroAfiliacion"></div>
        <div class="col-md-4"></div>
        ${camposIdentidad()}
        <div class="col-md-4"><label class="form-label" for="f-tel">Teléfono (10 dígitos)</label><input class="form-control" id="f-tel" name="telefono" pattern="\\d{10}"></div>
        <div class="col-md-8"><label class="form-label" for="f-correo">Correo</label><input class="form-control" type="email" id="f-correo" name="correo"></div>
        ${camposContacto()}
        <input type="hidden" name="continuarSinValidar" value="">
      </div><div class="mt-3"><button class="btn btn-primary" type="submit">Abrir expediente</button></div></form>
      <div id="error-nuevo" class="mt-3"></div>`);

    const formulario = document.getElementById('form-nuevo');
    let continuarSinValidar = false;
    alEnviar(formulario, 'error-nuevo', async datos => {
      datos.curp = (datos.curp || '').toUpperCase();
      datos.continuarSinValidar = continuarSinValidar;
      try {
        const { datos: abierto } = await Api.post('/api/pacientes', agrupar(datos), 'paciente');
        aviso(`Expediente ${abierto.numeroExpediente} abierto${abierto.derechohabienciaValidada ? '' : ' (derechohabiencia pendiente de validar)'}.`);
        location.hash = `#/pacientes/${abierto.pacienteUuid}`;
      } catch (error) {
        if (error.codigo === 'DERECHOHABIENCIA_NO_DISPONIBLE') {
          document.getElementById('error-nuevo').innerHTML = Ui.errorHtml(error) + `
            <button class="btn btn-warning" id="btn-continuar">Continuar sin validar (queda pendiente)</button>`;
          document.getElementById('btn-continuar').addEventListener('click', () => {
            continuarSinValidar = true;
            formulario.requestSubmit();
          });
          return;
        }
        if (error.codigo === 'EXPEDIENTE_DUPLICADO') {
          document.getElementById('error-nuevo').innerHTML = Ui.errorHtml(error) +
            `<a class="btn btn-outline-primary" href="#/pacientes?curp=${encodeURIComponent(datos.curp)}">Ver el expediente existente</a>`;
          return;
        }
        throw error;
      }
    });
  }

  // ---------- Página del paciente ----------

  const PESTANAS = [
    { id: 'resumen', titulo: 'Resumen y alertas', permisos: ['RESUMEN_LEER'] },
    { id: 'ficha', titulo: 'Ficha', permisos: ['FICHA_LEER'] },
    { id: 'documentos', titulo: 'Documentos', permisos: ['DOCUMENTO_LEER'] },
    { id: 'nuevo-documento', titulo: 'Nueva nota', permisos: ['HISTORIA_ESCRIBIR', 'NOTA_MEDICA_ESCRIBIR', 'NOTA_ENFERMERIA_ESCRIBIR', 'CONSENTIMIENTO_REGISTRAR'] },
    { id: 'adjuntar', titulo: 'Adjuntar', permisos: ['ADJUNTO_REGISTRAR'] },
    { id: 'alergias', titulo: 'Alergias', permisos: ['HISTORIA_ESCRIBIR'] },
    { id: 'cronicos', titulo: 'Diagnósticos', permisos: ['NOTA_MEDICA_ESCRIBIR'] },
    { id: 'historial', titulo: 'Historial de atenciones', permisos: ['HISTORIAL_LEER'] },
    { id: 'emergencia', titulo: 'Acceso de emergencia', permisos: ['EMERGENCIA_SOLICITAR'] },
    { id: 'fallecimiento', titulo: 'Fallecimiento', permisos: ['FALLECIMIENTO_REGISTRAR'] }
  ];

  async function paciente(uuid, pestana) {
    const visibles = PESTANAS.filter(p => puede(...p.permisos));
    const activa = visibles.find(p => p.id === pestana) || visibles[0];

    render(`
      <div id="encabezado-paciente" class="mb-3">${cargando()}</div>
      <ul class="nav nav-tabs mb-3 flex-wrap">${visibles.map(p => `
        <li class="nav-item"><a class="nav-link ${p === activa ? 'active' : ''}" ${p === activa ? 'aria-current="page"' : ''} href="#/pacientes/${esc(uuid)}/${p.id}">${esc(p.titulo)}</a></li>`).join('')}
      </ul>
      <div id="pestana"></div>`);

    encabezado(uuid);
    if (!activa) {
      document.getElementById('pestana').innerHTML = '<p class="text-body-secondary">Su rol no tiene vistas sobre este paciente.</p>';
      return;
    }
    const destino = document.getElementById('pestana');
    destino.innerHTML = cargando();
    try {
      await ({
        resumen: pestanaResumen, ficha: pestanaFicha, historial: pestanaHistorial, alergias: pestanaAlergias, cronicos: pestanaCronicos,
        emergencia: pestanaEmergencia, fallecimiento: pestanaFallecimiento,
        documentos: VistasDocumentos.pestanaDocumentos, 'nuevo-documento': VistasDocumentos.pestanaNuevo, adjuntar: VistasDocumentos.pestanaAdjuntar
      }[activa.id])(uuid, destino);
    } catch (error) {
      mostrarError(destino, error);
    }
  }

  async function encabezado(uuid) {
    const destino = document.getElementById('encabezado-paciente');
    try {
      // Ficha si el rol la puede leer; si no (Enfermería), el resumen trae lo indispensable.
      const datos = puede('FICHA_LEER')
        ? await Api.get(`/api/pacientes/${uuid}`)
        : await Api.get(`/api/pacientes/${uuid}/resumen-clinico`);
      const nombre = datos.nombre ? [datos.nombre, datos.apellidoPaterno, datos.apellidoMaterno].filter(Boolean).join(' ') : 'Paciente';
      destino.innerHTML = `
        <h1 class="h3 mb-1">${esc(nombre)} ${datos.fallecido ? '<span class="badge text-bg-dark">Fallecido</span>' : ''}
          ${datos.estadoExpediente ? badgeEstado(datos.estadoExpediente) : ''}</h1>
        <div class="text-body-secondary small">${datos.numeroExpediente ? `Expediente <strong>${esc(datos.numeroExpediente)}</strong> · CURP ${vacio(datos.curp)} · ` : ''}
          Nacimiento ${vacio(datos.fechaNacimiento)} · Sexo ${vacio(datos.sexo)} · <span class="uuid">${esc(uuid)}</span></div>
        ${datos.identidadProvisional ? `<div class="alert alert-info py-1 px-2 mt-2 mb-0 small">Paciente no identificado${datos.descripcion ? `: ${esc(datos.descripcion)}` : ''}.
          Registro completa la identidad en la pestaña Ficha.</div>` : ''}
        ${datos.derechohabienciaValidada === false ? '<div class="alert alert-warning py-1 px-2 mt-2 mb-0 small">Derechohabiencia pendiente de validar.</div>' : ''}`;
    } catch (error) {
      mostrarError(destino, error);
    }
  }

  async function pestanaResumen(uuid, destino) {
    const r = await Api.get(`/api/pacientes/${uuid}/resumen-clinico`);
    const graves = r.alergias.filter(a => a.gravedad === 'GRAVE');
    destino.innerHTML = `
      ${graves.length ? `<div class="alert alert-danger alerta-grave" role="alert"><strong>ALERGIAS GRAVES:</strong> ${graves.map(a => esc(a.sustancia)).join(', ')}</div>` : ''}
      ${r.fallecido ? '<div class="alert alert-dark">Paciente fallecido: no se aceptan nuevas atenciones.</div>' : ''}
      <div class="row g-3">
        <div class="col-md-6 col-lg-3"><div class="card h-100"><div class="card-body"><div class="text-body-secondary small">Edad</div><div class="fs-4">${r.edadAnios == null ? '—' : `${r.edadAproximada ? 'aprox. ' : ''}${esc(r.edadAnios)} años`}</div></div></div></div>
        <div class="col-md-6 col-lg-3"><div class="card h-100"><div class="card-body"><div class="text-body-secondary small">Grupo y Rh</div><div class="fs-4">${vacio(r.grupoSanguineo)} ${vacio(r.rh)}</div></div></div></div>
        <div class="col-md-6 col-lg-3"><div class="card h-100"><div class="card-body"><div class="text-body-secondary small">Peso / talla</div>
          <div class="fs-4">${r.pesoKg ?? '—'} kg · ${r.tallaCm ?? '—'} cm</div><div class="small text-body-secondary">${vacio(r.fechaMedicionPeso)}</div></div></div></div>
        <div class="col-md-6 col-lg-3"><div class="card h-100"><div class="card-body"><div class="text-body-secondary small">Última atención</div>
          <div class="fs-5">${r.ultimaAtencion ? `${esc(r.ultimaAtencion.fecha)} · ${esc(r.ultimaAtencion.moduloOrigen)}` : '—'}</div></div></div></div>
      </div>
      <div class="row g-3 mt-1">
        <div class="col-lg-4"><h2 class="h6">Alergias activas</h2>${tabla([
          { titulo: 'Sustancia', campo: 'sustancia' }, { titulo: 'Reacción', campo: 'reaccion' }, { titulo: 'Gravedad', html: a => badgeGravedad(a.gravedad) }
        ], r.alergias, { vacio: 'Sin alergias registradas.' })}</div>
        <div class="col-lg-4"><h2 class="h6">Padecimientos crónicos</h2>${tabla([
          { titulo: 'CIE-10', campo: 'codigoCie10' }, { titulo: 'Descripción', campo: 'descripcion' }
        ], r.padecimientosCronicos, { vacio: 'Sin padecimientos crónicos.' })}</div>
        <div class="col-lg-4"><h2 class="h6">Diagnósticos vigentes</h2>${tabla([
          { titulo: 'CIE-10', campo: 'codigoCie10' }, { titulo: 'Descripción', campo: 'descripcion' }, { titulo: 'Fecha', campo: 'fecha' }
        ], r.diagnosticosVigentes, { vacio: 'Sin diagnósticos vigentes.' })}</div>
      </div>
      <p class="small text-body-secondary mt-3">Grupo sanguíneo y Rh son el dato del expediente; Banco de Sangre confirma con su prueba antes de transfundir.</p>`;
  }

  async function pestanaFicha(uuid, destino) {
    const p = await Api.get(`/api/pacientes/${uuid}`);
    const editable = puede('PACIENTE_EDITAR');
    // 15.5: un paciente que llegó sin identificar se identifica con PUT .../identidad (nombre, CURP, nacimiento y sexo).
    const provisional = Boolean(p.identidadProvisional);
    const dh = p.derechohabiencia;
    destino.innerHTML = `
      <div class="row g-3">
        <div class="col-lg-8">
          <form id="form-ficha" class="card card-body"><fieldset ${editable ? '' : 'disabled'}><div class="row g-3">
            ${provisional ? camposIdentificar(p) : camposIdentidad(p)}
            ${provisional ? '' : `<div class="col-md-6"><label class="form-label" for="c-tel">Teléfono</label><input class="form-control" id="c-tel" name="telefono" pattern="\\d{10}" value="${esc(p.contacto?.telefono)}"></div>
            <div class="col-md-6"><label class="form-label" for="c-correo">Correo</label><input class="form-control" type="email" id="c-correo" name="correo" value="${esc(p.contacto?.correo)}"></div>
            ${p.domicilio !== undefined && editable ? camposContacto(p) : ''}`}
          </div>${editable ? `<button class="btn btn-primary mt-3" type="submit">${provisional ? 'Completar identidad' : 'Guardar cambios'}</button>` : ''}</fieldset></form>
          <div id="error-ficha" class="mt-2"></div>
        </div>
        <div class="col-lg-4">
          <div class="card card-body mb-3"><h2 class="h6">Derechohabiencia (consulta a Trabajo Social)</h2>
            ${dh ? `<dl class="row small mb-0"><dt class="col-6">Afiliación</dt><dd class="col-6">${vacio(dh.numeroAfiliacion)}</dd>
              <dt class="col-6">Tipo</dt><dd class="col-6">${vacio(dh.tipo)}</dd><dt class="col-6">Vigente</dt><dd class="col-6">${dh.vigente ? 'Sí' : 'No'} (${vacio(dh.vigenteHasta)})</dd>
              <dt class="col-6">Clínica</dt><dd class="col-6">${vacio(dh.clinicaAdscripcion)}</dd><dt class="col-6">Consultado</dt><dd class="col-6">${vacio(dh.consultadoEn)}</dd></dl>`
              : '<p class="small text-body-secondary mb-0">Sin consulta registrada.</p>'}</div>
          ${p.historialCambios ? `<div class="card card-body"><h2 class="h6">Historial de cambios</h2>${tabla([
            { titulo: 'Fecha', campo: 'fecha' }, { titulo: 'Campo', campo: 'campo' }, { titulo: 'Nuevo', campo: 'valorNuevo' }
          ], p.historialCambios, { vacio: 'Sin cambios.' })}</div>` : ''}
        </div>
      </div>`;

    if (editable) {
      alEnviar(document.getElementById('form-ficha'), 'error-ficha', async datos => {
        if (provisional) {
          await Api.put(`/api/pacientes/${uuid}/identidad`, datos, 'paciente');
          aviso('Identidad completada.');
          paciente(uuid, 'ficha');
          return;
        }
        const cuerpo = agrupar(datos);
        cuerpo.contacto = datos.telefono || datos.correo ? { telefono: datos.telefono, correo: datos.correo } : null;
        delete cuerpo.telefono;
        delete cuerpo.correo;
        await Api.put(`/api/pacientes/${uuid}`, cuerpo, 'paciente');
        aviso('Ficha actualizada.');
        paciente(uuid, 'ficha');
      });
    }
  }

  async function pestanaHistorial(uuid, destino) {
    const atenciones = await Api.get(`/api/pacientes/${uuid}/historial-atenciones`);
    destino.innerHTML = tabla([
      { titulo: 'Fecha', html: a => esc(FormatoDocumento.fecha(a.fecha)) },
      { titulo: 'Servicio', html: a => esc(FormatoDocumento.modulo(a.servicio)) },
      { titulo: 'Documento', html: a => `${esc(FormatoDocumento.catalogo(a.tipoDocumento))}${a.tipoNota ? ` <span class="text-body-secondary">(${esc(FormatoDocumento.catalogo(a.tipoNota))})</span>` : ''}` },
      { titulo: 'Diagnóstico principal', html: a => a.diagnosticoPrincipal ? `${vacio(a.diagnosticoPrincipal.codigoCie10)} ${esc(a.diagnosticoPrincipal.descripcion || '')}` : vacio(null) },
      { titulo: 'Médico', html: a => a.medicoNombre ? esc(a.medicoNombre) : `<span class="uuid">${esc(a.medicoPersonalUuid)}</span>` }
    ], atenciones, { vacio: 'Sin atenciones registradas.' });
  }

  async function pestanaAlergias(uuid, destino) {
    const alergias = await Api.get(`/api/pacientes/${uuid}/alergias`);
    destino.innerHTML = `
      <form id="form-alergia" class="card card-body mb-3"><div class="row g-2 align-items-end">
        <div class="col-md-4"><label class="form-label" for="a-sus">Sustancia *</label><input class="form-control" id="a-sus" name="sustancia" required></div>
        <div class="col-md-4"><label class="form-label" for="a-rea">Reacción</label><input class="form-control" id="a-rea" name="reaccion"></div>
        <div class="col-md-2"><label class="form-label" for="a-gra">Gravedad *</label><select class="form-select" id="a-gra" name="gravedad">${opciones(['LEVE', 'MODERADA', 'GRAVE'], 'MODERADA')}</select></div>
        <div class="col-md-2"><button class="btn btn-primary w-100" type="submit">Registrar</button></div>
      </div><div class="form-text">Incluye los avisos de reacción adversa que Farmacia da al médico tratante.</div></form>
      <div id="error-alergia"></div>
      ${tabla([
        { titulo: 'Sustancia', campo: 'sustancia' }, { titulo: 'Reacción', campo: 'reaccion' }, { titulo: 'Gravedad', html: a => badgeGravedad(a.gravedad) },
        { titulo: 'Estado', html: a => (a.activa ? 'Activa' : '<span class="text-body-secondary">Inactiva</span>') },
        { titulo: '', html: a => (a.activa ? `<button class="btn btn-sm btn-outline-secondary" data-inactivar="${esc(a.id)}">Inactivar</button>` : '') }
      ], alergias, { vacio: 'Sin alergias.' })}`;

    alEnviar(document.getElementById('form-alergia'), 'error-alergia', async datos => {
      await Api.post(`/api/pacientes/${uuid}/alergias`, datos, 'alergia');
      aviso('Alergia registrada.');
      pestanaAlergias(uuid, destino);
    });
    destino.querySelectorAll('[data-inactivar]').forEach(boton => boton.addEventListener('click', async () => {
      try {
        await Api.patch(`/api/pacientes/${uuid}/alergias/${boton.dataset.inactivar}`, { activa: false }, 'alergia');
        aviso('Alergia inactivada.');
        pestanaAlergias(uuid, destino);
      } catch (error) {
        mostrarError('error-alergia', error);
      }
    }));
  }

  /** Campo de búsqueda CIE-10 con sugerencias (datalist). */
  function enlazarCie10(input, lista) {
    let temporizador;
    input.addEventListener('input', () => {
      clearTimeout(temporizador);
      const q = input.value.trim();
      if (q.length < 2) return;
      temporizador = setTimeout(async () => {
        try {
          const codigos = await Api.get(`/api/catalogos/cie10?q=${encodeURIComponent(q)}`);
          lista.innerHTML = codigos.map(c => `<option value="${esc(c.codigo)}">${esc(c.descripcion)}</option>`).join('');
        } catch { /* sugerencias opcionales */ }
      }, 250);
    });
  }

  /**
   * Diagnósticos del paciente (13.8): llegan de las notas de cualquier módulo y solo el médico los marca como
   * no vigentes o crónicos; nada los cambia automáticamente. Aquí también se registra un crónico a mano (CU-09).
   */
  async function pestanaCronicos(uuid, destino) {
    const diagnosticos = await Api.get(`/api/pacientes/${uuid}/diagnosticos`);
    const botones = d => [
      d.vigente ? `<button class="btn btn-sm btn-outline-secondary me-1" data-dx="${esc(d.id)}" data-campo="vigente" data-valor="false">Ya no vigente</button>` : '',
      d.cronico ? '' : `<button class="btn btn-sm btn-outline-primary" data-dx="${esc(d.id)}" data-campo="cronico" data-valor="true">Marcar crónico</button>`
    ].join('');
    destino.innerHTML = `
      <form id="form-cronico" class="card card-body mb-3"><div class="row g-2 align-items-end">
        <div class="col-md-3"><label class="form-label" for="cr-cod">Código CIE-10</label><input class="form-control" id="cr-cod" name="codigoCie10" list="lista-cie10" autocomplete="off"><datalist id="lista-cie10"></datalist></div>
        <div class="col-md-7"><label class="form-label" for="cr-des">Descripción (si no está en el catálogo)</label><input class="form-control" id="cr-des" name="descripcion"></div>
        <div class="col-md-2"><button class="btn btn-primary w-100" type="submit">Registrar</button></div>
      </div><div class="form-text">Un código fuera del catálogo se guarda como texto libre en revisión.</div></form>
      <div id="error-cronico"></div>
      ${tabla([
        { titulo: 'CIE-10', html: d => `${vacio(d.codigoCie10)}${d.enRevision ? ' <span class="badge text-bg-warning">en revisión</span>' : ''}` },
        { titulo: 'Descripción', campo: 'descripcion' },
        { titulo: 'Fecha', campo: 'fecha' },
        { titulo: 'Estado', html: d => `${d.vigente ? 'Vigente' : '<span class="text-body-secondary">No vigente</span>'}${d.cronico ? ' · <strong>crónico</strong>' : ''}` },
        { titulo: '', html: botones }
      ], diagnosticos, { vacio: 'Sin diagnósticos registrados.' })}`;

    destino.querySelectorAll('[data-dx]').forEach(boton => boton.addEventListener('click', async () => {
      try {
        await Api.patch(`/api/pacientes/${uuid}/diagnosticos/${boton.dataset.dx}`, { [boton.dataset.campo]: boton.dataset.valor === 'true' }, 'diagnostico');
        aviso('Diagnóstico actualizado.');
        pestanaCronicos(uuid, destino);
      } catch (error) {
        mostrarError('error-cronico', error);
      }
    }));

    enlazarCie10(document.getElementById('cr-cod'), document.getElementById('lista-cie10'));
    alEnviar(document.getElementById('form-cronico'), 'error-cronico', async datos => {
      const { datos: dx } = await Api.post(`/api/pacientes/${uuid}/padecimientos-cronicos`, datos, 'padecimientoCronico');
      aviso(dx.enRevision ? 'Registrado como texto libre (en revisión).' : 'Padecimiento crónico registrado.');
      pestanaCronicos(uuid, destino);
    });
  }

  function pestanaEmergencia(uuid, destino) {
    destino.innerHTML = `
      <div class="alert alert-warning">El acceso de emergencia es temporal, queda marcado como <strong>excepcional</strong> y lo revisa el Responsable del expediente.</div>
      <form id="form-emergencia" class="card card-body">
        <label class="form-label" for="e-motivo">Motivo (obligatorio)</label>
        <textarea class="form-control" id="e-motivo" name="motivo" rows="3" required></textarea>
        <button class="btn btn-warning mt-3" type="submit">Solicitar acceso</button>
      </form><div id="error-emergencia" class="mt-2"></div>`;
    alEnviar(document.getElementById('form-emergencia'), 'error-emergencia', async datos => {
      const { datos: acceso } = await Api.post('/api/accesos-emergencia', { pacienteUuid: uuid, motivo: datos.motivo }, 'accesoEmergencia');
      aviso(`Acceso concedido hasta ${acceso.expiraEn}.`, 'warning');
      paciente(uuid, 'resumen');
    });
  }

  function pestanaFallecimiento(uuid, destino) {
    destino.innerHTML = `
      <div class="alert alert-danger">Registrar el fallecimiento bloquea nuevas atenciones. Una corrección posterior se hace con addendum.</div>
      <form id="form-fallecimiento" class="card card-body"><div class="row g-3">
        <div class="col-md-4"><label class="form-label" for="fa-fecha">Fecha y hora *</label><input class="form-control" type="datetime-local" id="fa-fecha" name="fechaHoraFallecimiento" required max="${Ui.ahoraLocal()}"></div>
        <div class="col-md-3"><label class="form-label" for="fa-causa">Causa (CIE-10) *</label><input class="form-control" id="fa-causa" name="causaCie10" required list="lista-causa" autocomplete="off"><datalist id="lista-causa"></datalist></div>
        <div class="col-md-5"><label class="form-label" for="fa-medico">Médico que certifica (personalUuid)</label><input class="form-control uuid" id="fa-medico" name="medicoCertificaPersonalUuid" placeholder="Vacío: usted"></div>
      </div><button class="btn btn-danger mt-3" type="submit">Registrar fallecimiento</button></form>
      <div id="error-fallecimiento" class="mt-2"></div>`;
    enlazarCie10(document.getElementById('fa-causa'), document.getElementById('lista-causa'));
    alEnviar(document.getElementById('form-fallecimiento'), 'error-fallecimiento', async datos => {
      if (!confirm('¿Confirma el registro del fallecimiento? No se puede deshacer.')) return;
      datos.fechaHoraFallecimiento = Ui.aFechaHora(datos.fechaHoraFallecimiento);
      const { datos: registro } = await Api.post('/api/fallecimientos', { ...datos, pacienteUuid: uuid }, 'fallecimiento');
      aviso(`Fallecimiento registrado (${registro.folioDocumento}).`, 'dark');
      paciente(uuid, puede('RESUMEN_LEER') ? 'resumen' : 'ficha');
    });
  }

  return { login, inicio, buscar, nuevo, paciente, enlazarCie10 };
})();
