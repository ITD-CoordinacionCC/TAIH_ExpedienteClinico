# CLAUDE.md — Módulo Expediente Clínico (`EXP`) · Proyecto Hospitalin TAI

Documento técnico único para programar la API del módulo **Expediente Clínico**. Si algo no está aquí ni en `CONTRATO-HOSPITAL.md`, **no se supone**: se anota en la sección 12 y se pregunta al equipo (nota del profesor: "nunca obviar o suponer").

Fecha de este diseño: 9 de diciembre de 2026. Estado: decisiones cerradas por el equipo; lo único abierto está en la sección 12.

---

## 0. Cómo trabajar con este repositorio

- Este archivo manda sobre cualquier diseño anterior. El diseño relacional en PostgreSQL (`expediente_clinico.sql`) **está obsoleto**: el profesor exige base de datos **NoSQL**. Solo sirve como referencia de qué entidades existen.
- La sección 11.4 del `CONTRATO-HOSPITAL.md` (endpoints EXP-1 a EXP-9) es **ley entre módulos**: nombres de campos, rutas y códigos no se cambian sin avisar a los otros equipos. Aquí se repite completa en la sección 7.
- Entregar archivos completos corregidos, no fragmentos sueltos (preferencia de la responsable del módulo).
- Requisitos del profesor para todo el proyecto:
  1. Arquitectura **CQRS** distribuyendo consultas con la librería **MediatR**.
  2. Distribuir la demanda con una **réplica** de la base de datos.
  3. **Auditoría de código** contra los estándares vistos en el semestre (nombres claros, capas separadas, sin lógica en controladores, pruebas, manejo de errores, sin secretos en el repositorio).
  4. Base de datos **NoSQL**.
- Lo que **no sabemos** del repositorio y hay que verificar al abrirlo: versión de .NET, estructura de carpetas ya creada, ramas. Si el repo ya tiene esqueleto, se respeta; si está vacío, se crea la estructura de la sección 2.

---

## 1. Resumen del módulo

El hospital se modela como una institución tipo ISSSTE: **solo atiende derechohabientes**. Expediente Clínico es el módulo donde vive el expediente electrónico del paciente (solo electrónico; los documentos en papel se digitalizan y se adjuntan; la gestión de expedientes físicos está fuera de alcance).

Lo que hace Expediente:
- Es **dueño del paciente y de su UUID** (`pacienteUuid`), la llave con la que se integran todos los módulos.
- Abre y mantiene expedientes (identificación, contacto, estado).
- Guarda documentación clínica completa: historia clínica, notas médicas, notas de enfermería, consentimientos, notas anestésicas/postoperatorias, incidencias quirúrgicas, fallecimiento.
- Guarda copia **completa** de resultados de Imagenología y laboratorio y de notas de Trabajo Social (sin ofrecer resúmenes de ellos).
- Guarda grupo sanguíneo y Rh, peso y talla (cada medición con fecha), alergias, padecimientos crónicos, diagnósticos vigentes y fallecimiento.
- Controla quién ve qué (mínimo necesario por rol), firma/cierra notas, corrige con addendum, atiende solicitudes de instancias, genera reportes, clasifica activo/pasivo, depura por plazo, respalda y restaura.

Lo que **NO** hace (para que ningún módulo espere algo):
- No registra recetas ni dispensación (es de **Farmacia**; CU-36 salió).
- No actualiza derechohabiencia (es de **Trabajo Social**; CU-05 salió). Solo la consulta.
- No administra usuarios, roles ni tokens (es de **Seguridad**; CU-14, CU-15 salieron). No guarda bitácora de accesos (auditoría = Seguridad; CU-16 y CU-17 eliminados).
- No gestiona ingresos ni altas hospitalarias (son de **Piso Hospitalario**); solo guarda sus notas como documentos.
- No recibe avisos de reacciones adversas: Farmacia avisa al médico tratante y el médico registra la alergia (CU-07).
- No entrega datos clínicos a Trabajo Social ni el domicilio a ningún módulo.
- No envía notificaciones a otros módulos: **"el que pide, pregunta"** (regla 5 del contrato).

### Casos de uso vigentes (25)

CU-01, 02, 03, 04, 06, 07, 08, 09, 10, 11, 12, 18, 19, 20, 21, 22, 23, 24, 25, 26, 28, 30, 35, 39, 40.
**Los números no se renumeran** (otros equipos los citan). Fuera de Expediente: CU-05 (→ Trabajo Social), CU-13 (descartado), CU-14 y CU-15 (→ Seguridad), CU-16, 17, 27, 29, 31, 32, 33, 34, 37, 38 (eliminados), CU-36 (→ Farmacia). CU-29 (copia o resumen) se eliminó por duplicado: la generación de copias queda en el paso 4 de CU-28.

### Stack y arquitectura

- **.NET** (versión: la del repo; si está vacío, .NET 8 LTS) · ASP.NET Core Web API · **MediatR** · **FluentValidation** · **MongoDB.Driver** · JWT Bearer (HS256) · Serilog (opcional) · xUnit + Moq/NSubstitute + Testcontainers o Mongo2Go para pruebas.
- **Puerto 5104**, `client_id` `expediente`, base `hospital_expediente`, réplica de lectura `hospital_expediente_lectura` (nombre del contrato; en MongoDB es el mismo replica set leído desde el secundario, ver 1.1).
- **Sin redirección a https** (regla del contrato). La llave JWT **nunca** va en el repositorio: variable de entorno / GitHub secret.
- **CQRS con MediatR**:
  - **Commands** (`IRequest<Result<T>>`): escriben en el **primario**. Ejemplos: `AbrirExpedienteCommand`, `RegistrarDocumentoClinicoCommand`.
  - **Queries** (`IRequest<Result<T>>`): leen del **secundario** (`ReadPreference.SecondaryPreferred`). Ejemplos: `BuscarPacientesQuery`, `ObtenerResumenClinicoQuery`.
  - Controladores delgados: solo reciben, llaman `_mediator.Send(...)` y traducen `Result` a HTTP. Cero lógica de negocio en controladores.
  - Pipeline behaviors de MediatR: `ValidationBehavior` (FluentValidation → 400), `LoggingBehavior`, `AuthorizationBehavior` (permiso requerido por request → 403).
  - La idempotencia (`moduloOrigen` + `folioReferencia`) se consulta **en el primario**, nunca en la réplica (retraso de replicación).

#### 1.1 Réplica (MongoDB replica set)

- Desarrollo: `docker-compose` con replica set `rs0` de 3 nodos (`mongo1` primario, `mongo2` secundario, `mongo3` secundario o árbitro). Un replica set de 2 nodos no elige primario de forma fiable: usar 3.
- Cadena de conexión con `replicaSet=rs0`. Dos `IMongoDatabase`: `Escritura` (`ReadPreference.Primary`) y `Lectura` (`ReadPreference.SecondaryPreferred`), ambos sobre `hospital_expediente`. Los handlers de Command usan `Escritura`; los de Query usan `Lectura`.
- Trade-off aceptado: una lectura inmediatamente después de escribir puede venir con retraso de milisegundos. Por eso los Commands devuelven en su respuesta los datos creados, y el chequeo de duplicados lee del primario.

---

## 2. Estructura sugerida de la solución

```
src/
  Expediente.Api/            Controllers, Program.cs, middleware de errores, auth, Swagger
  Expediente.Application/    Commands, Queries, Handlers, Validators, Behaviors, DTOs, Result<T>, interfaces
  Expediente.Domain/         Entidades de dominio, enums/catálogos, reglas (sin dependencias)
  Expediente.Infrastructure/ Mongo (colecciones, índices, repositorios), clientes externos (Simulado/HTTP), folios
tests/
  Expediente.UnitTests/      Handlers, validadores, reglas de visibilidad
  Expediente.IntegrationTests/ Endpoints contra Mongo de prueba
docker-compose.yml           replica set rs0 + api
```

Convenciones: carpeta por caso de uso dentro de `Application/Features/<Area>/<Caso>/`. Nombres de clase en español de dominio ya usado (Paciente, Documento, Alergia). Campos JSON en **camelCase**.

---

## 3. Convenciones del contrato (obligatorias)

- **Formato JSON de éxito:** `{ "data": { "type": "...", "attributes": { ... } } }`. En listas, `attributes` es un arreglo.
- **Formato de error:** `{ "errors": [ { "code": "PACIENTE_NO_ENCONTRADO", "title": "...", "detail": "...", "status": 404 } ] }`.
- **Códigos HTTP permitidos:** 200, 201, 400, 401, 403, 404, 409, 429, 500.
- **Fechas y horas:** ISO **local sin zona** (`2026-12-10T09:00:00`), sin `Z` y sin offset. Fechas sin hora: `2026-12-10`. Ver 4.0 sobre cómo se guardan.
- **Enums:** `UPPER_SNAKE` sin acentos. Catálogos de la sección 8 del contrato: `sexo` = `F` | `M`; `grupoSanguineo` = `A` | `B` | `AB` | `O`; `rh` = `POSITIVO` | `NEGATIVO`.
- **Folios:** empiezan con el código del módulo (`EXP-...`), **máximo 30 caracteres**. **UUID:** 36 caracteres, minúsculas, con guiones.
- **JWT:** HS256, `iss=hospital-seguridad`, `aud=hospital-api`, claims `sub`, `modulo`, `rol`, `personalUuid`. Llave compartida (≥64 caracteres) por mensaje privado; en configuración `Jwt:Key` desde variable de entorno `JWT_KEY`. Los otros módulos llaman con **token de servicio**: `rol=SERVICIO`, `modulo=<código del módulo>`, **sin** `personalUuid` (por eso los documentos de otros módulos traen `autorPersonalUuid` en el cuerpo).
- **Idempotencia:** un POST repetido se detecta por `moduloOrigen` + `folioReferencia`: si existe, **200** con el mismo folio/respuesta; si no, **201**.
- **Timeout** de llamadas salientes a otros módulos: 5 segundos.
- **Llamadas externas:** cada una detrás de una **interfaz** con dos implementaciones, `Simulado` y `Http`, elegida por configuración (`Integraciones:<Nombre>:Modo`). Mientras el otro módulo no tenga la API, queda `Simulado` (regla 6) y se anota en la sección 13 del contrato.
- **Códigos de módulo** usados: `EXP` (nosotros), `CE` (Consulta Externa), `URG` (Urgencias), `HOS` (Piso Hospitalario), `QX` (Quirófano), `IMG` (Imagenología), `FAR` (Farmacia), `TS` (Trabajo Social), `SEG` (Seguridad). Verificar los códigos reales de CE/HOS/FAR/TS en el contrato antes de poner la lista final en configuración.

---

## 4. Base de datos NoSQL (MongoDB)

Motor: **MongoDB**, base `hospital_expediente`. Se eligió porque los documentos clínicos son heterogéneos (cada módulo manda un `contenido` distinto que hay que guardar completo, tal como llega) y porque un replica set da la réplica de lectura que pide el profesor.

### 4.0 Reglas generales de modelado

- `_id`: `ObjectId` generado por Mongo en todas las colecciones **excepto** donde se indica. Las llaves de negocio (UUID, folios) son campos con índice único.
- **Fechas del contrato** (`fechaHora`, `fechaNacimiento`, `fechaDocumento`, etc.) se guardan como **string ISO sin zona** exactamente como llegan (`"2026-12-10T15:10:00"`). Ordenan bien lexicográficamente y evitan conversiones de zona. Los campos de auditoría del servidor (`creadoEn`, `actualizadoEn`) se guardan como `DateTime` UTC (`BsonDateTime`) y se convierten a hora local de Durango (America/Mexico_City) sin zona al responder.
- `contenido` de documentos: `BsonDocument` libre, se guarda **completo y sin modificar**.
- **Inmutabilidad:** un documento `FIRMADO` o `REGISTRADO` no se modifica ni se borra jamás; solo se agregan addenda.
- Referencias entre colecciones por `pacienteUuid` (string de 36), no por `ObjectId`. No hay llaves foráneas en Mongo: la integridad la valida el handler (el paciente debe existir) y se cubre con índices.
- Tipos abajo: `string`, `int`, `double`, `bool`, `date` (string ISO), `datetime-utc` (BsonDateTime), `object`, `array<...>`.

