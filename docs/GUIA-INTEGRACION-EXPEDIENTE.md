# Cómo conectarse con Expediente Clínico (EXP)

Guía para los módulos que consultan o envían información. Actualizada el 11 de diciembre de 2026; las respuestas de ejemplo salen de la API en funcionamiento.

## 1. Lo básico

| Dato | Valor |
|---|---|
| Dirección | `http://<IP de Expediente>:5104` (la IP se comparte el día de pruebas) |
| ¿Está encendida? | `GET /health` (sin token) |
| Token | `Authorization: Bearer <token de servicio>` en todas las demás peticiones |
| Cómo se obtiene | `POST http://<IP de Seguridad>:5089/connect/token` (Seguridad v1.3) |

**Para las pruebas de hoy** no hace falta pedirlo: Expediente le pasa a cada equipo un token de prueba por privado. Dura 60 minutos y solo sirve con nosotros. Usen solo pacientes inventados.

El token debe traer `rol = SERVICIO` y `modulo = <su código>`. **Todos debemos usar la misma Seguridad**: el token de otra instalación nos da 401.

**Códigos:** `CE` Consulta Externa · `URG` Urgencias · `HOS` Piso Hospitalario · `QX` Quirófano · `IMG` Imagenología · `FAR` Farmacia · `TS` Trabajo Social.

## 2. Qué puede hacer cada módulo

| Operación | CE | URG | HOS | QX | IMG | FAR | TS |
|---|---|---|---|---|---|---|---|
| Buscar paciente | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ |
| Ver ficha | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ con contacto |
| Ver resumen clínico | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | — |
| Abrir expediente | ✅ | ✅ | — | — | — | — | — |
| Enviar documento clínico | ✅ | ✅ | ✅ | ✅ | — | — | — |
| Enviar resultado o nota social | — | — | — | — | ✅ | — | ✅ |
| Registrar fallecimiento | — | ✅ | ✅ | ✅ | — | — | — |
| Ver documentos (ver 3.4) | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ |

Lo marcado con — responde 403.

## 3. Consultar

### 3.1 Buscar paciente (aquí se obtiene el `pacienteUuid`)

`GET /api/pacientes?curp=` · también `numeroExpediente`, `numeroAfiliacion` o `nombre` (mínimo 3 letras)

```json
{ "data": { "type": "pacientes", "attributes": [
  { "pacienteUuid": "7154c24d-dd56-41fd-bc27-06bfce64f5a2", "numeroExpediente": "EXP-2026-000005",
    "nombreCompleto": "Rosa Martínez Delgado", "curp": "MADR748308MDGRLSA1",
    "fechaNacimiento": "1985-03-12", "sexo": "F" } ] } }
```

Sin coincidencias: `"attributes": []`. El `pacienteUuid` lo genera Expediente; no es la clave de ningún otro módulo.

### 3.2 Ficha

`GET /api/pacientes/{pacienteUuid}`

```json
{ "data": { "type": "paciente", "attributes": {
  "pacienteUuid": "7154c24d-dd56-41fd-bc27-06bfce64f5a2", "numeroExpediente": "EXP-2026-000005",
  "nombre": "Rosa", "apellidoPaterno": "Martínez", "apellidoMaterno": "Delgado",
  "curp": "MADR748308MDGRLSA1", "fechaNacimiento": "1985-03-12", "sexo": "F",
  "estadoExpediente": "ACTIVO", "fallecido": false, "fechaFallecimiento": null, "contacto": null } } }
```

`contacto` solo le llega a Trabajo Social: `{ "telefono": "6181234567", "personaResponsable": null }`. `curp`, `fechaNacimiento` y `sexo` pueden ser `null` si el paciente no está identificado.

### 3.3 Resumen clínico

`GET /api/pacientes/{pacienteUuid}/resumen-clinico`

```json
{ "data": { "type": "resumenClinico", "attributes": {
  "pacienteUuid": "7154c24d-dd56-41fd-bc27-06bfce64f5a2", "fechaNacimiento": "1985-03-12",
  "edadAnios": 41, "edadAproximada": false, "sexo": "F", "fallecido": false,
  "grupoSanguineo": "O", "rh": "POSITIVO",
  "pesoKg": 63.8, "tallaCm": 158, "fechaMedicionPeso": "2026-12-10T07:00:00",
  "alergias": [ { "sustancia": "Penicilina", "reaccion": "Urticaria y disnea", "gravedad": "GRAVE" } ],
  "padecimientosCronicos": [],
  "diagnosticosVigentes": [ { "codigoCie10": "K35.8", "descripcion": "Apendicitis aguda", "fecha": "2026-12-08" } ],
  "ultimaAtencion": { "fecha": "2026-12-11", "moduloOrigen": "URG" } } } }
```

