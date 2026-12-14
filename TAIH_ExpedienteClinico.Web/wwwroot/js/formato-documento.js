'use strict';

/**
 * Presentación del "contenido" libre de los documentos: lo muestra como texto, tablas y tarjetas, y lo captura con campos
 * normales. Cada módulo manda una estructura distinta, así que nada se descarta: un campo desconocido se muestra con su
 * nombre legible.
 */
const FormatoDocumento = (() => {
  const { esc, vacio, opciones } = Ui;

  const TEXTO_LARGO = 60;
  const MESES = ['enero', 'febrero', 'marzo', 'abril', 'mayo', 'junio', 'julio', 'agosto', 'septiembre', 'octubre', 'noviembre', 'diciembre'];

  const MODULOS = {
    CE: 'Consulta Externa', URG: 'Urgencias', HOS: 'Piso Hospitalario', QX: 'Quirófano', IMG: 'Imagenología',
    FAR: 'Farmacia', TS: 'Trabajo Social', ALM: 'Almacén Hospitalario', SEG: 'Seguridad', EXP: 'Expediente Clínico'
  };

  /** Nombres que no salen bien separando las palabras de la clave. */
  const ETIQUETAS = {
    codigoCie10: 'CIE-10', causaCie10: 'Causa (CIE-10)', causaDescripcion: 'Causa', causaEnCatalogo: 'Causa en el catálogo CIE-10',
    pesoKg: 'Peso', tallaCm: 'Talla', temperaturaC: 'Temperatura', saturacion: 'Saturación de oxígeno', saturacionO2: 'Saturación de oxígeno',
    saturacionOxigeno: 'Saturación de oxígeno', presionSistolica: 'Presión sistólica', presionDiastolica: 'Presión diastólica',
    presionArterial: 'Presión arterial', tensionArterial: 'Presión arterial', escalaGlasgow: 'Glasgow', escalaDolor: 'Dolor (escala)',
    fechaToma: 'Fecha de la toma', prioridadTriage: 'Prioridad de triage', asa: 'Clasificación ASA', plan: 'Plan', indicacionesEgreso: 'Indicaciones de egreso',
    motivoNoFirmaPaciente: 'Motivo por el que no firma el paciente', pacs: 'PACS', studyInstanceUid: 'Identificador del estudio',
    medicoCertificaPersonalUuid: 'Médico que certifica', registradoPorPersonalUuid: 'Registrado por', radiologoId: 'Radiólogo',
    fechaHoraFallecimiento: 'Fecha y hora del fallecimiento', foliosNotasEvolucion: 'Folios de las notas de evolución',
    antecedentesHeredofamiliares: 'Antecedentes heredofamiliares', interrogatorioPorAparatosYSistemas: 'Interrogatorio por aparatos y sistemas'
  };

  /** Palabras que llevan acento al separar una clave ("exploracionFisica" → "Exploración física"). */
  const ACENTOS = {
    exploracion: 'exploración', fisica: 'física', evolucion: 'evolución', diagnostico: 'diagnóstico', diagnosticos: 'diagnósticos',
    pronostico: 'pronóstico', habitacion: 'habitación', medico: 'médico', medica: 'médica', clinico: 'clínico', clinica: 'clínica',
    descripcion: 'descripción', impresion: 'impresión', anestesica: 'anestésica', quirurgica: 'quirúrgica', quirofano: 'quirófano',
    enfermeria: 'enfermería', atencion: 'atención', imagenologia: 'imagenología', interrogatorio: 'interrogatorio', patologicos: 'patológicos',
    numero: 'número', telefono: 'teléfono', codigo: 'código', intervencion: 'intervención', medicacion: 'medicación', reaccion: 'reacción',
    observacion: 'observación', saturacion: 'saturación', presion: 'presión', tension: 'tensión', cardiaca: 'cardíaca', cirugia: 'cirugía',
    duracion: 'duración', sangrado: 'sangrado', tecnica: 'técnica', cirujano: 'cirujano', anestesiologo: 'anestesiólogo', clasificacion: 'clasificación',
    via: 'vía', dias: 'días', recomendacion: 'recomendación', situacion: 'situación', economica: 'económica', vivienda: 'vivienda'
  };

  const VALORES = {
    PRINCIPAL: 'Principal', SECUNDARIO: 'Secundario', PRESUNTIVO: 'Presuntivo', DEFINITIVO: 'Definitivo', CONSULTA: 'Consulta',
    EVOLUCION: 'Evolución', INTERCONSULTA: 'Interconsulta', REFERENCIA: 'Referencia', PACIENTE: 'Paciente', INFORMADA: 'Informada',
    ROJO: 'Rojo', NARANJA: 'Naranja', AMARILLO: 'Amarillo', VERDE: 'Verde', AZUL: 'Azul', SUSPENSION: 'Suspensión', CUASIFALLA: 'Cuasifalla', OTRA: 'Otra',
    FALLECIMIENTO: 'Fallecimiento', CONSENTIMIENTO: 'Consentimiento', OTRO: 'Otro', ALTA_DOMICILIO: 'Alta a domicilio',
    HISTORIA_CLINICA: 'Historia clínica', NOTA_TRABAJO_SOCIAL: 'Nota de Trabajo Social', RESUMEN_ESTANCIA: 'Resumen de estancia',
    NOTA_ENFERMERIA: 'Nota de enfermería', REPORTE_ATENCION_URGENCIAS: 'Reporte de atención de Urgencias',
    RESULTADO_IMAGENOLOGIA: 'Resultado de imagenología', RESULTADO_LABORATORIO: 'Resultado de laboratorio'
  };

  const UNIDADES = {
    pesoKg: 'kg', tallaCm: 'cm', temperatura: '°C', temperaturaC: '°C', frecuenciaCardiaca: 'lpm', frecuenciaRespiratoria: 'rpm',
    saturacion: '%', saturacionO2: '%', saturacionOxigeno: '%', glucosa: 'mg/dL', presionArterial: 'mmHg', tensionArterial: 'mmHg',
    presionSistolica: 'mmHg', presionDiastolica: 'mmHg'
  };

  const CATALOGOS = { tipo: ['PRINCIPAL', 'SECUNDARIO'], certeza: ['PRESUNTIVO', 'DEFINITIVO'] };

  const esObjeto = v => v !== null && typeof v === 'object' && !Array.isArray(v);
  const esListaDeObjetos = v => Array.isArray(v) && v.length > 0 && v.every(esObjeto);
  const sinDato = v => v === null || v === undefined || v === '' ||
    (Array.isArray(v) && v.every(sinDato)) || (esObjeto(v) && Object.values(v).every(sinDato));

  const mayuscula = t => t.charAt(0).toUpperCase() + t.slice(1);
  const palabras = lista => mayuscula(lista.map(p => ACENTOS[p] || p).join(' '));

  function etiqueta(clave) {
    if (Object.hasOwn(ETIQUETAS, clave)) return ETIQUETAS[clave];
    const partes = String(clave).replace(/([a-z0-9])([A-Z])/g, '$1 $2').replace(/[_-]+/g, ' ').trim().toLowerCase().split(/\s+/);
    return palabras(partes);
  }

  /** Valor de catálogo ("NOTA_MEDICA") en texto legible; cualquier otro texto se deja igual. */
  function catalogo(valor) {
    const texto = String(valor ?? '');
    if (Object.hasOwn(VALORES, texto)) return VALORES[texto];
    return /^[A-Z]{2,}(_[A-Z]+)+$/.test(texto) ? palabras(texto.toLowerCase().split('_')) : texto;
  }

  const modulo = codigo => (Object.hasOwn(MODULOS, codigo) ? MODULOS[codigo] : String(codigo ?? ''));

  /** Fecha del contrato (ISO local, sin zona) → "11 de diciembre de 2026, 03:31". Otro texto se deja igual. */
  function fecha(valor) {
    const m = /^(\d{4})-(\d{2})-(\d{2})(?:T(\d{2}:\d{2})(?::\d{2}(?:\.\d+)?)?)?$/.exec(valor ?? '');
    if (!m || !MESES[m[2] - 1]) return String(valor ?? '');
    return `${Number(m[3])} de ${MESES[m[2] - 1]} de ${m[1]}${m[4] ? `, ${m[4]}` : ''}`;
  }

  // ---------- Lectura ----------

  function escalar(valor) {
    if (valor === null || valor === undefined || valor === '') return vacio(null);
    if (typeof valor === 'boolean') return valor ? 'Sí' : 'No';
    if (typeof valor !== 'string') return esc(valor);
    if (/^https?:\/\/\S+$/i.test(valor)) return `<a href="${esc(valor)}" target="_blank" rel="noopener noreferrer">${esc(valor)}</a>`;
    if (/^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i.test(valor)) return `<span class="uuid">${esc(valor)}</span>`;
    return `<span class="texto-clinico">${esc(catalogo(fecha(valor)))}</span>`;
  }

  function valorHtml(valor) {
    if (sinDato(valor)) return vacio(null);
    if (esListaDeObjetos(valor)) return tablaObjetos(valor);
    if (Array.isArray(valor)) return `<ul class="mb-0 ps-3">${valor.map(v => `<li>${valorHtml(v)}</li>`).join('')}</ul>`;
    return esObjeto(valor) ? campos(valor) : escalar(valor);
  }

  function tablaObjetos(filas) {
    const columnas = [...new Set(filas.flatMap(f => Object.keys(f)))];
    return `<div class="table-responsive"><table class="table table-sm align-middle mb-0">
      <thead><tr>${columnas.map(c => `<th scope="col">${esc(etiqueta(c))}</th>`).join('')}</tr></thead>
      <tbody>${filas.map(f => `<tr>${columnas.map(c => `<td>${valorHtml(f[c])}</td>`).join('')}</tr>`).join('')}</tbody></table></div>`;
  }

  /** Signos vitales en cuadros con su unidad; sistólica y diastólica se muestran juntas. */
  function signos(valores) {
    const entradas = Object.entries(valores).filter(([, v]) => !sinDato(v));
    const cuadros = [];
    for (const [clave, valor] of entradas) {
      if (clave === 'fechaToma') continue;
      if (clave === 'presionSistolica' && !sinDato(valores.presionDiastolica)) {
        cuadros.push(['Presión arterial', `${valor}/${valores.presionDiastolica}`, 'mmHg']);
      } else if (!(clave === 'presionDiastolica' && !sinDato(valores.presionSistolica))) {
        cuadros.push([etiqueta(clave), valor, UNIDADES[clave]]);
      }
    }
    return `<div class="row g-2">${cuadros.map(([titulo, valor, unidad]) => `
      <div class="col-6 col-md-4 col-lg-3"><div class="border rounded p-2 h-100"><div class="small text-body-secondary">${esc(titulo)}</div>
        <div class="${typeof valor === 'object' ? '' : 'fs-5'}">${valorHtml(valor)}${unidad && /\d$/.test(String(valor)) ? ` <span class="fs-6 text-body-secondary">${esc(unidad)}</span>` : ''}</div></div></div>`).join('')}</div>
      ${valores.fechaToma ? `<div class="small text-body-secondary mt-2">Tomados el ${esc(fecha(valores.fechaToma))}</div>` : ''}`;
  }

  /** Campos de un objeto: los cortos en renglones, los largos como párrafos y las listas u objetos con su propio título. */
  function campos(objeto) {
    const conDato = Object.entries(objeto).filter(([, v]) => !sinDato(v));
    const esCorto = v => typeof v !== 'object' && String(v).length <= TEXTO_LARGO;
    const cortos = conDato.filter(([, v]) => esCorto(v));
    const largos = conDato.filter(([, v]) => !esCorto(v));
    return (cortos.length ? `<dl class="row mb-0">${cortos.map(([k, v]) =>
      `<dt class="col-sm-4">${esc(etiqueta(k))}</dt><dd class="col-sm-8">${escalar(v)}</dd>`).join('')}</dl>` : '') +
      largos.map(([k, v]) => `<section class="mt-3"><h3 class="h6 text-primary mb-1">${esc(etiqueta(k))}</h3>${
        k === 'signosVitales' && esObjeto(v) ? signos(v) : valorHtml(v)}</section>`).join('') ;
  }

  /** Contenido completo en modo lectura. Lo que llegó vacío se nombra al final, para que se note que falta. */
  function contenido(valor) {
    if (!esObjeto(valor)) return `<div class="card card-body">${valorHtml(valor)}</div>`;
    const faltan = Object.entries(valor).filter(([, v]) => sinDato(v)).map(([k]) => etiqueta(k));
    return `<div class="card card-body documento">${sinDato(valor) ? '<p class="text-body-secondary mb-0">El documento llegó sin información.</p>' : campos(valor)}
      ${faltan.length ? `<p class="small text-body-secondary border-top pt-2 mt-3 mb-0">Sin información: ${esc(faltan.join(', '))}.</p>` : ''}</div>`;
  }

  // ---------- Captura ----------

  const DIAGNOSTICO = { codigoCie10: '', descripcion: '', tipo: 'PRINCIPAL', certeza: 'PRESUNTIVO' };
  let consecutivo = 0;

  /** Tipo del campo, para devolver el dato como estaba (número, texto, sí/no, lista). */
  function tipoDe(ruta, valor) {
    if (typeof valor === 'boolean') return 'si-no';
    if (typeof valor === 'number') return 'numero';
    const padre = ruta[ruta.length - 2];
    const clave = ruta[ruta.length - 1];
    if (valor === null && padre === 'signosVitales' && !['tensionArterial', 'presionArterial', 'fechaToma'].includes(clave)) return 'numero';
    return valor === null ? 'texto-nulo' : 'texto';
  }

  function campoHtml(ruta, valor) {
    const clave = ruta[ruta.length - 1];
    const enSignos = ruta.includes('signosVitales');
    const id = `cd-${++consecutivo}`;
    const atributos = `id="${id}" data-ruta="${esc(JSON.stringify(ruta))}"`;
    const rotulo = `<label class="form-label" for="${id}">${esc(etiqueta(clave))}${enSignos && UNIDADES[clave] ? ` <span class="text-body-secondary">(${esc(UNIDADES[clave])})</span>` : ''}</label>`;

    if (esObjeto(valor)) {
      return `<fieldset class="col-12"><legend class="h6 text-primary border-bottom pb-1">${esc(etiqueta(clave))}</legend><div class="row g-3">${camposCaptura(ruta, valor)}</div></fieldset>`;
    }
    if (clave === 'diagnosticos' && Array.isArray(valor) && valor.every(esObjeto) || esListaDeObjetos(valor)) {
      return `<fieldset class="col-12"><legend class="h6 text-primary border-bottom pb-1">${esc(etiqueta(clave))}</legend>
        ${valor.map((v, i) => `<div class="row g-2 align-items-end mb-2">${camposCaptura([...ruta, i], v)}
          <div class="col-md-auto"><button type="button" class="btn btn-outline-danger" data-quitar="${esc(JSON.stringify([...ruta, i]))}">Quitar</button></div></div>`).join('')}
        <button type="button" class="btn btn-sm btn-outline-primary" data-agregar="${esc(JSON.stringify(ruta))}">Agregar</button></fieldset>`;
    }
    if (Array.isArray(valor)) {
      // Listas mezcladas: se muestran y se conservan sin cambios.
      if (valor.some(v => v !== null && typeof v === 'object')) return `<div class="col-12"><div class="form-label">${esc(etiqueta(clave))}</div>${valorHtml(valor)}</div>`;
      const tipo = valor.length && valor.every(v => typeof v === 'number') ? 'lista-numeros' : 'lista';
      return `<div class="col-12">${rotulo}<textarea class="form-control" rows="2" ${atributos} data-tipo="${tipo}">${esc(valor.join('\n'))}</textarea><div class="form-text">Uno por renglón.</div></div>`;
    }

    const tipo = tipoDe(ruta, valor);
    if (tipo === 'si-no') {
      return `<div class="col-md-4"><div class="form-check"><input class="form-check-input" type="checkbox" ${atributos} data-tipo="si-no" ${valor ? 'checked' : ''}>
        <label class="form-check-label" for="${id}">${esc(etiqueta(clave))}</label></div></div>`;
    }
    if (tipo === 'numero') {
      return `<div class="col-6 col-md-3">${rotulo}<input class="form-control" type="number" step="any" ${atributos} data-tipo="numero" value="${esc(valor)}"></div>`;
    }
    if (ruta.includes('diagnosticos') && CATALOGOS[clave]) {
      return `<div class="col-md-2">${rotulo}<select class="form-select" ${atributos} data-tipo="${tipo}">${opciones([...new Set([...CATALOGOS[clave], ...(valor ? [valor] : [])])], valor)}</select></div>`;
    }
    const breve = enSignos || ruta.includes('diagnosticos');
    const ancho = enSignos ? 'col-6 col-md-3' : clave === 'codigoCie10' ? 'col-md-2' : breve ? 'col-md-4' : 'col-12';
    return breve
      ? `<div class="${ancho}">${rotulo}<input class="form-control" ${atributos} data-tipo="${tipo}" value="${esc(valor)}" ${clave === 'tensionArterial' ? 'placeholder="120/80"' : ''}></div>`
      : `<div class="${ancho}">${rotulo}<textarea class="form-control" rows="2" ${atributos} data-tipo="${tipo}">${esc(valor)}</textarea></div>`;
  }

  const camposCaptura = (ruta, objeto) => Object.entries(objeto).map(([k, v]) => campoHtml([...ruta, k], v)).join('');

  const enRuta = (raiz, ruta) => ruta.reduce((o, k) => o[k], raiz);

  function valorDe(campo) {
    const texto = campo.value.trim();
    switch (campo.dataset.tipo) {
      case 'si-no': return campo.checked;
      case 'numero': return texto === '' ? null : Number(texto);
      case 'lista': return texto.split('\n').map(t => t.trim()).filter(Boolean);
      case 'lista-numeros': return texto.split('\n').map(t => t.trim()).filter(Boolean).map(t => (Number.isNaN(Number(t)) ? t : Number(t)));
      case 'texto-nulo': return texto === '' ? null : texto;
      default: return texto;
    }
  }

  /** Pinta los campos del contenido en el contenedor. Devuelve { poner(contenido), leer() }. */
  function editor(contenedor, inicial) {
    let estado;

    const recoger = () => {
      contenedor.querySelectorAll('[data-ruta]').forEach(campo => {
        const ruta = JSON.parse(campo.dataset.ruta);
        enRuta(estado, ruta.slice(0, -1))[ruta[ruta.length - 1]] = valorDe(campo);
      });
    };
    const pintar = () => (contenedor.innerHTML = `<div class="row g-3">${camposCaptura([], estado)}</div>`);
    const poner = valor => {
      estado = JSON.parse(JSON.stringify(valor ?? {}));
      pintar();
    };

    contenedor.addEventListener('click', evento => {
      const agregar = evento.target.closest('[data-agregar]');
      const quitar = evento.target.closest('[data-quitar]');
      if (!agregar && !quitar) return;
      recoger();
      if (agregar) {
        const ruta = JSON.parse(agregar.dataset.agregar);
        const lista = enRuta(estado, ruta);
        const modelo = ruta[ruta.length - 1] === 'diagnosticos' ? DIAGNOSTICO : Object.fromEntries(Object.keys(lista[0]).map(k => [k, '']));
        lista.push({ ...modelo });
      } else {
        const ruta = JSON.parse(quitar.dataset.quitar);
        enRuta(estado, ruta.slice(0, -1)).splice(ruta[ruta.length - 1], 1);
      }
      pintar();
    });

    /** Copia de lo capturado; los renglones de diagnóstico que se dejaron en blanco no se envían. */
    const leer = () => {
      recoger();
      const copia = JSON.parse(JSON.stringify(estado));
      if (Array.isArray(copia.diagnosticos) && copia.diagnosticos.every(esObjeto)) {
        copia.diagnosticos = copia.diagnosticos.filter(d => !(sinDato(d.codigoCie10) && sinDato(d.descripcion)))
          .map(d => (d.codigoCie10 === '' ? { ...d, codigoCie10: null } : d));
      }
      return copia;
    };

    poner(inicial);
    return { poner, leer };
  }

  return { contenido, valorHtml, editor, etiqueta, catalogo, modulo, fecha };
})();