### 4.1 Colección `pacientes` (expediente + identidad; un documento por paciente)

Un paciente tiene exactamente un expediente, por eso van en el mismo documento.

| Campo | Tipo | Obligatorio | Notas |
|---|---|---|---|
| `_id` | ObjectId | sí | |
| `pacienteUuid` | string(36) | sí | **Único.** UUID v4 minúsculas generado por EXP. Llave de integración. |
| `numeroExpediente` | string | sí | **Único.** `EXP-AAAA-NNNNNN` (6 dígitos, contador anual). |
| `nombre` | string | sí | |
| `apellidoPaterno` | string | sí | |
| `apellidoMaterno` | string | no | |
| `curp` | string(18) | sí | **Único.** Mayúsculas, validada con regex (ver 5). |
| `fechaNacimiento` | date | sí | `YYYY-MM-DD`, no futura. |
| `sexo` | string | sí | `F` \| `M`. |
| `grupoSanguineo` | string\|null | no | `A` `B` `AB` `O`. |
| `rh` | string\|null | no | `POSITIVO` \| `NEGATIVO`. |
| `domicilio` | object\|null | no | `{ calle, numero, colonia, municipio, estado, codigoPostal }`. **Nunca se entrega a otros módulos.** |
| `contacto` | object\|null | no | `{ telefono, correo }`. Solo TS lo recibe (teléfono y persona responsable). |
| `personaResponsable` | object\|null | no | `{ nombre, parentesco, telefono }`. |
| `estadoExpediente` | string | sí | `ACTIVO` \| `PASIVO` \| `BLOQUEADO` \| `EN_DEPURACION`. Inicia `ACTIVO`. |
| `derechohabienciaValidada` | bool | sí | `false` si lo abrió CE/URG sin que Registro validara (CU-01 flujo 2b). |
| `derechohabiencia` | object\|null | no | Copia de lo consultado a TS en el momento: `{ numeroAfiliacion, tipo, vigente, vigenteHasta, clinicaAdscripcion, consultadoEn }`. Es copia de consulta, **no** se actualiza desde aquí. |
| `fallecido` | bool | sí | Inicia `false`. |
| `fechaFallecimiento` | date(hora)\|null | no | `YYYY-MM-DDTHH:mm:ss`. |
| `origen` | object | sí | `{ moduloOrigen, folioReferencia }` de quien lo abrió (`REGISTRO` si lo abrió Registro desde la UI, con folio generado). **Índice único** compuesto. |
| `ultimaActividad` | datetime-utc | sí | Se actualiza al recibir cualquier documento; sirve para CU-22. |
| `historialCambios` | array<object> | sí | CU-04. Cada cambio: `{ fecha(datetime-utc), personalUuid, campo, valorAnterior, valorNuevo }`. |
| `creadoEn` / `creadoPorPersonalUuid` | datetime-utc / string | sí | Quien abrió. |
| `actualizadoEn` | datetime-utc | sí | |

**Índices:** `pacienteUuid` único · `numeroExpediente` único · `curp` único · `origen.moduloOrigen + origen.folioReferencia` único · texto/compuesto en `apellidoPaterno + apellidoMaterno + nombre` (búsqueda por nombre, insensible a mayúsculas con collation `es`, strength 1) · `estadoExpediente` · `derechohabiencia.numeroAfiliacion`.

### 4.2 Colección `mediciones` (peso, talla y signos vitales con fecha)

Se llena automáticamente cuando un documento trae `contenido.signosVitales` (y desde CU-10). Una fila por medición.

| Campo | Tipo | Obligatorio | Notas |
|---|---|---|---|
| `_id` | ObjectId | sí | |
| `pacienteUuid` | string(36) | sí | |
| `fechaHora` | date(hora) | sí | `fechaHora` del documento de origen. |
| `pesoKg` | double\|null | no | > 0 y ≤ 700. |
| `tallaCm` | double\|null | no | > 0 y ≤ 300. |
| `signosVitales` | object\|null | no | Los demás valores tal como llegaron (tensión, FC, FR, temperatura, saturación). |
| `folioDocumento` | string | sí | Documento de origen. |
| `moduloOrigen` | string | sí | |
| `creadoEn` | datetime-utc | sí | |

**Índices:** `pacienteUuid + fechaHora` descendente. El resumen (EXP-4) toma la **última medición con `pesoKg` no nulo** como `pesoKg`/`fechaMedicionPeso` y la última con `tallaCm` no nula como `tallaCm`.

### 4.3 Colección `alergias`

| Campo | Tipo | Obligatorio | Notas |
|---|---|---|---|
| `_id` | ObjectId | sí | |
| `pacienteUuid` | string(36) | sí | |
| `sustancia` | string | sí | |
| `reaccion` | string | no | |
| `gravedad` | string | sí | `LEVE` \| `MODERADA` \| `GRAVE` (**no** `SEVERA`; Farmacia debe mapear). |
| `activa` | bool | sí | Inicia `true`. Una alergia no se borra: se inactiva. |
| `registradaPorPersonalUuid` | string | sí | |
| `folioDocumentoOrigen` | string\|null | no | Historia clínica o nota donde se registró. |
| `creadoEn` / `actualizadoEn` | datetime-utc | sí | |

**Índices:** `pacienteUuid + activa`. Único `pacienteUuid + sustanciaNormalizada` (minúsculas sin acentos) para no duplicar.

### 4.4 Colección `diagnosticos` (diagnósticos vigentes y padecimientos crónicos)

Se alimenta de `contenido.diagnosticos` de las notas médicas (CU-09) y de registro manual de crónicos.

| Campo | Tipo | Obligatorio | Notas |
|---|---|---|---|
| `_id` | ObjectId | sí | |
| `pacienteUuid` | string(36) | sí | |
| `codigoCie10` | string\|null | no | Debe existir en `catalogo_cie10`; si no, `null` y `enRevision=true` (CU-09 flujo 1a). |
| `descripcion` | string | sí | |
| `tipo` | string\|null | no | `PRINCIPAL` \| `SECUNDARIO`. |
| `certeza` | string\|null | no | `PRESUNTIVO` \| `DEFINITIVO`. |
| `cronico` | bool | sí | `true` aparece en `padecimientosCronicos`. |
| `vigente` | bool | sí | Aparece en `diagnosticosVigentes`. |
| `enRevision` | bool | sí | Texto libre pendiente de revisar. |
| `fecha` | date | sí | `YYYY-MM-DD` de la nota. |
| `folioDocumento` | string | sí | |
| `creadoEn` | datetime-utc | sí | |

**Índices:** `pacienteUuid + vigente`, `pacienteUuid + cronico`.

### 4.5 Colección `documentos` (clínicos y adjuntos; el núcleo)

Una sola colección para EXP-5 y EXP-6, distinguida por `categoria`.

| Campo | Tipo | Obligatorio | Notas |
|---|---|---|---|
| `_id` | ObjectId | sí | |
| `folioDocumento` | string | sí | **Único.** `EXP-AAAA-NNNNNN` con contador anual **propio de documentos** (distinto al de expedientes; se distinguen por endpoint). |
| `pacienteUuid` | string(36) | sí | |
| `categoria` | string | sí | `CLINICO` (EXP-5, EXP-8) \| `ADJUNTO` (EXP-6). |
| `tipoDocumento` | string | sí | Clínicos: `HISTORIA_CLINICA`, `NOTA_MEDICA`, `NOTA_ENFERMERIA`, `CONSENTIMIENTO`, `NOTA_ANESTESICA`, `NOTA_POSTOPERATORIA`, `INCIDENCIA_QUIRURGICA`, `FALLECIMIENTO` (interno, lo crea EXP-8). Adjuntos: `RESULTADO_IMAGENOLOGIA`, `RESULTADO_LABORATORIO`, `NOTA_TRABAJO_SOCIAL`, `OTRO`. |
| `tipoNota` | string\|null | no | Solo con `NOTA_MEDICA`: `CONSULTA` \| `EVOLUCION` \| `INTERCONSULTA` \| `REFERENCIA`. |
| `moduloOrigen` | string | sí | Código de módulo; `EXP` si lo capturó un usuario de Expediente. |
| `folioReferencia` | string(≤30) | sí | Del módulo de origen. **Índice único** con `moduloOrigen`. Para documentos de usuarios EXP se genera `EXP-UI-<guid corto>`. |
| `autorPersonalUuid` | string(36) | sí | No se valida que exista (TS-B es solo para mostrar). |
| `fechaHora` | date(hora) | sí* | EXP-5 y EXP-8. |
| `fechaDocumento` | date | sí* | EXP-6 (*uno de los dos según categoría). |
| `titulo` | string\|null | no | EXP-6. |
| `folioOrden` | string\|null | no | EXP-6: orden de estudio de origen (CU-35). |
| `referenciaImagenes` | string\|null | no | EXP-6 Imagenología: URL a las imágenes. Las imágenes **no** se guardan en EXP. |
| `contenido` | object (BsonDocument) | sí | Libre; **se guarda completo**. |
| `archivo` | object\|null | no | `{ nombre, tipoMime, tamanoBytes, sha256, gridFsId }`. El binario va a **GridFS** (bucket `archivos`), no embebido. Tipos permitidos: `application/pdf`, `image/png`, `image/jpeg`; tamaño máximo configurable (10 MB por defecto). |
| `estado` | string | sí | `BORRADOR` (capturado por usuario EXP, aún sin firmar) \| `FIRMADO` (clínicos recibidos de otro módulo o firmados) \| `REGISTRADO` (adjuntos). |
| `firmadoEn` | datetime-utc\|null | no | |
| `firmadoPorPersonalUuid` | string\|null | no | |
| `addenda` | array<object> | sí | Inicia `[]`. Ver 4.6. |
| `creadoEn` | datetime-utc | sí | |

**Índices:** `folioDocumento` único · `moduloOrigen + folioReferencia` único · `pacienteUuid + fechaHora` (descendente) · `pacienteUuid + tipoDocumento + fechaHora` · `autorPersonalUuid`.

**Validación de `tipoDocumento` según quién escribe:** CE/URG/HOS/QX → solo categoría `CLINICO`; IMG/TS → solo `ADJUNTO` con los tipos indicados (IMG: `RESULTADO_IMAGENOLOGIA` y `RESULTADO_LABORATORIO`; TS: `NOTA_TRABAJO_SOCIAL`; `OTRO` solo usuarios EXP). Ver permisos en 6.

### 4.6 Addendum (embebido en `documentos.addenda` + colección `solicitudes_addendum`)

Elemento de `addenda`: `{ addendumId(guid), texto, autorPersonalUuid, autorizadoPorPersonalUuid, solicitudId, fechaHora(datetime-utc), motivo }`. Nunca se edita ni se borra.

Colección `solicitudes_addendum` (CU-26):