Lo que no se conoce llega en `null` o `[]`. `gravedad`: `LEVE`, `MODERADA` o `GRAVE`.

### 3.4 Documentos

`GET /api/pacientes/{pacienteUuid}/documentos?tipoDocumento=&desde=` (los dos filtros son opcionales), o uno solo: `GET /api/documentos-clinicos/{folioDocumento}`

Cada módulo ve los que él mismo envió, más los resultados de estudios y los consentimientos:

```json
{ "data": { "type": "documentosClinicos", "attributes": [ {
  "folioDocumento": "EXP-2026-000013", "pacienteUuid": "7154c24d-dd56-41fd-bc27-06bfce64f5a2",
  "categoria": "ADJUNTO", "tipoDocumento": "RESULTADO_IMAGENOLOGIA", "tipoNota": null,
  "moduloOrigen": "IMG", "folioReferencia": "IMG-2026-748308",
  "autorPersonalUuid": "c3d4e5f6-a7b8-4c9d-8e1f-2a3b4c5d6e7f",
  "fechaHora": null, "fechaDocumento": "2026-12-08", "titulo": "Ultrasonido abdominal",
  "folioOrden": "IMG-2026-748308",
  "referenciaImagenes": { "pacs": "PACS-DGO", "studyInstanceUid": "1.2.840.113619.2.55.748308" },
  "estado": "REGISTRADO", "firmadoEn": null, "firmadoPorPersonalUuid": null,
  "contenido": { "estudio": "Ultrasonido abdominal", "estado": "INFORMADA",
    "informe": { "hallazgos": "Apéndice no compresible de 9 mm", "impresion": "Compatible con apendicitis aguda" } },
  "archivo": null, "addenda": [] } ] } }
```

## 4. Enviar

Reglas para todos los envíos:

- `moduloOrigen` es el código de su token.
- `folioReferencia` empieza con su código y guion (`URG-...`), máximo 30 caracteres, y no se repite.
- Si reenvían el mismo `folioReferencia`, respondemos 200 con el mismo folio y no se duplica. Pueden reintentar sin riesgo.
- Fechas en hora local, **sin** `Z` ni zona: `2026-12-11T09:00:00` o `2026-12-11`.
- `autorPersonalUuid` es obligatorio: UUID de 36 caracteres en minúsculas.
- `contenido` es libre y se guarda completo. Un documento enviado ya no se modifica.

### 4.1 Documento clínico (CE, URG, HOS, QX)

`POST /api/documentos-clinicos`

```json
{ "data": { "type": "documentoClinico", "attributes": {
  "moduloOrigen": "URG", "folioReferencia": "URG-20261211-00000123-NI",
  "pacienteUuid": "7154c24d-dd56-41fd-bc27-06bfce64f5a2",
  "tipoDocumento": "NOTA_MEDICA", "tipoNota": "CONSULTA",
  "autorPersonalUuid": "b2c3d4e5-f6a7-4b8c-9d0e-1f2a3b4c5d6e",
  "fechaHora": "2026-12-11T09:00:00",
  "contenido": {
    "signosVitales": { "pesoKg": 64.5, "tallaCm": 158, "fechaToma": "2026-12-11T08:50:00" },
    "diagnosticos": [ { "codigoCie10": "K35.8", "descripcion": "Apendicitis aguda", "tipo": "PRINCIPAL", "certeza": "PRESUNTIVO" } ],
    "evolucion": "..." } } } }
```

Respuesta 201: `{ "data": { "type": "documentoClinico", "attributes": { "folioDocumento": "EXP-2026-000017", "estado": "FIRMADO" } } }`

- `signosVitales` y `diagnosticos` son opcionales; si vienen así, alimentan el resumen clínico.
- `tipoNota` va **afuera** de `contenido` y solo con `NOTA_MEDICA`: `CONSULTA`, `EVOLUCION`, `INTERCONSULTA` o `REFERENCIA`. Con cualquier otro tipo va en `null`.

| Módulo | Qué manda | `tipoDocumento` | `tipoNota` |
|---|---|---|---|
| CE | Nota de consulta | `NOTA_MEDICA` | `CONSULTA` |
| URG | Nota inicial | `NOTA_MEDICA` | `CONSULTA` |
| URG | Evolución | `NOTA_MEDICA` | `EVOLUCION` |
| URG | Reporte al cerrar | `REPORTE_ATENCION_URGENCIAS` | `null` |
| HOS | Historial de piso | `NOTA_MEDICA` | `EVOLUCION` |
| HOS | Resumen de estancia | `RESUMEN_ESTANCIA` | `null` |
| QX | Nota anestésica | `NOTA_ANESTESICA` | `null` |
| QX | Nota postoperatoria | `NOTA_POSTOPERATORIA` | `null` |
| QX | Incidencia | `INCIDENCIA_QUIRURGICA` | `null` |