| Campo | Tipo | Notas |
|---|---|---|
| `_id` | ObjectId | |
| `folioDocumento` | string | Nota firmada a corregir. |
| `pacienteUuid` | string(36) | |
| `solicitadaPorPersonalUuid` | string | Debe ser el **autor** de la nota. |
| `motivo` | string | Obligatorio. |
| `estado` | string | `PENDIENTE` \| `AUTORIZADA` \| `RECHAZADA` \| `CAPTURADA`. |
| `resueltaPorPersonalUuid` | string\|null | Responsable del Expediente. |
| `motivoRechazo` | string\|null | Obligatorio si `RECHAZADA`. |
| `creadoEn` / `resueltaEn` | datetime-utc | |

**Índices:** `folioDocumento + estado`, `estado`.

### 4.7 Colección `accesos_emergencia` (CU-18)

`{ _id, pacienteUuid, solicitanteIdentidad: {personalUuid, rol}, motivo (obligatorio), inicio (datetime-utc), expiraEn (datetime-utc, p. ej. inicio + 2 h configurable), excepcional: true, estadoRevision: PENDIENTE | REVISADO, revisadoPorPersonalUuid|null, revisadoEn|null, comentarioRevision|null }`. **Índices:** `pacienteUuid + personalUuid + expiraEn`, `estadoRevision`.

### 4.8 Colección `solicitudes_instancia` (CU-28; incluye la generación de copia que antes era CU-29)

`{ _id, folioSolicitud (único, EXP-SOL-AAAA-NNNNNN), pacienteUuid, solicitante (nombre, institución), fundamento (obligatorio), fechaSolicitud, estado: REGISTRADA | APROBADA | RECHAZADA | ENTREGADA | DEVUELTA, resueltaPorPersonalUuid, motivoResolucion, documentosIncluidos: array<folioDocumento>, entrega: { fecha, folioCopia, archivoGridFsId, entregadoPorPersonalUuid } | null }`. **Índices:** `folioSolicitud` único, `pacienteUuid`, `estado`.

### 4.9 Colección `depuraciones` (CU-24) y `respaldos` (CU-23)

- `depuraciones`: `{ _id, folioActa (único), pacienteUuid, ultimoActoMedico (date), plazoAnios (5 por defecto), decision: BAJA | ARCHIVO_HISTORICO, autorizadaPorPersonalUuid, fecha, procesoLegalAbierto: bool }`.
- `respaldos`: `{ _id, fecha, tipo: AUTOMATICO | MANUAL, ruta, tamanoBytes, sha256, estado: OK | FALLIDO, detalleError, restauradoEn|null, verificacionIntegridad: OK | FALLIDA|null }`.

### 4.10 Colección `catalogo_cie10` y `contadores`

- `catalogo_cie10`: `{ _id: <codigo>, codigo (único, p. ej. "E11.9"), descripcion, activo }`. Se carga con un seed (JSON/CSV) al iniciar. El catálogo lo administra Expediente.
- `contadores`: `{ _id: "<serie>-<año>", valor: int }`. Series: `expediente`, `documento`, `solicitud`, `depuracion`. Se incrementa **atómicamente** con `FindOneAndUpdate` (`$inc`, `upsert: true`, `ReturnDocument.After`). Formato de salida `EXP-{año}-{valor:D6}`.

### 4.11 Mapa de relaciones

```
pacientes (pacienteUuid) 1 ──── N documentos          (pacienteUuid)
                         1 ──── N mediciones          (pacienteUuid)
                         1 ──── N alergias            (pacienteUuid)
                         1 ──── N diagnosticos        (pacienteUuid)
                         1 ──── N accesos_emergencia  (pacienteUuid)
                         1 ──── N solicitudes_instancia / depuraciones
documentos (folioDocumento) 1 ── N solicitudes_addendum (folioDocumento)
documentos.addenda: embebido (1 ── N)
documentos.archivo.gridFsId → GridFS bucket "archivos"
diagnosticos.codigoCie10 → catalogo_cie10.codigo
```

---

## 5. Reglas de negocio y validaciones

### 5.1 Reglas transversales

1. **Autenticación:** toda operación exige JWT válido de Seguridad (`iss`, `aud`, firma, expiración). Sin token o inválido: **401**.
2. **Autorización:** cada operación exige un permiso `EXP_*` (sección 6). Sin permiso: **403**, sin entregar ningún dato.
3. **Autoría:** todo documento guarda `autorPersonalUuid`, fecha/hora, `moduloOrigen`. Una vez firmado nada de eso cambia.
4. **Mínimo necesario:** cada rol/módulo ve solo lo que necesita (6.3).
5. **Paciente fallecido:** no se aceptan documentos nuevos ni atenciones (**409** `PACIENTE_FALLECIDO`). La corrección se hace con addendum.
6. **Expediente `BLOQUEADO` o `EN_DEPURACION`:** consultable, **no editable** (CU-19 flujo 2a); los POST de documentos devuelven 409 `EXPEDIENTE_NO_EDITABLE`. Un expediente `PASIVO` que recibe un documento vuelve a `ACTIVO` (CU-22 flujo 3a).
7. **Idempotencia** en todos los POST de otros módulos por `moduloOrigen + folioReferencia` (200 con el mismo resultado si existe).
8. **`moduloOrigen` debe coincidir** con el claim `modulo` del token de servicio; si no, **403**.
9. **Documentos de otros módulos** se guardan como `FIRMADO` (los firma su autor desde su módulo); los de adjuntos como `REGISTRADO`.
10. **No se borra nada clínico.** Solo estados, inactivación y addenda.
11. **Rate limiting:** responder **429** con límite configurable por módulo (ASP.NET Core `RateLimiter`).
12. **Errores 500** nunca filtran stack trace; se registran y se devuelve `errors[0].code = "ERROR_INTERNO"`.

### 5.2 Validaciones de campos

- `curp`: 18 caracteres, mayúsculas, regex `^[A-Z]{4}\d{6}[HM][A-Z]{2}[B-DF-HJ-NP-TV-Z]{3}[A-Z0-9]\d$`. **No** se cruza con `sexo` (el catálogo del contrato usa `F`/`M` y la CURP usa `H`/`M`; ver sección 12).
- `fechaNacimiento`: formato `YYYY-MM-DD`, no futura, no anterior a 1900.
- `sexo`: `F` \| `M`. `grupoSanguineo`/`rh`: catálogos arriba; ambos pueden ser `null`; si viene uno y no el otro, se acepta (se guarda como llegó).
- `telefono`: 10 dígitos si viene.
- `pacienteUuid` en rutas y cuerpos: UUID de 36 caracteres en minúsculas; si no, **400**.
- `folioReferencia`: no vacío, ≤ 30 caracteres, **debe empezar con el código del módulo** (`QX-...`); si no, **400**.
- `fechaHora`/`fechaDocumento`: ISO local **sin** `Z` ni offset; si trae `Z` u offset, **400**.
- `autorPersonalUuid`: UUID de 36 caracteres (solo formato).
- `contenido`: objeto JSON no nulo; tamaño máximo configurable (1 MB por defecto) → 400 si lo excede.
- `signosVitales` (si viene en `contenido`): `pesoKg` en (0, 700], `tallaCm` en (0, 300]; otros signos son numéricos si vienen. Si el rango falla, **400** (el documento no se guarda).
- `diagnosticos[]`: `tipo` ∈ {PRINCIPAL, SECUNDARIO}, `certeza` ∈ {PRESUNTIVO, DEFINITIVO}, `codigoCie10` que no exista → se guarda con `enRevision=true` (no se rechaza).
- `archivo`: tipo MIME y tamaño permitidos; si no, **400** (CU-12 flujo 2a).
- `tipoDocumento` y `tipoNota`: solo valores del catálogo; `tipoNota` solo con `NOTA_MEDICA` (con otro tipo debe ser `null`).
- Orden estricto de comprobación: 401 → 403 → 400 (forma) → 404 (paciente) → 409 (estado/duplicado) → éxito.

### 5.3 Efectos secundarios al guardar un documento (EXP-5/EXP-6)

Dentro del mismo Command, en orden:
1. Verificar paciente (404) y estado (409).
2. Buscar duplicado por `moduloOrigen + folioReferencia` en el primario → 200.
3. Generar `folioDocumento`, insertar en `documentos`.
4. Si `contenido.signosVitales` existe → insertar fila en `mediciones`.
5. Si `tipoDocumento = NOTA_MEDICA` y `contenido.diagnosticos` existe → upsert en `diagnosticos`.
6. Actualizar `pacientes.ultimaActividad` (y pasar `PASIVO` → `ACTIVO`).
7. Si hay `archivo`, el binario se guarda en GridFS **antes** del insert del documento (si falla el insert, se borra el binario).

Mongo sin transacción entre colecciones en dev local de un nodo; con replica set se usan **transacciones** (`IClientSessionHandle`) para los pasos 3–6.

### 5.4 Resumen clínico (EXP-4): cómo se arma

- `edadAnios`: calculada al momento con `fechaNacimiento` (fecha local de Durango).
- `pesoKg`/`fechaMedicionPeso`/`tallaCm`: ver 4.2. `null` si nunca se midió.
- `alergias`: de `alergias` con `activa=true` (`sustancia`, `reaccion`, `gravedad`).
- `padecimientosCronicos`: de `diagnosticos` con `cronico=true` (`codigoCie10`, `descripcion`).
- `diagnosticosVigentes`: de `diagnosticos` con `vigente=true` (`codigoCie10`, `descripcion`, `fecha`).
- `ultimaAtencion`: `{ fecha, moduloOrigen }` del documento clínico más reciente.
- **No** incluye medicamentos ni recetas (Farmacia) ni estudios (se leen con EXP-9). **No** disponible para TS (403).

### 5.5 Reglas por caso de uso

| CU | Regla |
|---|---|
| CU-01 | Consulta derechohabiencia por `curp` o `numeroAfiliacion` (TS-A). Vencida o inexistente → **rechazar y no abrir expediente**. Fuente caída → permitir reintentar o continuar con `derechohabienciaValidada=false` (pendiente de validar). Expediente solo consulta, nunca modifica. |
| CU-02 | Abre Registro; CE y URG también pueden (EXP-3). CURP duplicada → 409 `EXPEDIENTE_DUPLICADO` y se muestra el existente (en la UI). Genera `pacienteUuid` y `numeroExpediente`. Captura grupo sanguíneo/Rh si se conocen. Faltan obligatorios → 400. **Solo se valida CURP repetida** (la detección general de duplicados, CU-27, se eliminó). |
| CU-03 | Busca por `curp`, `numeroExpediente`, `numeroAfiliacion` o `nombre` (≥ 3 caracteres; búsqueda de prefijo insensible a mayúsculas/acentos). Al menos un filtro; si no, 400. Sin resultados → lista vacía (`[]`). Resultado filtrado por rol. |
| CU-04 | Edita identificación y contacto (domicilio, teléfono, persona responsable; **no** CURP ni UUID ni número de expediente). Cada cambio se agrega a `historialCambios` con fecha y responsable. |
| CU-06 | Ficha según Anexo C: Registro ve identidad, derechohabiencia y contacto; TS recibe contacto solo por EXP-2. Domicilio solo para usuarios EXP con permiso, nunca para otros módulos. |
| CU-07 | Médico registra historia clínica (antecedentes heredofamiliares, personales patológicos y no patológicos, padecimiento actual, interrogatorio por aparatos y sistemas, exploración física, diagnóstico, pronóstico, indicaciones). Queda `BORRADOR` hasta firmar (CU-25). Aquí se registra también la **alergia** (nueva fila en `alergias`), incluido el aviso de reacción adversa que Farmacia da al médico. |
| CU-08 | Nota médica con `tipoNota` ∈ consulta/evolución/interconsulta/referencia. Fecha/hora/responsable automáticos. |
| CU-09 | Diagnósticos con CIE-10; si no está en catálogo, texto libre con `enRevision=true`. Tratamiento, procedimientos e indicaciones van en `contenido`. |
| CU-10 | Nota de enfermería con signos vitales **incluidos peso y talla** → fila en `mediciones`. Precondición: paciente en atención (urgencias u hospitalización). |
| CU-11 | Consentimiento (`CONSENTIMIENTO`): documento digitalizado firmado por paciente o representante con testigos; si el paciente no puede firmar, se registra motivo y representante legal (en `contenido`). Queda ligado al procedimiento. Lo ven los módulos de atención (6.2). |
| CU-12 | Adjuntar resultados o documentos externos con tipo y fecha; formato/tamaño no permitido → rechazo. |
| CU-18 | Médico sin permiso habitual pide acceso con **motivo obligatorio**; se concede temporal (`expiraEn`), marcado `excepcional`, y queda pendiente de revisión por el Responsable. Al vencer, el acceso deja de valer sin acción manual. |
| CU-19 | Lista y abre documentos que el rol puede ver (6.3). Expediente `EN_DEPURACION`/`BLOQUEADO` → consulta sí, edición no. |
| CU-20 | Resumen y alertas (5.4). Se resaltan alertas críticas (alergias `GRAVE`). |
| CU-21 | Historial de atenciones: documentos clínicos del paciente en orden cronológico descendente (fecha, servicio=`moduloOrigen`, diagnóstico principal del documento si lo trae, médico=`autorPersonalUuid`). **Se calcula desde `documentos`**; no hay colección de atenciones aparte. |
| CU-22 | El sistema **propone** pasar a `PASIVO` los expedientes sin actividad por el periodo configurado (`Expediente:DiasParaPasivo`, por defecto 730). El Responsable confirma; el expediente sigue consultable. Nueva atención → vuelve a `ACTIVO`. |
| CU-23 | Respaldos periódicos de la base (`mongodump` o snapshot del volumen) y restauración elegida por el administrador; tras restaurar, verificar integridad (conteo de documentos y hash). Falla de respaldo → registro `FALLIDO` y notificación al administrador (log/alerta interna; no se notifica a otros módulos). |
| CU-24 | Lista expedientes con plazo cumplido (**5 años** desde el último acto médico, NOM-004). El Responsable autoriza baja o traslado a archivo histórico; se genera acta (`depuraciones`). Con proceso legal abierto se excluye. |
| CU-25 | Firmar y cerrar nota: `BORRADOR` → `FIRMADO`, con validación de credenciales del usuario (el token y el `personalUuid` del firmante deben coincidir con el autor). Tras firmar queda inalterable. Los documentos que llegan de otros módulos se guardan ya `FIRMADO` (los firma su autor en su módulo). |
| CU-26 | Addendum: **solicita** el autor de la nota; **autoriza** el Responsable del Expediente; **captura** el autor. Otra persona solicitando → rechazar (403). Rechazo exige motivo. El original nunca cambia; el addendum guarda fecha, hora, autor y quién autorizó. |
| CU-28 | Responsable registra solicitud (solicitante, fundamento, expediente); verifica; aprueba o rechaza; si aprueba, genera la copia/resumen en **PDF con folio** y registra la entrega. Falta fundamento → `DEVUELTA`. (Absorbe el CU-29.) |
| CU-30 | Reportes: expedientes abiertos, atenciones por servicio, diagnósticos frecuentes, expedientes incompletos, por periodo; exportables. **Datos agregados: sin identidad del paciente.** |
| CU-35 | Recibir resultados de Imagenología (EXP-6): se asocia al paciente y a la orden (`folioOrden`). Paciente inexistente → **404** y el módulo de origen conserva el resultado como pendiente y reintenta. **No hay notificación** al médico solicitante (el que pide, pregunta: lo lee con EXP-9). Se guarda el informe completo y la referencia a las imágenes. |
| CU-39 | Recibir nota o estudio social (EXP-6, `NOTA_TRABAJO_SOCIAL`). Falla de comunicación: TS conserva pendiente y reintenta. |
| CU-40 | Fallecimiento (EXP-8): se guarda como documento `FALLECIMIENTO` firmado, `pacientes.fallecido=true`, `fechaFallecimiento`, `estadoExpediente` no cambia; se bloquean nuevas atenciones. Duplicado → 409. Corrección con addendum (CU-26). El Responsable lo revisa. |

---

## 6. Autenticación, roles y permisos

### 6.1 Permisos (Anexo A, propuestos a Seguridad)

`EXP_PACIENTE_BUSCAR` · `EXP_PACIENTE_CREAR` · `EXP_PACIENTE_EDITAR` · `EXP_FICHA_LEER` · `EXP_HISTORIA_ESCRIBIR` · `EXP_NOTA_MEDICA_ESCRIBIR` · `EXP_NOTA_ENFERMERIA_ESCRIBIR` · `EXP_CONSENTIMIENTO_REGISTRAR` · `EXP_ADJUNTO_REGISTRAR` · `EXP_DOCUMENTO_LEER` · `EXP_RESUMEN_LEER` · `EXP_HISTORIAL_LEER` · `EXP_CLASIFICAR` · `EXP_RESPALDAR` · `EXP_DEPURAR` · `EXP_FIRMAR` · `EXP_ADDENDUM_SOLICITAR` · `EXP_ADDENDUM_AUTORIZAR` · `EXP_EMERGENCIA_SOLICITAR` · `EXP_EMERGENCIA_REVISAR` · `EXP_SOLICITUD_ATENDER` · `EXP_REPORTES` · `EXP_FALLECIMIENTO_REGISTRAR`.
(`EXP_COPIA_GENERAR` se fusiona dentro de `EXP_SOLICITUD_ATENDER` porque CU-29 se eliminó. `EXP_USUARIOS_ADMIN` sale: es de Seguridad.)

### 6.2 Roles → permisos (el token trae el rol; el módulo mapea rol → permisos en código/config)

| Rol | Permisos |
|---|---|
| `EXP_REGISTRO` | PACIENTE_BUSCAR, PACIENTE_CREAR, PACIENTE_EDITAR, FICHA_LEER, HISTORIAL_LEER, ADJUNTO_REGISTRAR |
| `EXP_MEDICO` | PACIENTE_BUSCAR, FICHA_LEER, HISTORIA_ESCRIBIR, NOTA_MEDICA_ESCRIBIR, CONSENTIMIENTO_REGISTRAR, ADJUNTO_REGISTRAR, DOCUMENTO_LEER, RESUMEN_LEER, HISTORIAL_LEER, FIRMAR, ADDENDUM_SOLICITAR, EMERGENCIA_SOLICITAR, FALLECIMIENTO_REGISTRAR |
| `EXP_ENFERMERIA` | PACIENTE_BUSCAR, NOTA_ENFERMERIA_ESCRIBIR, RESUMEN_LEER, DOCUMENTO_LEER, FIRMAR, ADDENDUM_SOLICITAR |
| `EXP_RESPONSABLE` | PACIENTE_BUSCAR, FICHA_LEER, DOCUMENTO_LEER, CLASIFICAR, DEPURAR, ADDENDUM_AUTORIZAR, EMERGENCIA_REVISAR, SOLICITUD_ATENDER, REPORTES |
| `EXP_ADMIN` | RESPALDAR |
| `SERVICIO` | Se rige por la tabla de visibilidad de 6.3 (según el claim `modulo`), no por permisos sueltos. |

El permiso **efectivo** de un usuario sobre un expediente concreto también considera el acceso de emergencia vigente (CU-18).

### 6.3 Visibilidad por módulo (token `SERVICIO`, claim `modulo`)

| Endpoint | Módulos que pueden usarlo |
|---|---|
| EXP-1 Buscar paciente | CE, URG, HOS, QX, IMG, FAR, TS |
| EXP-2 Ficha del paciente | CE, URG, HOS, QX, IMG, FAR, TS. `contacto` solo para TS. `domicilio` nunca. |
| EXP-3 Abrir expediente | CE, URG |
| EXP-4 Resumen clínico | CE, URG, HOS, QX, IMG, FAR (**no** TS) |
| EXP-5 Documento clínico | CE, URG, HOS, QX |
| EXP-6 Adjunto externo | IMG, TS |
| EXP-7 y EXP-9 Consultar documentos | Cada módulo ve los que **él mismo** envió, más resultados de estudios (`RESULTADO_IMAGENOLOGIA`, `RESULTADO_LABORATORIO`) y `CONSENTIMIENTO`. Lo demás: 403. |
| EXP-8 Fallecimiento | URG, HOS, QX |

Las **notas clínicas completas** solo las ven usuarios de Expediente con permiso. La política la define el Responsable del Expediente, la aplica Seguridad con roles y la hace cumplir el módulo en cada operación (403 sin permiso). El acceso de emergencia queda marcado como excepcional.

### 6.4 Qué ve cada rol de usuario (Anexo C)

| Rol | Puede ver | No puede ver |
|---|---|---|
| Registro | Identidad, derechohabiencia, contacto | Notas, diagnósticos, resultados |
| Médico | Todo el expediente clínico del paciente que atiende | Datos administrativos de gestión (reportes, depuración) |
| Enfermería | Resumen y alertas, notas de enfermería, indicaciones | Historia clínica completa |
| Responsable | Documentos (para autorizar addendum, solicitudes, copias) | Edición de notas firmadas |
| Otros módulos | Según 6.3 | Notas clínicas completas |
| Instancia / auditor externo | Solo lo autorizado en CU-28, con fundamento | Acceso directo |
| Derechohabiente | Su copia por CU-28 | Acceso directo |

---

## 7. Endpoints

Base: `http://localhost:5104`. Todos con `Authorization: Bearer <jwt>`. Los endpoints **EXP-1 a EXP-9 son del contrato** (no cambiar). Los de la sección 7.3 son internos de la interfaz de Expediente (propuestos; no están en el contrato porque ningún otro módulo los llama).

### 7.1 Contrato (otros módulos)

**EXP-1. Buscar paciente** · `GET /api/pacientes?curp=&numeroExpediente=&numeroAfiliacion=&nombre=` · CU-03
Al menos un filtro (si no, 400). 200:
```json
{ "data": { "type": "pacientes", "attributes": [
  { "pacienteUuid": "a1b2c3d4-e5f6-4a7b-8c9d-0e1f2a3b4c5d", "numeroExpediente": "EXP-2026-000001",
    "nombreCompleto": "María López Hernández", "curp": "LOHM900101MDGPRR01", "fechaNacimiento": "1990-01-01", "sexo": "F" } ] } }
```
Sin coincidencias: `attributes: []`.

**EXP-2. Ficha del paciente** · `GET /api/pacientes/{pacienteUuid}` · CU-06
200: `type: "paciente"`, attributes `pacienteUuid, numeroExpediente, nombre, apellidoPaterno, apellidoMaterno, curp, fechaNacimiento, sexo, estadoExpediente, fallecido, fechaFallecimiento, contacto`. `contacto` es `null` salvo para TS: `{ "telefono": "6181234567", "personaResponsable": { "nombre": "Juan López", "telefono": "6187654321" } }`. 404 `PACIENTE_NO_ENCONTRADO`.

**EXP-3. Abrir expediente** · `POST /api/pacientes` · CE y URG · CU-02
Petición (`type: "paciente"`): `moduloOrigen, folioReferencia, nombre, apellidoPaterno, apellidoMaterno, curp, fechaNacimiento, sexo, grupoSanguineo (null), rh (null), telefono`.
201: `{ pacienteUuid, numeroExpediente, estadoExpediente: "ACTIVO", derechohabienciaValidada: false }`. Pedido repetido: **200** misma respuesta. CURP existente: **409 `EXPEDIENTE_DUPLICADO`** (quien llama usa EXP-1 para obtener el UUID).