Otros tipos aceptados: `HISTORIA_CLINICA`, `NOTA_ENFERMERIA`, `CONSENTIMIENTO`.

### 4.2 Resultado de estudio o nota social (IMG, TS)

`POST /api/documentos-adjuntos`

```json
{ "data": { "type": "documentoAdjunto", "attributes": {
  "moduloOrigen": "IMG", "folioReferencia": "IMG-2026-000455", "pacienteUuid": "7154c24d-dd56-41fd-bc27-06bfce64f5a2",
  "tipoDocumento": "RESULTADO_IMAGENOLOGIA", "autorPersonalUuid": "c3d4e5f6-a7b8-4c9d-8e1f-2a3b4c5d6e7f",
  "fechaDocumento": "2026-12-11", "titulo": "Ultrasonido abdominal", "folioOrden": "IMG-2026-000455",
  "referenciaImagenes": { "dicomStudyInstanceUid": "1.2.840...", "pacsStudyId": "pacs-study-98765" },
  "contenido": { "estado": "INFORMADA", "informe": { "hallazgos": "...", "impresion": "..." } },
  "archivo": null } } }
```

Respuesta 201: `folioDocumento` y `estado: "REGISTRADO"`.

- **Imagenología:** manden el resultado solo cuando esté `INFORMADA`.
- **Trabajo Social:** `moduloOrigen: "TS"`, `tipoDocumento: "NOTA_TRABAJO_SOCIAL"`; `folioOrden` y `referenciaImagenes` no se mandan.
- `archivo` es opcional: `{ "nombre", "tipoMime", "contenidoBase64" }`, PDF, PNG o JPG de hasta 10 MB.

### 4.3 Abrir expediente (CE, URG)

`POST /api/pacientes`

```json
{ "data": { "type": "paciente", "attributes": {
  "moduloOrigen": "URG", "folioReferencia": "URG-20261211-00000123",
  "nombre": "Rosa", "apellidoPaterno": "Martínez", "apellidoMaterno": "Delgado",
  "curp": "MADR850312MDGRLSA1", "fechaNacimiento": "1985-03-12", "sexo": "F",
  "grupoSanguineo": null, "rh": null, "telefono": "6181234567" } } }
```

Respuesta 201: `pacienteUuid`, `numeroExpediente`, `estadoExpediente`, `derechohabienciaValidada`. Si la CURP ya existe: 409 `EXPEDIENTE_DUPLICADO`; búsquenla con 3.1. `sexo`: `F` o `M` (M = Masculino).

**Paciente sin identificar:** manden `"identificado": false`, `"sexo": null`, `"edadAproximadaAnios": 40` y `"descripcion"`, sin nombre ni CURP.

### 4.4 Fallecimiento (URG, HOS, QX)

`POST /api/fallecimientos`

```json
{ "data": { "type": "fallecimiento", "attributes": {
  "moduloOrigen": "URG", "folioReferencia": "URG-20261211-00000123-DEF", "pacienteUuid": "7154c24d-dd56-41fd-bc27-06bfce64f5a2",
  "fechaHoraFallecimiento": "2026-12-10T15:10:00", "causaCie10": "I21.9",
  "medicoCertificaPersonalUuid": "b2c3d4e5-f6a7-4b8c-9d0e-1f2a3b4c5d6e" } } }
```

`fechaHoraFallecimiento` no puede ser futura. Manden **antes** sus demás documentos: después del fallecimiento ya no se aceptan (409).

## 5. Errores

```json
{ "errors": [ { "code": "PACIENTE_NO_ENCONTRADO", "title": "Paciente no encontrado", "detail": "No existe el paciente ...", "status": 404 } ] }
```

| Código | Qué revisar |
|---|---|
| 400 | Un campo está mal; `detail` dice cuál |
| 401 | Falta el token, venció (60 min) o es de otra Seguridad |
| 403 `MODULO_NO_COINCIDE` | `moduloOrigen` no es el módulo de su token |
| 403 `SIN_PERMISO` | Su módulo no usa esa operación (tabla 2) |
| 404 | No existe el paciente o documento. Si era un envío, consérvenlo y reintenten |
| 409 | Paciente fallecido, expediente duplicado o no editable |
| 429 | Demasiadas peticiones; esperen un minuto |
| 500 | Error nuestro: avísennos con la hora y la ruta |

## 6. Primera prueba

1. Abran `/health` en el navegador. Si no abre, pídannos la dirección actual: puede cambiar.
2. Con su token, busquen un paciente (3.1).
3. Con su `pacienteUuid`, hagan su consulta o envío.

```bash
curl http://<IP>:5104/api/pacientes?nombre=martinez -H "Authorization: Bearer <token>"
```