**EXP-4. Resumen clínico y alertas** · `GET /api/pacientes/{pacienteUuid}/resumen-clinico` · CU-20
200 (`type: "resumenClinico"`):
```json
{ "pacienteUuid": "…", "fechaNacimiento": "1990-01-01", "edadAnios": 36, "sexo": "F", "fallecido": false,
  "grupoSanguineo": "O", "rh": "POSITIVO", "pesoKg": 72.5, "tallaCm": 165, "fechaMedicionPeso": "2026-12-07T08:00:00",
  "alergias": [ { "sustancia": "Penicilina", "reaccion": "Urticaria", "gravedad": "GRAVE" } ],
  "padecimientosCronicos": [ { "codigoCie10": "E11", "descripcion": "Diabetes mellitus tipo 2" } ],
  "diagnosticosVigentes": [ { "codigoCie10": "K35.8", "descripcion": "Apendicitis aguda", "fecha": "2026-12-05" } ],
  "ultimaAtencion": { "fecha": "2026-12-01", "moduloOrigen": "CE" } }
```
`grupoSanguineo`, `rh`, `pesoKg`, `tallaCm`, `fechaMedicionPeso` van `null` si no se conocen. Es el dato del expediente; Banco de Sangre confirma con su prueba antes de una transfusión.

**EXP-5. Registrar documento clínico** · `POST /api/documentos-clinicos` · CE, URG, HOS, QX · CU-07 a CU-11
Petición (`type: "documentoClinico"`): `moduloOrigen, folioReferencia, pacienteUuid, tipoDocumento, tipoNota, autorPersonalUuid, fechaHora, contenido`.
`tipoDocumento`: `HISTORIA_CLINICA, NOTA_MEDICA, NOTA_ENFERMERIA, CONSENTIMIENTO, NOTA_ANESTESICA, NOTA_POSTOPERATORIA, INCIDENCIA_QUIRURGICA`. `tipoNota` solo con `NOTA_MEDICA`.
201: `{ folioDocumento: "EXP-2026-000045", estado: "FIRMADO" }`. Repetido: 200 mismo folio. Errores: 400, 404 `PACIENTE_NO_ENCONTRADO`, 409 paciente fallecido.
Convención para Consulta Externa (ENV-003, `NOTA_MEDICA` + `tipoNota=CONSULTA`): dentro de `contenido` deben venir `signosVitales` (con `pesoKg` y `tallaCm`) y `diagnosticos` (con `codigoCie10`, `descripcion`, `tipo`, `certeza`); `receta`, `estudiosSolicitados` y `referencias` se guardan solo como copia informativa (EXP no las valida ni las reenvía).

**EXP-6. Adjuntar resultado o documento externo** · `POST /api/documentos-adjuntos` · IMG y TS · CU-12, 35, 39
Petición (`type: "documentoAdjunto"`): `moduloOrigen, folioReferencia, pacienteUuid, tipoDocumento, autorPersonalUuid, fechaDocumento, titulo, folioOrden, referenciaImagenes, contenido, archivo`.
`tipoDocumento`: `RESULTADO_IMAGENOLOGIA, RESULTADO_LABORATORIO, NOTA_TRABAJO_SOCIAL, OTRO`. `archivo`: `{ nombre, tipoMime, contenidoBase64 }` o `null`.
201: `{ folioDocumento, estado: "REGISTRADO" }`. Repetido: 200. 404 si el paciente no existe (el origen lo conserva pendiente y reintenta).

**EXP-7. Consultar un documento** · `GET /api/documentos-clinicos/{folioDocumento}` · CU-19
200: `folioDocumento, pacienteUuid, tipoDocumento, moduloOrigen, autorPersonalUuid, fechaHora, estado, contenido, addenda`. Aplica visibilidad 6.3 (403 si no corresponde).

**EXP-8. Registrar fallecimiento** · `POST /api/fallecimientos` · URG, HOS, QX · CU-40
Petición (`type: "fallecimiento"`): `moduloOrigen, folioReferencia, pacienteUuid, fechaHoraFallecimiento, causaCie10, medicoCertificaPersonalUuid`.
201: `{ folioDocumento, estadoExpediente: "ACTIVO", fallecido: true }`. Ya fallecido: 409. Corrección: addendum.

**EXP-9. Listar documentos de un paciente** · `GET /api/pacientes/{pacienteUuid}/documentos?tipoDocumento=&desde=` · CU-19
`tipoDocumento` y `desde` (fecha) opcionales. Lista de documentos completos con la forma de EXP-7, del más reciente al más antiguo. Es la vía para leer resultados completos (`tipoDocumento=RESULTADO_LABORATORIO`). Aplica 6.3.

### 7.2 Lo que Expediente consume de otros módulos (propuestas; simuladas hasta que existan)

**TS-A.** `GET /api/derechohabiencias?curp=&numeroAfiliacion=` → lista con `numeroAfiliacion, curp, tipo (TITULAR|PENSIONADO|BENEFICIARIO), vigente, vigenteHasta, clinicaAdscripcion`. Interfaz `IDerechohabienciaClient` (Simulado/Http). El Simulado debe poder devolver vigente, vencida, inexistente y "no disponible" (por configuración o por CURP de prueba) para probar CU-01.

**TS-B.** `GET /api/personal/{personalUuid}` → `personalUuid, nombreCompleto, cedulaProfesional, tipoPersonal`. Interfaz `IPersonalClient` (Simulado/Http). Si no existe, se muestra solo el `autorPersonalUuid`.

Seguridad: Expediente solo **valida** el JWT (firma con la llave común). No consume un endpoint de Seguridad.

### 7.3 Endpoints internos de la interfaz de Expediente (propuestos; JWT de usuario con rol `EXP_*`)

| Caso | Método y ruta | Permiso |
|---|---|---|
| CU-02 (desde Registro) | `POST /api/pacientes` (mismo EXP-3; `moduloOrigen=EXP`, el servidor genera el `folioReferencia`) | PACIENTE_CREAR |
| CU-04 | `PUT /api/pacientes/{pacienteUuid}` (identificación/contacto; escribe `historialCambios`) | PACIENTE_EDITAR |
| CU-21 | `GET /api/pacientes/{pacienteUuid}/historial-atenciones` | HISTORIAL_LEER |
| CU-07/08/09/10/11 (captura propia) | `POST /api/documentos-clinicos` (mismo EXP-5; si el token es de usuario, `moduloOrigen=EXP`, `autorPersonalUuid` del claim, estado `BORRADOR`) · `PUT /api/documentos-clinicos/{folio}` (solo `BORRADOR`) | *_ESCRIBIR / CONSENTIMIENTO_REGISTRAR |
| CU-12 | `POST /api/documentos-adjuntos` (mismo EXP-6, usuario EXP) | ADJUNTO_REGISTRAR |
| CU-07 | `POST /api/pacientes/{pacienteUuid}/alergias` · `PATCH /api/pacientes/{pacienteUuid}/alergias/{id}` (inactivar) | HISTORIA_ESCRIBIR |
| CU-09 | `POST /api/pacientes/{pacienteUuid}/padecimientos-cronicos` · `GET /api/catalogos/cie10?q=` | NOTA_MEDICA_ESCRIBIR |
| CU-25 | `POST /api/documentos-clinicos/{folio}/firmar` | FIRMAR |
| CU-26 | `POST /api/documentos-clinicos/{folio}/addendum-solicitudes` (solicitar) · `POST /api/addendum-solicitudes/{id}/autorizar` · `POST /api/addendum-solicitudes/{id}/rechazar` (motivo) · `POST /api/addendum-solicitudes/{id}/addendum` (capturar) | ADDENDUM_SOLICITAR / ADDENDUM_AUTORIZAR |
| CU-18 | `POST /api/accesos-emergencia` · `GET /api/accesos-emergencia?estado=PENDIENTE` · `POST /api/accesos-emergencia/{id}/revisar` | EMERGENCIA_SOLICITAR / EMERGENCIA_REVISAR |
| CU-22 | `GET /api/expedientes/propuesta-pasivos` · `POST /api/expedientes/clasificar` | CLASIFICAR |
| CU-23 | `POST /api/admin/respaldos` · `GET /api/admin/respaldos` · `POST /api/admin/respaldos/{id}/restaurar` | RESPALDAR |
| CU-24 | `GET /api/depuraciones/candidatos` · `POST /api/depuraciones` | DEPURAR |
| CU-28 | `POST /api/solicitudes-instancia` · `POST /api/solicitudes-instancia/{id}/resolver` · `POST /api/solicitudes-instancia/{id}/copia` (PDF con folio) | SOLICITUD_ATENDER |
| CU-30 | `GET /api/reportes/{tipo}?desde=&hasta=` (`tipo`: `expedientes-abiertos`, `atenciones-por-servicio`, `diagnosticos-frecuentes`, `expedientes-incompletos`) | REPORTES |
| — | `GET /health` (sin auth) | — |

CU-35 y CU-39 no tienen endpoint propio: son EXP-6.

---

## 8. Configuración (sin secretos en el repositorio)

`appsettings.json` (valores no secretos) + variables de entorno / GitHub secrets (secretos):

```
Jwt:Issuer = hospital-seguridad          Jwt:Audience = hospital-api
Jwt:Key    = <env JWT_KEY, >= 64 caracteres, NUNCA en el repo>
Mongo:ConnectionString = <env MONGO_CONNECTION_STRING>   (replicaSet=rs0)
Mongo:Database = hospital_expediente
Integraciones:Derechohabiencia:Modo = Simulado|Http      BaseUrl = <puerto de TS>
Integraciones:Personal:Modo         = Simulado|Http      BaseUrl = <puerto de TS>
Integraciones:TimeoutSegundos = 5
Expediente:DiasParaPasivo = 730          Expediente:AniosConservacion = 5
Emergencia:DuracionHoras = 2             Archivos:TamanoMaximoMB = 10
Contenido:TamanoMaximoKB = 1024          RateLimit:PeticionesPorMinutoPorModulo = 120
Kestrel puerto = 5104 (sin redirección a https)
```

Los módulos que nos llaman generan su propio token de servicio con la llave común: **no entregamos `client_secret`**.

---

## 9. Pruebas (para la auditoría de código)

- Unitarias por handler: caso feliz, paciente inexistente (404), fallecido (409), duplicado idempotente (200), validación (400), permiso (403).
- Validadores FluentValidation: CURP, fechas sin `Z`, `folioReferencia` (prefijo y ≤ 30), rangos de peso y talla, catálogos.
- Pruebas de visibilidad: matriz de 6.3 (cada módulo × cada endpoint) y `contacto` solo para TS.
- Integración: flujo EXP-3 → EXP-5 → EXP-4 → EXP-9; idempotencia por reintento; réplica (lectura tras escritura).
- Cobertura: apuntar a lo que pida el profesor (verificar el umbral; en proyectos anteriores se midió coverage).

## 10. Orden de implementación recomendado (ahorra tiempo)

1. Esqueleto de solución, `Result<T>`, middleware de errores en formato del contrato, JWT, `docker-compose` con replica set, índices al arranque.
2. Colecciones `pacientes` y `contadores`; EXP-1, EXP-2, EXP-3.
3. `documentos` + `mediciones` + `diagnosticos` + `alergias`; EXP-5, EXP-7, EXP-9.
4. EXP-6 (adjuntos, GridFS), EXP-8 (fallecimiento), EXP-4 (resumen).
5. Clientes simulados (TS-A, TS-B) y CU-01.
6. Casos internos: firma, addendum, emergencia, clasificar, solicitudes, reportes, respaldo, depuración.
7. Pruebas y revisión contra los estándares.

## 11. Datos de ejemplo para pruebas (seed de desarrollo)

Paciente: `a1b2c3d4-e5f6-4a7b-8c9d-0e1f2a3b4c5d`, `EXP-2026-000001`, María López Hernández, CURP `LOHM900101MDGPRR01`, nacimiento `1990-01-01`, sexo `F`, grupo `O` `POSITIVO`. Personal de ejemplo: `b2c3d4e5-f6a7-4b8c-9d0e-1f2a3b4c5d6e` (médico), `c3d4e5f6-a7b8-4c9d-8e1f-2a3b4c5d6e7f` (imagenología). Alergia: Penicilina, `GRAVE`. Sembrar 20 códigos CIE-10 (E11.9, E11, K35.8, I21.9…).

---

## 12. Puntos abiertos y riesgos (no suponer)

1. **Profesor: "datos completos, sin resumen".** Se interpretó: EXP-4 (resumen) se queda **solo** con datos básicos propios (identidad, alergias, diagnósticos, peso, grupo sanguíneo), y los estudios de Imagenología/laboratorio se guardan **completos** y se leen con EXP-9. Si el profesor dice que no debe haber ningún resumen, se elimina EXP-4 y CU-20. **No confirmado.**
2. **`sexo` vs CURP:** el contrato usa `F`/`M`; la CURP codifica `H`/`M` (hombre/mujer). Por eso **no se valida la coherencia**. Preguntar a Seguridad/quien administre catálogos si `M` significa masculino (sección 8 del contrato).
3. **Imágenes de Imagenología:** se guarda informe completo y `referenciaImagenes`; las imágenes siguen en IMG. Si el profesor pide guardar también las imágenes, se usa `archivo`/GridFS.
4. **Roles de Seguridad:** los nombres `EXP_*` son propuesta; Seguridad debe aceptarlos. El token puede traer otros nombres: la tabla rol→permiso debe ser configurable.
5. **Enfermería y la historia clínica completa:** se decidió que no la ve (Anexo C marcaba "por confirmar").
6. **CU-18 (acceso de emergencia):** se quedó; duración de 2 h configurable y no confirmada.
7. **Consentimiento informado:** el contrato lo dejaba "por decidir"; aquí EXP lo guarda como documento (CU-11) y lo ven los módulos de atención.
8. **Versión de .NET y estructura del repositorio:** por verificar al abrirlo.
9. **Fecha de congelamiento del contrato** (miércoles 9 de diciembre, 12:00, según el archivo): confirmar con quien consolida el documento si sigue vigente.
10. **Códigos de módulo** (CE, HOS, FAR, TS…): validar contra el contrato; los folios deben empezar con el código real.
11. **Folio de documentos:** en el contrato aparece `EXP-2026-000045` (sin "DOC"); se mantiene ese formato. Si algún mensaje a otro módulo mostró otro ejemplo, el del contrato manda.
12. **Estándares del semestre para la auditoría de código:** no se tienen por escrito; pedir la lista al profesor o a la rúbrica.


---

## 13. CAMBIOS DEL 10 DE DICIEMBRE (respuestas de los otros módulos) — **esta sección manda sobre cualquier otra en caso de conflicto**

### 13.1 Códigos de módulo confirmados
`CE` Consulta Externa · `URG` Urgencias · **`HOS` Piso Hospitalario (así lo dice el contrato; Piso había dicho `PH`, ver 14.6)** · `QX` Quirófano · `IMG` Imagenología · `FAR` Farmacia · `TS` Trabajo Social · `ALM` Almacén Hospitalario · `SEG` Seguridad · `EXP` Expediente. Los folios de cada módulo empiezan con su código (Piso usa `HOS-DC-AAAA-NNNNNN`, 18 caracteres). Validar `folioReferencia` solo por: no vacío, ≤ 30 caracteres, empieza con `<moduloOrigen>-`.

### 13.2 Tokens — ⚠️ REEMPLAZADO POR LA SECCIÓN 14 (no implementar esto)
- Seguridad: HS256, emisor `hospital-seguridad`, 60 min, claims `sub` (UUID del usuario), `personalUuid`, `rol`, `modulo`. Nos pasa su llave por enlace de un solo uso **solo para validar**. Pasará a RS256/JWKS más adelante, avisando.
- Quirófano (y otros) dijeron que RS256 es el estándar acordado. Por eso la tabla `Jwt:Emisores` debe aceptar **por emisor** un algoritmo: `HS256` (con llave secreta en variable de entorno) o `RS256` (con clave **pública** PEM en variable de entorno o, después, JWKS). Cada emisor tiene fijado **un solo algoritmo**; si el token trae otro `alg` → 401 (evita el ataque de confusión de algoritmo; `alg: none` siempre se rechaza).
- Implementar primero HS256; RS256 con PEM público es la segunda iteración. Una clave pública no es secreto, pero igual va en configuración y no en código.
- Los tokens de usuario de Seguridad: `modulo` **no** se restringe a un valor; se valida que `rol` esté en la tabla de roles de Expediente (6.2). Seguridad ejemplificó `EC_MEDICO`: la tabla rol → permisos es configurable y trata `EC_*` y `EXP_*` como equivalentes hasta que Seguridad mande la lista exacta.
- Nuestros tokens de servicio (para llamar a TS u otros): emisor `hospital-expediente`, `rol=SERVICIO`, `modulo=EXP`, llave propia distinta (`JWT_KEY_EXP_SERVICIO`).
- Almacén usará emisor `hospital-almacen`, `modulo=ALM`, `sub=almacen` (por confirmar el nombre exacto del emisor y enviar su llave).

### 13.3 Trabajo Social (puerto 5080)
- Base: `http://localhost:5080` (desde Docker: `http://host.docker.internal:5080`). Configurar `Integraciones:Derechohabiencia:BaseUrl` y `Integraciones:Personal:BaseUrl`.
- **TS-A** `GET /api/derechohabiencias?curp=&numeroAfiliacion=` aceptado tal cual (`numeroAfiliacion, curp, tipo, vigente, vigenteHasta, clinicaAdscripcion`). Ignorar campos extra (por ejemplo la institución).
- **TS-B** `GET /api/personal/{personalUuid}` aceptado con **otros nombres**: `personalUuid, nombreCompleto, puesto, especialidad, cedulaProfesional, turno, activo`. El DTO de nuestro cliente usa `puesto` (no `tipoPersonal`).
- CURPs de prueba para el cliente Simulado y las pruebas de integración: **vigente** `VIGE900101HDGRRS01` (IMSS, TITULAR, vigente hasta 2027-12-31); **vencida** `VENC850505MDGRRS02` (ISSSTE, BENEFICIARIO, `vigente: false`); **inexistente** `NOEX000000HDGRRS00` (404). Estas CURP pasan nuestra regex; **no validar que la fecha dentro de la CURP sea real** (la tercera trae `000000`).
- **Sexo:** TS usa `M` = Masculino, `F` = Femenino. **Decisión: se queda `F`/`M` como en la sección 8 del contrato; no cambia a `H`/`M` y no se cruza con la CURP.** `sexo` no viaja por TS-A ni TS-B.
- 404 de TS-A (inexistente) → CU-01 flujo 2a (rechazar). Caída o timeout (5 s) → flujo 2b (`derechohabienciaValidada=false`).

### 13.4 Imagenología
Mandó un JSON con otra forma (`type: resultadoImagenologia`, `folioSolicitud`, `estudio`, `estado`, `informe`, `referenciaImagenes` como objeto). **Decisión: usa EXP-6** (`POST /api/documentos-adjuntos`, `type: documentoAdjunto`). Equivalencias que se le piden:

| Su campo | Campo EXP-6 |
|---|---|
| `folioSolicitud` | `folioReferencia` y `folioOrden` |
| `pacienteUuid` | `pacienteUuid` |
| (fijo) | `moduloOrigen: "IMG"`, `tipoDocumento: "RESULTADO_IMAGENOLOGIA"` (o `RESULTADO_LABORATORIO`) |
| `informe.radiologoId` | `autorPersonalUuid` |
| fecha de `informe.firmadoEn` | `fechaDocumento` (solo `YYYY-MM-DD`) |
| `estudio` | `titulo` y `contenido.estudio` |
| `estado`, `fechaActualizacion`, `informe` (hallazgos, impresion, radiologoId, firmadoEn) | dentro de `contenido` (completo, tal como llega) |
| `referenciaImagenes` (objeto) | `referenciaImagenes`: **se acepta objeto o texto; se guarda como llega** |

Solo debe mandar el resultado cuando `estado = INFORMADA`. Una corrección posterior va como documento nuevo con otro `folioReferencia` (p. ej. `IMG-2026-000455-R1`); el original no cambia. Las imágenes DICOM se quedan en el PACS; Expediente guarda el informe completo y la referencia. Ya está en el contrato (EXP-6).

### 13.5 Quirófano
- Documentos aceptados: `NOTA_ANESTESICA`, `NOTA_POSTOPERATORIA`, `INCIDENCIA_QUIRURGICA`, con los `contenido` de sus ejemplos (guardados completos). Folios: `QX-AAAA-NNNNNN-ANESTESICA`, `-POSTOP`, `-INC-001`… (≤ 30).
- Quirófano **no manda `signosVitales`** (no registra peso ni talla): el código debe tratar `signosVitales` como opcional.
- `contenido.diagnosticos` de la nota postoperatoria (PRINCIPAL, PRESUNTIVO) **sí** alimenta la colección `diagnosticos` (ver 13.7).
- **Fallecimiento:** Quirófano **no usa EXP-8**; un fallecimiento en cirugía llega como `INCIDENCIA_QUIRURGICA` con `tipoIncidencia = EVENTO_CENTINELA`. **Decisión: Expediente NO infiere el fallecimiento desde una incidencia** (sería suponer). Ver 13.6.
- `tipoIncidencia` válidos (se guardan tal cual, validar solo que sea texto): `EVENTO_ADVERSO, EVENTO_CENTINELA, CUASIFALLA, FALLA_EQUIPO, SUSPENSION, OTRA`.
- El resumen clínico usa `diagnosticosVigentes` (no `diagnosticos`); Quirófano debe adaptar el nombre. Sigue sin entregarse `medicamentosActuales` ni `estudiosPreoperatorios`.

### 13.6 Fallecimiento: quién lo registra (decisión firme)
Ni Quirófano ni Piso Hospitalario enviarán EXP-8; Trabajo Social no es origen del dato. **El fallecimiento lo registra un usuario de Expediente (CU-40 desde la interfaz)**: `POST /api/fallecimientos` con token de usuario, permiso `EXP_FALLECIMIENTO_REGISTRAR`, que ahora tienen **`EXP_MEDICO` y `EXP_REGISTRO`** (Registro lo captura a partir del certificado; en `medicoCertificaPersonalUuid` va el médico que certifica). Con token de usuario, `moduloOrigen=EXP` y el `folioReferencia` lo genera el servidor. EXP-8 con token de servicio sigue permitido para `URG`, `HOS` y `QX` por si algún módulo lo implementa más adelante, pero **nadie lo usa hoy**. Un `EVENTO_CENTINELA` no marca al paciente como fallecido.

### 13.7 Piso Hospitalario (código `HOS`)
- Folios `HOS-DC-AAAA-NNNNNN`. Fallecimiento: no lo manda (ver 13.6).
- **Tipos de documento (decisión):** su `HISTORIAL_CLINICO_PISO` se manda como `tipoDocumento: "NOTA_MEDICA"` con `tipoNota: "EVOLUCION"`. Su `RESUMEN_ESTANCIA` es un tipo **nuevo**, agregado al catálogo de EXP-5 (`RESUMEN_ESTANCIA`). Ya está en el contrato.
- Campos de afuera de su ejemplo que cambian: `autorUuid` → `autorPersonalUuid`; `fechaDocumento` → `fechaHora` (EXP-5). Dentro de `contenido` respetan lo suyo.
- **`signosVitales`:** de ahí solo se leen `pesoKg` y `tallaCm`; el resto (`presionSistolica`, `temperaturaC`, `saturacionO2`…) se guarda tal cual, **sin renombrar**. **Si trae `fechaToma`, esa es la fecha de la medición** en `mediciones.fechaHora`; si no, la `fechaHora` del documento.
- **`diagnosticos`** con `codigoCie10, descripcion, tipo, certeza` alimentan la colección `diagnosticos`.
- Piso no manda notas de enfermería separadas ni ingresos/altas como casos nuestros. `fechaIngreso`/`fechaEgreso` del resumen solo se guardan en `contenido`.
- Las indicaciones con medicamentos (por ejemplo "Ceftriaxona 1 g") son texto libre: se guardan, pero Expediente no las trata como receta (las recetas son de Farmacia).

### 13.8 Reglas nuevas para la colección `diagnosticos` y las mediciones
- **Qué documentos alimentan `diagnosticos`:** `NOTA_MEDICA`, `NOTA_POSTOPERATORIA`, `RESUMEN_ESTANCIA` y `HISTORIA_CLINICA`, cuando `contenido.diagnosticos` es una lista. (Antes solo se decía `NOTA_MEDICA`.)
- **Sin duplicados:** upsert por `pacienteUuid + codigoCie10`; si ya existe, se actualizan `fecha`, `tipo`, `certeza` y `folioDocumento` con lo más reciente y se conserva `vigente`. Los diagnósticos sin código se guardan con `enRevision=true` y se identifican por `descripcion` normalizada.
- **Cuándo deja de ser vigente un diagnóstico:** solo por acción manual del médico: `PATCH /api/pacientes/{pacienteUuid}/diagnosticos/{id}` con `{ "vigente": false }` (permiso `NOTA_MEDICA_ESCRIBIR`). Nada lo inactiva automáticamente. También `PATCH ... { "cronico": true }` para marcar un crónico.
- **Mediciones:** se guarda una fila por documento con `signosVitales`, usando `signosVitales.fechaToma` si viene.

### 13.9 Almacén Hospitalario (EXP-10)
Código `ALM`, token propio con emisor `hospital-almacen`. EXP-10 cuenta documentos `NOTA_MEDICA` (incluye los historiales de Piso, que llegan como `NOTA_MEDICA/EVOLUCION`); `servicio` ∈ `CE, URG, HOS, QX`. `RESUMEN_ESTANCIA` y los demás tipos **no** se cuentan.

### 13.10 Lo que sigue abierto (no suponer)
1. **Seguridad:** lista exacta de nombres de rol de nuestro módulo (¿`EC_*` o `EXP_*`?) y valor del claim `modulo` de nuestros usuarios. Mientras tanto, equivalencia `EC_*` = `EXP_*`.
2. **Llaves/claves:** falta recibir las de Seguridad, Quirófano y los demás módulos (enlace de un solo uso o clave pública).
3. **Almacén:** confirmar el nombre del emisor (`hospital-almacen`) y enviar su llave.
4. **Imagenología y Piso:** confirmar que aceptan las equivalencias de 13.4 y 13.7.
5. **Todo lo de la sección 12** (profesor sobre "completos, sin resumen", versión de .NET, estándares de código) sigue vigente.

---

## 14. SEGURIDAD v1.2 (10 dic, 17:00) — **REEMPLAZA** todo lo dicho antes sobre tokens, llaves y emisores por módulo (13.2, la viñeta JWT de la sección 3 y `Jwt:Emisores` de la sección 8). **Esta sección manda sobre la 13.**

Fuente: `INTEGRACION_SEGURIDAD_v1.2_provisional.md` (Seguridad Informática). Ya no hay HS256, ni llaves compartidas, ni emisores `hospital-<módulo>`, ni tabla de emisores. Seguridad es el **único emisor** y firma con **RS256**; nosotros solo validamos con su llave **pública** (JWKS).

### 14.1 Validación de tokens (todos: personas y, después, módulos)
- Emisor único `hospital-seguridad`, audiencia `hospital-api`, algoritmo **solo RS256** (rechazar HS256 y `none`), vigencia 60 min, encabezado con `kid`. Tolerancia de reloj 30 s.
- Se valida con el JWKS de Seguridad: `Authority = Seguridad:Url` (en desarrollo `http://localhost:5089`; la URL del ambiente en red la compartirá Seguridad). El paquete es `Microsoft.AspNetCore.Authentication.JwtBearer` de la misma versión mayor que el .NET del proyecto. Configuración base (adaptada del documento de Seguridad):

```csharp
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.Authority = builder.Configuration["Seguridad:Url"];
        o.Audience = "hospital-api";
        o.RequireHttpsMetadata = builder.Configuration.GetValue<bool>("Seguridad:RequireHttpsMetadata"); // false si la URL de pruebas es http
        o.MapInboundClaims = false;                         // conserva sub, rol, modulo
        o.TokenValidationParameters.ValidIssuer = "hospital-seguridad";
        o.TokenValidationParameters.ValidAlgorithms = ["RS256"];
        o.TokenValidationParameters.RoleClaimType = "rol";
        o.TokenValidationParameters.NameClaimType = "sub";
        o.TokenValidationParameters.ClockSkew = TimeSpan.FromSeconds(30);
    });
```
- La metadata de Discovery de Seguridad **no es un OIDC completo** (anuncia cosas no implementadas). Solo se usa para obtener el emisor y la dirección del JWKS. Si falla la descarga por Discovery, plan B: configurar directamente la URL `{Seguridad:Url}/.well-known/jwks.json` con un `IssuerSigningKeyResolver` que la descargue y la guarde en caché. **No implementar** Authorization Code + PKCE ni SSO: Seguridad aún no lo define.
- JWKS siempre en **caché** (no consultar a Seguridad en cada petición). Si Seguridad cae, los tokens vigentes siguen validando. Hoy el JWKS publica **una sola llave**: si Seguridad la cambia, los tokens viejos dejan de validar hasta que se vuelvan a emitir (avisarán).
- Respuestas: sin token, firma inválida, emisor/audiencia incorrectos o expirado → **401**. Token válido sin el rol/módulo requerido → **403**.

### 14.2 Claims y roles (`rol` y `modulo` pueden venir como LISTA)
- Claims: `sub` (UUID del usuario en Seguridad), `personalUuid` (UUID del trabajador en Trabajo Social), `rol`, `modulo`, `jti`, `iss`, `aud`, `nbf`, `exp`. **No trae área.**
- Si un usuario tiene roles de varios módulos, `rol` y `modulo` llegan repetidos/lista. **Nunca tomar el primero.** Regla: los roles de Expediente son los valores de `rol` que **empiezan con `EXP_`**, y además `modulo` debe contener `EXP`. Si no hay ningún rol `EXP_*` → 403.
- **Roles de Expediente acordados (ya definitivos; resuelve el punto abierto de `EC_*`):** `EXP_REGISTRO`, `EXP_MEDICO`, `EXP_ENFERMERIA`, `EXP_RESPONSABLE`, `EXP_ADMIN`. Se **elimina** la equivalencia con `EC_*`. No crear variantes con acentos o distinta escritura.
- El token **no trae permisos** (el claim `permiso` es una propuesta de Seguridad aún sin decidir). **La tabla rol → permisos (6.2) se queda en nuestro código/configuración.** Si Seguridad adopta el claim, nuestra lista de permisos está en 6.1.
- Para las tablas de visibilidad por módulo (6.3) y EXP-10, el módulo que llama se identifica por el claim `modulo` de su token de servicio.

### 14.3 Tokens de servicio (módulo → módulo)
- **Seguridad será el único emisor** también de estos. Flujo OAuth2 Client Credentials: `POST {seguridad}/api/auth/token` (`grant_type=client_credentials&client_id=…&client_secret=…`). Claims previstos: `sub` = `client_id` del módulo (para nosotros `expediente`), `modulo` = código del módulo, `rol` = `SERVICIO`, sin `personalUuid`. Se validan **igual** que los de personas.
- **Todavía no está disponible.** Cuando lo esté, Seguridad entrega `client_id` y `client_secret` (por enlace de un solo uso; el secreto va en variable de entorno `SEG_CLIENT_SECRET`, nunca en el repo ni en `appsettings.json`).
- Consecuencia para el código:
  1. Nuestros endpoints exponen/aceptan `rol=SERVICIO` con el `modulo` del que llama, validado con el mismo esquema JWT RS256 (no hay segundo emisor).
  2. Para llamar a otros módulos (TS-A, TS-B) se crea `ITokenServicioProvider` con dos implementaciones: `Simulado` (devuelve un texto fijo; las llamadas a TS también están simuladas) y `Seguridad` (pide y cachea el token con `client_credentials`, lo renueva antes de que expire). Se elige por configuración.
  3. **Modo de pruebas locales (solo ambiente de pruebas):** mientras no existan los tokens de servicio, Seguridad dice que cada módulo decide cómo abrir sus endpoints **solo en su ambiente de pruebas**. Se implementa un esquema adicional `PruebasLocales` que valida tokens RS256 firmados con una **llave de prueba local** (clave pública en configuración), activado únicamente con `Autenticacion:ModoPruebas=true`. **La aplicación debe negarse a arrancar si `ModoPruebas=true` y el ambiente no es `Development`.** Sin llaves privadas en el repo: el generador de tokens de prueba (en el proyecto de pruebas) crea el par RSA al vuelo. Nada de emisores por módulo ni llaves compartidas.
- Las pruebas automatizadas usan tokens de prueba controlados: firma válida/inválida, expirado, `iss`/`aud` incorrectos, `alg` distinto de RS256, módulo correcto/incorrecto, rol correcto/incorrecto, y `rol`/`modulo` en lista.

### 14.4 Librería `TAIH.Seguridad.SecurityLibrary` (protecciones HTTP)
- **Requiere .NET 10.** El proyecto de Expediente debe apuntar a `net10.0`; verificar que el SDK esté instalado y avisar a la responsable si el repo usa otra versión.
- Repo: `ITD-CoordinacionCC/TAIH_Seguridad` (se usa como **submódulo de git** en `externos/TAIH_Seguridad`, para que el repositorio compile sin descargar nada aparte: el profesor pidió que la revisión no dependa de los demás equipos; referencia de proyecto a `externos\TAIH_Seguridad\src\TAIH.Seguridad.SecurityLibrary\TAIH.Seguridad.SecurityLibrary.csproj`). Si el repositorio no está accesible para la responsable, pedir acceso a Seguridad.
- Uso en `Program.cs` (el orden importa): `AddTaihProteccion(builder.Configuration)` antes de la autenticación; `UseTaihProteccion()` antes de `UseAuthentication()`/`UseAuthorization()`. **No llamar `UseHttpsRedirection()`**: el contrato prohíbe la redirección a https (el ejemplo de Seguridad la trae; se omite).
- La librería aporta el límite de peticiones (**429**), cabeceras de seguridad, CORS y filtro de red; por eso **no se programa un limitador propio**. No valida JWT (eso es 14.1).
- Configuración `Seguridad:Proteccion`: `PeticionesPorMinutoPorIp` 300 (ajustable), `OrigenesPermitidos` = URL del frontend de Expediente, `RedesPermitidas` según el ambiente, `RutasApi` = `/api`, `/openapi`. **Subir `TamanoMaximoCuerpoBytes` a 15728640 (15 MB)**, porque EXP-6 acepta archivos de hasta 10 MB en base64 (≈ 13.4 MB); con el valor predeterminado (256 KB) se rechazarían. No agregar `'unsafe-inline'` a la CSP.

### 14.5 Login y frontend (lo que NO se hace)
- Expediente **no crea login propio** ni transfiere JWT entre aplicaciones. `POST /api/auth/login` de Seguridad solo se usa para pruebas de API. **Nunca** token en la URL; **no** guardar el access token en `localStorage`/`sessionStorage`; no hay `refresh_token` (al vencer se vuelve a iniciar sesión). La forma definitiva de sesión del navegador (SSO/BFF) la definirá Seguridad después.
- **Expediente es el módulo piloto propuesto** (11.4 de Seguridad): primero se prueba que nuestra API valide un JWT RS256 emitido por Seguridad y aplique `EXP` + rol; el recorrido completo con SSO vendrá después.
- Usuarios de prueba que hay que pedir a Seguridad: **uno por cada rol** `EXP_REGISTRO`, `EXP_MEDICO`, `EXP_ENFERMERIA`, `EXP_RESPONSABLE`, `EXP_ADMIN`, con `personalUuid` de prueba. Las contraseñas llegan por enlace de un solo uso y se guardan en variables de entorno. Falta también la URL del ambiente de pruebas en red.

### 14.6 Corrección: código de Piso Hospitalario
El contrato (secciones 5, 9 y 11.6) y el catálogo de roles de Seguridad (`HOS_*`) usan **`HOS`**, puerto 5106, `client_id` `piso`. Piso respondió `PH` por su cuenta, pero **no es el del contrato**. Decisión: **el código oficial es `HOS`** (se revirtió el cambio a `PH` en este documento). Los folios de Piso deben empezar con `HOS-` (p. ej. `HOS-DC-2026-000001`) y `moduloOrigen` debe ser `HOS`. En EXP-10 el servicio es `HOS`. Puertos del contrato: EXP 5104, Piso 5106, Farmacia 5109 (los demás, ver sección 5 del contrato).

### 14.7 Pendientes que quedan abiertos tras la v1.2
1. **Contrato general desactualizado:** `CONTRATO-HOSPITAL.md` v0.2 (sección 4 y punto 4 de la sección 13) todavía dice que cada módulo firma sus propios tokens con la llave común. Seguridad v1.2 lo reemplaza. Quien consolida el contrato debe actualizarlo; hasta entonces, **gana Seguridad v1.2**.
2. **Tokens de servicio de Seguridad:** sin fecha. Hasta entonces, solo modo de pruebas locales (14.3).
3. **Bitácora de accesos:** Seguridad pidió a Quirófano exponer `GET /api/externa/v1/bitacora-accesos` (con intentos rechazados). A Expediente no se le pidió nada; si lo piden, hay que diseñar un endpoint equivalente. No se construye por ahora.
4. **Claim `permiso`:** decisión de Seguridad pendiente.
5. **Todo lo de la sección 12** (profesor, estándares de código) sigue abierto. Versión de .NET: ahora **debe ser net10.0** si se usa la librería de Seguridad.

---

## 15. URGENCIAS (10 dic, 17:28) — complementa 13 y 14

### 15.1 Código y folios
`URG`; folios `URG-AAAAMMDD-NNNNNNNN` (21 caracteres, válido: ≤ 30 y empieza con `URG-`). No se exige un formato más estricto que el de 13.1.

### 15.2 Documentos de Urgencias por EXP-5 (`POST /api/documentos-clinicos`)
| Lo que manda Urgencias | Cómo se guarda |
|---|---|
| `NOTA_INICIAL_URGENCIAS` | `tipoDocumento = NOTA_MEDICA`, `tipoNota = CONSULTA` |
| `NOTA_EVOLUCION_URGENCIAS` | `tipoDocumento = NOTA_MEDICA`, `tipoNota = EVOLUCION` |
| `REPORTE_ATENCION_URGENCIAS` (al cerrar el folio) | **tipo nuevo** `REPORTE_ATENCION_URGENCIAS` en el catálogo de EXP-5 (no cuenta en EXP-10) |

- **Los nombres que Urgencias debe adaptar** (ya se le pidió): se **quita `claveOrigen`** (no existe en el contrato; la llave única es `moduloOrigen + folioReferencia`); `personalUuid` → `autorPersonalUuid`; `fechaDocumento` → `fechaHora`; el `tipoDocumento` y `tipoNota` van como en la tabla. El `contenido` queda como lo mandan.
- Como Urgencias mapea a `NOTA_MEDICA`, **la nota inicial y las de evolución cuentan en EXP-10** (`servicio = URG`). El reporte final no.
- `contenido.signosVitales`: solo se leen `pesoKg` y `tallaCm` (+ `fechaToma` si viene); `glucosa`, `dolor`, `glasgow`, etc. se guardan tal cual. `prioridadTriage` y las solicitudes a otros módulos viajan dentro de `contenido` y se guardan; Expediente no las interpreta (el triage es de Urgencias).
- **Relaja 13.8:** `diagnosticos` se materializa en la colección `diagnosticos` **para cualquier documento clínico** cuyo `contenido.diagnosticos` sea una lista de objetos con `codigoCie10` y `descripcion`. Si el formato no es ese (por ejemplo, los "diagnósticos finales" del reporte en texto libre), el documento **se guarda completo igual** y simplemente no se materializa; nunca se rechaza un documento por esto.
- El código de validación de `tipoDocumento` por módulo (4.5) debe permitir a `URG`: `NOTA_MEDICA`, `REPORTE_ATENCION_URGENCIAS`, y los demás tipos clínicos que un módulo de atención puede mandar.

### 15.3 Fallecimiento en Urgencias
Urgencias **sí** envía EXP-8 (`POST /api/fallecimientos`) al registrar el egreso por defunción. `folioReferencia` propio, por ejemplo `URG-20261210-00000123-DEF`. Es el único módulo que lo hace hoy (13.6 sigue valiendo para Quirófano y Piso).

### 15.4 Rutas
EXP-4 `GET /api/pacientes/{pacienteUuid}/resumen-clinico` · EXP-5 `POST /api/documentos-clinicos` · EXP-8 `POST /api/fallecimientos` · base `http://localhost:5104`.

### 15.5 Pacientes no identificados (decisión firme; cambia EXP-3 y la colección `pacientes`)
**Urgencias no inventa UUIDs.** El `pacienteUuid` siempre lo genera Expediente. Para un paciente sin identificar, Urgencias llama EXP-3 (`POST /api/pacientes`) con `identificado: false`:
```json
{ "data": { "type": "paciente", "attributes": {
  "moduloOrigen": "URG", "folioReferencia": "URG-20261210-00000123",
  "identificado": false, "sexo": null, "edadAproximadaAnios": 40,
  "descripcion": "Masculino aprox. 40 años, ingresa por ambulancia, sin identificación" } } }
```
- Cuando `identificado=false` **no se exigen** `nombre`, apellidos, `curp` ni `fechaNacimiento`. Sí son obligatorios `moduloOrigen` y `folioReferencia`. `sexo` puede ser `null` (si viene, `F` o `M`). La idempotencia (`moduloOrigen + folioReferencia`) igual aplica.
- Se crea un expediente con `identidadProvisional = true`, `nombre = "NO IDENTIFICADO"`, `apellidoPaterno = <folioReferencia>`, `curp = null`, `fechaNacimiento = null`, `edadAproximadaAnios`, `descripcion`, `derechohabienciaValidada = false`. Respuesta 201 igual que EXP-3 con `pacienteUuid` y `numeroExpediente`, más `identidadProvisional: true`.
- En el resumen clínico (EXP-4) `edadAnios` se calcula con `fechaNacimiento` y, si no existe, se devuelve `edadAproximadaAnios` en `edadAnios` junto con `edadAproximada: true`.
- **Mongo:** el índice único de `curp` debe ser **parcial** (`partialFilterExpression: { curp: { $type: "string" } }`), porque habrá muchos documentos con `curp = null`.
- **Completar la identidad después:** `PUT /api/pacientes/{pacienteUuid}/identidad` (token de usuario, `EXP_REGISTRO`, permiso `PACIENTE_EDITAR`) con nombre, apellidos, CURP, fecha de nacimiento y sexo. Pone `identidadProvisional = false`, valida CURP y deja el cambio en `historialCambios`. Si la CURP ya pertenece a otro expediente → **409 `EXPEDIENTE_DUPLICADO`** con el `pacienteUuid` existente. **Fusionar dos expedientes NO está diseñado** (CU-27 de duplicados se eliminó): ese caso se anota como pendiente y se resuelve a mano por ahora.
- Un paciente con `identidadProvisional = true` recibe documentos, resumen y todo lo demás igual que cualquiera.

### 15.6 Pendientes abiertos tras Urgencias
1. Fusión de expedientes (provisional ↔ ya existente): sin diseño; avisar al equipo y al profesor si se necesita.
2. Confirmar con Urgencias que acepta el ajuste de sobre (15.2) y el flujo de no identificados (15.5).

---

## 16. SEGURIDAD v1.3 Y RESPUESTAS DEL 11 DE DICIEMBRE — **manda sobre las secciones 13 a 15 en caso de conflicto**

Fuente: `docs/INTEGRACION_SEGURIDAD.md` v1.3 del repositorio TAIH_Seguridad (rama `features/develop`). La v1.2 "provisional" que circula es anterior.

### 16.1 Seguridad
- **Tokens de servicio disponibles** en `POST {seguridad}/connect/token` (antes `/api/auth/token`, que ya no se usa). Reemplaza 14.3 en ese punto.
- **SSO disponible** (Authorization Code + PKCE). Reemplaza la prohibición de 14.5: la página usa el SSO como cliente confidencial `expediente` (BFF): los tokens se quedan en el servidor de la página y el navegador solo tiene una cookie `HttpOnly`. Sigue prohibido: login propio, token en la URL y token en `localStorage`/`sessionStorage`.
- Se activa con `SEG_CLIENT_SECRET`. Sin él, la página acepta un token de pruebas pegado a mano.
- Cada instalación de Seguridad firma con su propia llave: para probar entre equipos todos deben usar **la misma** Seguridad.

### 16.2 Módulos
- **Urgencias:** confirmó 15.2 (`tipoNota` afuera; `null` en el reporte `-REP`) y la defunción por EXP-8 con `-DEF`.
- **Trabajo Social:** confirmó CU-32 (EXP-2) y CU-34 (EXP-6, `NOTA_TRABAJO_SOCIAL`), y `sexo` en `F`/`M` (M = Masculino). **CU-33 (datos clínicos) queda fuera**; solo se retoma si el profesor lo pide.
- **Consulta Externa:** acepta 11.4. `autorPersonalUuid` no puede ir en null. El `pacienteUuid` lo genera Expediente (se obtiene con EXP-1), no Trabajo Social.
- **Farmacia:** pidió laboratorios renales y hepáticos. No existe módulo de Laboratorio, así que hoy nadie los envía; si llegaran, se leen con EXP-9 (`RESULTADO_LABORATORIO`).
- **Piso Hospitalario:** volvió a mandar el formato anterior (`PH`, `HISTORIAL_CLINICO_PISO`, `autorUuid`, `fechaDocumento`). Se le pide el de 13.7 y 14.6. Expediente no consume su endpoint de hospitalizaciones (no hay caso de uso).

### 16.3 Abierto
1. Ambiente común de Seguridad en red y nuestras credenciales ahí.
2. Confirmación de Piso e Imagenología.
