# Presentación del módulo Expediente Clínico

Guía para la revisión: qué decir sobre cada tema y cómo hacer la demostración en la laptop.

## Antes de llegar (la noche anterior)

1. Abrir **Docker Desktop** y esperar a que diga *Engine running*.
2. En la terminal, dentro de la carpeta del proyecto:
   ```powershell
   powershell -ExecutionPolicy Bypass -File scripts/iniciar.ps1
   ```
3. Crear los expedientes antiguos de ejemplo (para mostrar "pasar a pasivo" y la depuración; se puede repetir):
   ```powershell
   powershell -ExecutionPolicy Bypass -File scripts/datos-demo.ps1
   ```
4. Probar la demostración completa una vez:
   ```powershell
   powershell -ExecutionPolicy Bypass -File scripts/demo.ps1 -SinPausas -Falla
   ```
5. Compilar una vez cada módulo de los otros equipos (la primera vez descarga y compila su código: de 3 a 10 minutos cada uno). El script apaga el anterior al levantar el siguiente, así que solo queda prendido el último:
   ```powershell
   powershell -ExecutionPolicy Bypass -File scripts/modulo-local.ps1 -Modulo urgencias
   powershell -ExecutionPolicy Bypass -File scripts/modulo-local.ps1 -Modulo piso
   powershell -ExecutionPolicy Bypass -File scripts/modulo-local.ps1 -Modulo quirofano
   powershell -ExecutionPolicy Bypass -File scripts/modulo-local.ps1 -Modulo imagenologia
   powershell -ExecutionPolicy Bypass -File scripts/modulo-local.ps1 -Modulo trabajo-social
   powershell -ExecutionPolicy Bypass -File scripts/modulo-local.ps1 -Modulo farmacia
   powershell -ExecutionPolicy Bypass -File scripts/modulo-local.ps1 -Modulo consulta-externa
   ```
6. Entrar a http://localhost:5105 con `exp.medico` y abrir un paciente, para confirmar que la página responde.
7. Llevar la laptop **cargada** y con Docker encendido. No hace falta internet ni que los demás equipos estén conectados.

## 1. Qué hace el módulo (30 segundos)

Expediente Clínico es el dueño del paciente: genera su `pacienteUuid`, que es la llave con la que se conectan todos los módulos. Guarda los documentos clínicos completos que mandan Urgencias, Consulta Externa, Piso, Quirófano, Imagenología y Trabajo Social. También guarda alergias, diagnósticos, peso y talla, y entrega a cada módulo solo lo que le corresponde.

## 2. CQRS con MediatR

- Cada operación es una clase: los **Commands** escriben (`AbrirExpedienteCommand`, `RegistrarDocumentoClinicoCommand`) y las **Queries** leen (`BuscarPacientesQuery`, `ObtenerResumenClinicoQuery`). Están en `TAIH_ExpedienteClinico.Application/Features`, una carpeta por área.
- Los **controladores no tienen lógica**: reciben la petición, hacen `mediator.Send(...)` y convierten el resultado en una respuesta HTTP.
- Antes de cada handler pasan tres **pipeline behaviors**, en `Application/Comun/Comportamientos`:
  - `AutorizacionBehavior`: revisa el rol o el módulo. Si no tiene permiso, responde 403.
  - `ValidacionBehavior`: corre las reglas de FluentValidation. Si los datos están mal, responde 400.
  - `RegistroBehavior`: escribe en el log qué operación fue, quién la pidió y cuánto tardó, sin datos clínicos.
- Los handlers regresan un `Result<T>` en lugar de lanzar excepciones. El controlador lo traduce al formato de error del contrato.

## 3. Réplica de la base de datos

- **MongoDB** con un *replica set* de **3 nodos** (`rs0`): un primario y dos secundarios. Se levanta con `docker-compose.yml`.
- La aplicación tiene dos conexiones (`MongoContexto.cs`):
  - **Escritura** → nodo primario. La usan los Commands.
  - **Lectura** → nodos secundarios (`SecondaryPreferred`). La usan las Queries, y así se reparte la carga.
- Las escrituras que tocan varias colecciones (documento, mediciones, diagnósticos) van en una **transacción**, que en Mongo exige un replica set.
- Si se cae el primario, los otros dos eligen uno nuevo y el sistema sigue funcionando. Se muestra en la demo con `-Falla`.
- Lo que hubo que cuidar: una lectura justo después de escribir puede llegar al secundario antes de que se copie el dato. Por eso los Commands responden con lo que crearon, y la revisión de duplicados se hace en el primario.

## 4. CI/CD (GitHub Actions)

Archivo: `.github/workflows/main.yml`. Corre en cada push y en cada pull request.

- **CI**: descarga el código junto con el submódulo de Seguridad, compila con .NET 10 y corre las tres suites de pruebas:
  - 205 unitarias.
  - 57 de integración, contra un MongoDB real que se crea en memoria.
  - 11 de la página.

  Al final publica el **reporte de cobertura**.
- **CD**: construye las imágenes de Docker de la API y de la página. En `develop`, `staging` y `main` además las publica en GitHub Container Registry (`ghcr.io`), listas para levantarse en cualquier máquina.
- Sin secretos en el repositorio: las llaves y contraseñas van en variables de entorno o en el archivo `.env`, que git ignora. Hay un `.env.example` sin valores reales.

## 5. Dificultades que tuvimos (y cómo se resolvieron)

1. **El contrato de Seguridad cambió tres veces.** Primero era una llave compartida (HS256), luego llaves públicas (RS256 con JWKS) y al final llegaron los tokens de servicio y el inicio de sesión único. Se rehizo la autenticación cada vez. Mientras tanto, hicimos un *modo de pruebas* que solo funciona en desarrollo, para no quedarnos detenidos.
2. **Cada módulo mandaba los datos con su propio formato.** Piso usaba `PH` en vez de `HOS`; Urgencias e Imagenología usaban otros nombres de campos. Se acordó un solo contrato y les mandamos equivalencias de sus campos a los nuestros. El contenido clínico se guarda completo, tal como llega, porque cada módulo manda uno distinto. Por eso elegimos una base NoSQL.
3. **Pacientes que llegan sin identificar a Urgencias.** Se abren con identidad provisional y después Registro completa los datos. Para permitir muchos pacientes sin CURP, el índice único de la CURP en Mongo tuvo que ser parcial.
4. **El replica set en una laptop con poca memoria.** Docker se pausaba unos segundos, los nodos creían que el primario había muerto y cambiaban de primario a cada rato. Se subió la tolerancia a 30 s.
5. **Las pruebas de integración en Windows.** MongoDB 8 no arranca en Windows 10, así que las pruebas usan MongoDB 7 en memoria.
6. **Revisión sin depender de los demás equipos.** La librería de Seguridad se agregó como **submódulo** de git (`externos/TAIH_Seguridad`). Las llamadas a Trabajo Social tienen un modo **simulado**, así que todo funciona en una sola laptop.

## 6. Demostración (5 minutos)

```powershell
powershell -ExecutionPolicy Bypass -File scripts/demo.ps1 -Falla
```

Va paso a paso; presione Enter para avanzar:

| Paso | Qué se ve | Qué decir |
|---|---|---|
| 1 | Los 3 nodos de Mongo: 1 primario y 2 secundarios | "Esta es la réplica." |
| 2 | Urgencias abre un expediente (201); el mismo envío repetido da 200 | "Es un Command y va al primario. Si se repite, no se duplica." |
| 3 | El paciente aparece en los 3 nodos | "La copia llegó a los secundarios." |
| 4 | Búsqueda, nota médica y resumen clínico | "Las Queries leen de la réplica." |
| 5 | 400, 403 y 401, y el log de MediatR | "Son los behaviors: validación, permisos y registro." |
| 6 | Se apaga el primario, otro toma su lugar y la API sigue guardando | "Así se tolera la falla de un nodo." |

Después, Urgencias y Piso mandándonos documentos (sección 6.0) y los casos de uso en la página (sección 6.1).

## 6.0 Otros módulos nos mandan documentos (dependencias reales, en la misma laptop)

Todos los módulos con los que nos relacionamos corren aquí mismo desde su propio código (submódulos en `externos/`, sin modificar). Cada uno pide su token de servicio a la Seguridad local y llama a nuestra API: no es una simulación. Para cambiar de uno a otro basta levantar el otro (`scripts/modulo-local.ps1 -Modulo <nombre>`): el script apaga el anterior porque la memoria de Docker no alcanza para todos juntos.

| Módulo | Página | Qué se demuestra |
|---|---|---|
| Urgencias | http://localhost:5111 | Nos manda nota inicial y reporte de atención (EXP-5) |
| Piso Hospitalario | http://localhost:4200 | Nos manda el historial clínico de piso (EXP-5) |
| Quirófano | http://localhost:5207 | Lee nuestro resumen clínico (EXP-4) y nos manda incidencias y notas quirúrgicas (EXP-5) |
| Imagenología | http://localhost:5027 | Nos manda el resultado del estudio (EXP-6) |
| Trabajo Social | http://localhost:4300 | Nosotros le consultamos la derechohabiencia (TS-A) al abrir un expediente |
| Farmacia | http://localhost:5209 | Lee nuestro resumen clínico y laboratorios (EXP-4, EXP-9) |
| Consulta Externa | http://localhost:5203 | Corre completo; sus envíos van a su simulador (todavía firma tokens HS256 propios) |

### Urgencias (http://localhost:5111)

| Paso | Dónde | Qué hacer |
|---|---|---|
| 1 | Urgencias, botón **Recepción** | **Registrar ingreso** con el UUID de María: `a1b2c3d4-e5f6-4a7b-8c9d-0e1f2a3b4c5d`, motivo de consulta → **Validar y registrar ingreso**. (Urgencias consulta su ficha y resumen en Expediente.) |
| 2 | **Salir** → botón **Enfermería** | En el tablero, el folio de María → triage → signos vitales y prioridad → **Guardar triage**. |
| 3 | **Salir** → botón **Médico** | **Valorar** en el folio → **Iniciar valoración** → **Buscar** "dolor" → elegir `R10.4` como principal → **Registrar diagnóstico**. |
| 4 | Médico | **Notas** → llenar la nota inicial → **Registrar nota inicial**. |
| 5 | Médico | **Egresar** → alta a domicilio → indicaciones → **Egresar paciente**. Aquí Urgencias nos envía la nota inicial y el reporte de atención. |
| 6 | Expediente (http://localhost:5105, `exp.medico`) | María → **Documentos**: aparecen arriba la *Nota médica* y el *Reporte de atención de Urgencias* con origen **Urgencias**. En **Resumen y alertas** sale el diagnóstico nuevo. |

Qué decir: "Urgencias es otro sistema con su propia base. Al dar de alta, nos manda los documentos por el contrato (EXP-5) con un token de servicio de Seguridad; nosotros los guardamos completos y firmados. Si Urgencias repite el envío, no se duplica." Para enseñarlo en el log: `docker logs expediente-clinico-api-1 --tail 20` muestra `RegistrarDocumentoClinicoCommand OK ... (modulo=URG, rol=SERVICIO)`.

Si Urgencias dice que María "ya cuenta con un ingreso activo", primero termine ese ingreso (paso 5) o use otro paciente.

### Piso Hospitalario (http://localhost:4200)

| Paso | Dónde | Qué hacer |
|---|---|---|
| 1 | Pantalla de entrada de Piso | Nombre cualquiera, rol **Médico**, y en personalUuid `b2c3d4e5-f6a7-4b8c-9d0e-1f2a3b4c5d6e` (el médico de prueba) → entrar. |
| 2 | **Solicitudes de cama** → **Registrar solicitud** | Módulo `URG`, paciente `a1b2c3d4-e5f6-4a7b-8c9d-0e1f2a3b4c5d`, diagnóstico de ingreso → **Registrar**. (Así llega cuando Urgencias pide cama.) |
| 3 | Misma pantalla | Elegir una cama libre → **Asignar** → **Registrar ingreso**. Abre la hospitalización de María. |
| 4 | Pestaña **Historial** | Escribir la evolución, agregar un diagnóstico (por ejemplo `J18.9` Neumonía, PRINCIPAL, DEFINITIVO) → **Guardar nota**. |
| 5 | Pestaña **Estancia y egreso** → sección **Enviar al Expediente** | Documento "Historial clínico de piso" → **Enviar**. Piso muestra el folio que le dimos (`EXP-…`) y el estado `FIRMADO`. |
| 6 | Expediente (http://localhost:5105) | María → **Documentos**: aparece la *Nota médica* de evolución con origen **Piso Hospitalario**. En **Resumen y alertas** sale el diagnóstico J18.9. |

En el log: `RegistrarDocumentoClinicoCommand OK ... (modulo=HOS, rol=SERVICIO)`. Si Piso muestra un folio de Expediente que no es nuevo, es porque su base local empezó sus folios desde 000001 y ese folio ya lo había mandado antes: nuestra API lo trata como repetido (idempotencia) y devuelve el mismo documento. Basta con volver a enviar. Si al registrar la solicitud dice que el paciente "ya ocupa una cama en piso", primero dé de alta esa estancia (**Pacientes** → María → **Estancia y egreso** → **Registrar alta**).

### Quirófano (http://localhost:5207)

| Paso | Dónde | Qué hacer |
|---|---|---|
| 1 | Terminal | `powershell -ExecutionPolicy Bypass -File dependencias/quirofano/enviar-solicitud.ps1` (Urgencias le pide una apendicectomía para María). |
| 2 | Quirófano | Entra por el inicio de sesión de Seguridad (SSO): usuario `qx.cirujano`, la contraseña de prueba de la Seguridad local (la misma de `exp.medico`). |
| 3 | **Solicitudes** | La solicitud de María → **Programar** en `SALA-01` con una fecha futura. |
| 4 | Cirugía → **Verificación preoperatoria** | Aparecen el grupo sanguíneo `O POSITIVO` y la alergia **Penicilina (GRAVE)**: Quirófano los leyó de nuestro resumen clínico (EXP-4). |
| 5 | Cirugía → **Equipo** | Asignar a `qx.cirujano` (personalUuid `d1e2f3a4-b5c6-4d7e-8f9a-0b1c2d3e4f5a`) como CIRUJANO. |
| 6 | Cirugía → **Incidencias** | Registrar una incidencia (por ejemplo CUASIFALLA) con hora ya pasada. Quirófano muestra el folio `EXP-…` que le dimos. |
| 7 | Expediente | María → **Documentos**: *Incidencia quirúrgica* con origen **Quirófano**. |

En el log: `ObtenerResumenClinicoQuery OK ... (modulo=QX, rol=SERVICIO)` y `RegistrarDocumentoClinicoCommand OK ... (modulo=QX, rol=SERVICIO)`.

### Imagenología (http://localhost:5027)

| Paso | Dónde | Qué hacer |
|---|---|---|
| 1 | Terminal | `powershell -ExecutionPolicy Bypass -File dependencias/imagenologia/enviar-solicitud.ps1` (Urgencias le pide una radiografía para María). |
| 2 | Imagenología | Entrada de prueba (no la de Seguridad): un nombre y el rol **Personal de Imagenología** → **Entrar**. |
| 3 | Solicitud de María | **Programar estudio** (equipo `RX-LAPTOP-01`) → **Atención al paciente** (marcar las casillas) → **Registrar realización** (Study Instance UID, por ejemplo `1.2.826.0.1.3680043.8.498.1`) → **Firmar informe** (hallazgos e impresión). Queda `INFORMADA`. |
| 4 | Misma solicitud | **Enviar resultado a Expediente**. |
| 5 | Expediente | María → **Documentos**: *Resultado de imagenología* con el informe completo. |

Imagenología exige que la dirección de Expediente sea HTTPS: en la laptop un proxy (`expediente-tls`) con un certificado propio de esta máquina recibe su envío y lo pasa a nuestra API. En el log: `RegistrarDocumentoAdjuntoCommand OK ... (modulo=IMG, rol=SERVICIO)`.

### Trabajo Social (API http://localhost:5080)

Con Trabajo Social hay movimientos en los dos sentidos. **Trabajo Social no da de alta pacientes en Expediente**: el paciente y su `pacienteUuid` son de Expediente; Trabajo Social es dueño de la **derechohabiencia** (y su sistema no tiene forma de crear pacientes, solo trae los de su base de prueba, entre ellos María).

**A. Trabajo Social nos consulta la ficha (CU-32, EXP-2).** En el navegador:
http://localhost:5080/api/Integracion/paciente/a1b2c3d4-e5f6-4a7b-8c9d-0e1f2a3b4c5d/expediente
Trabajo Social pide un token a Seguridad, llama a nuestra API y muestra la ficha de María **con su contacto** (teléfono y persona responsable). Qué decir: "el contacto solo se le entrega a Trabajo Social; a los demás módulos les llega en null, y el domicilio no se le da a nadie". En el log: `ObtenerFichaPacienteQuery OK ... (modulo=TS, rol=SERVICIO)`.

**B. Trabajo Social nos manda una nota social (CU-39, EXP-6).**
`powershell -ExecutionPolicy Bypass -File dependencias/trabajo-social/enviar-nota.ps1` → en Expediente, María → **Documentos**: *Nota de trabajo social* (estudio socioeconómico). Qué decir con honestidad: "el código de Trabajo Social ya tiene el cliente para mandarnos su nota, pero todavía ningún flujo suyo lo llama, y su forma tiene dos diferencias con el contrato (contenido como texto y fecha con hora). Este script manda exactamente lo del contrato con **su** token de servicio, y así se ve cuando llegue". En el log: `RegistrarDocumentoAdjuntoCommand OK ... (modulo=TS, rol=SERVICIO)`.

**C. Trabajo Social registra a un derechohabiente y nosotros le abrimos su expediente (CU-01 y CU-02, TS-A).** Trabajo Social no nos avisa ("el que pide, pregunta"): al abrir el expediente, nuestra API le pregunta. Mientras está arriba, el script pone la API de Expediente en modo `Http` (TS-A y TS-B reales); al apagarlo la regresa a `Simulado`.

| Paso | Dónde | Qué hacer |
|---|---|---|
| 1 | Terminal | `powershell -ExecutionPolicy Bypass -File dependencias/trabajo-social/alta-derechohabiente.ps1` → Trabajo Social registra a **Laura Gómez Ruiz** como derechohabiente vigente y el script muestra su CURP nueva (cambia cada vez). Su sistema no tiene pantalla para esto (en su tabla el paciente "viene de Expediente"), por eso el script lo escribe directo en **su** base. |
| 2 | Navegador | El enlace que imprime el script (`http://localhost:5080/api/derechohabiencias?curp=…`): así la ve Trabajo Social, vigente. |
| 3 | Expediente con `exp.registro` | **Abrir expediente**: nombre Laura, apellidos Gómez Ruiz, la CURP del script, nacimiento `1985-03-15`, sexo F → se abre **sin** el aviso "pendiente de validar". En su ficha, el recuadro de derechohabiencia trae la afiliación y la clínica (UMF 05 Durango) que tenía Trabajo Social. |
| 4 | Navegador | `http://localhost:5080/api/Integracion/paciente/<pacienteUuid de Laura>/expediente`: ahora Trabajo Social ya ve su expediente nuevo (con contacto). |
| 5 | Terminal y Expediente | `...alta-derechohabiente.ps1 -Vencida -Nombre "Pedro Ruiz Soto" -Sexo M` y abrir con esa CURP → **rechazado**: derechohabiencia vencida, no se abre (CU-01 flujo 2a). |
| 6 | Terminal y Expediente | `docker stop trabajo-social-local-api` (solo su API: "Trabajo Social caído") y abrir con otra CURP válida: la página avisa que Trabajo Social no responde y ofrece **Continuar sin validar (queda pendiente)** (flujo 2b). Después `docker start trabajo-social-local-api`. |

En el log de Expediente (`docker logs expediente-clinico-api-1 --tail 30`) se ve `GET http://trabajo-social-local-api:5080/api/derechohabiencias` y la respuesta `200`. Al apagar el módulo con `-Detener`, la API de Expediente regresa sola a modo `Simulado`.

Dificultad encontrada al conectarlo: Trabajo Social responde la lista como `data: [ { type, attributes } ]` (JSON:API) y el contrato dice `data: { attributes: [ ... ] }`. Nuestro cliente ahora acepta las dos formas (con prueba unitaria) y hay que avisarle a Trabajo Social.

### Farmacia (http://localhost:5209)

Entrar con `farmaceutico` (contraseña de prueba de su README: `Farmacia2026!`). Farmacia corre con su base y está configurada para consultarnos con su token de servicio (aplicación `prueba-far`): en **Validación clínica → Ajuste posológico**, al evaluar una receta pide a Expediente los laboratorios de la paciente (EXP-9). Para eso necesita un folio de receta `FAR-REC-…`, que le llega de Consulta Externa o Urgencias; si no hay receta, basta mostrar que el sistema corre y en qué pantalla nos consulta. En el log: `modulo=FAR, rol=SERVICIO`.

### Consulta Externa (http://localhost:5203)

Entrar con `ce.medico` (contraseña de prueba de la Seguridad local). Corre completo con su base, pero sus envíos van a su propio simulador de Expediente: todavía firma sus tokens con una llave HS256 propia y nuestra API, por Seguridad v1.3, solo acepta RS256 emitido por Seguridad. Qué decir: "la integración está lista de nuestro lado; falta que Consulta Externa adopte los tokens de Seguridad".

## 6.1 Casos de uso en la página

Página: http://localhost:5105. Todos los usuarios usan la misma contraseña: la muestra `scripts/iniciar.ps1` al terminar. Para cambiar de usuario, use **Salir** (arriba a la derecha). Se probaron todos de punta a punta contra la API.

**Registro (`exp.registro`)**

| CU | Cómo mostrarlo |
|---|---|
| CU-01 y CU-02 Abrir expediente con derechohabiencia | **Abrir expediente**. Con una CURP que empiece con `VIGE…` se abre. Con `VENC…` (vencida) o `NOEX…` (no es derechohabiente) se rechaza. Con `CAID…` (Trabajo Social caído) ofrece abrirlo "pendiente de validar". La CURP debe tener 18 caracteres, por ejemplo `VIGE900101HDGRRS01`. |
| CU-03 Buscar | **Buscar paciente** por nombre (mínimo 3 letras), CURP o número de expediente. |
| CU-04 y CU-06 Editar ficha | Abrir un paciente → **Ficha** → cambiar teléfono o domicilio → **Guardar cambios**. A la derecha aparece el historial de cambios. |
| 15.5 Paciente no identificado | Los que abre Urgencias sin identificar se llaman "NO IDENTIFICADO". **Ficha** → **Completar identidad**. |
| CU-12 Adjuntar | Paciente → **Adjuntar** → subir un PDF. Un archivo .exe se rechaza. |

**Médico (`exp.medico`)**

| CU | Cómo mostrarlo |
|---|---|
| CU-07, CU-08 y CU-09 Notas | Paciente → **Nueva nota** → elegir tipo (historia clínica, nota médica…), llenar los campos y un diagnóstico → **Guardar borrador**. |
| CU-25 Firmar | En la nota → **Firmar y cerrar**. Después ya no se puede editar. |
| CU-07 Alergias | **Alergias** → registrar una alergia `GRAVE`. Sale en rojo en **Resumen y alertas**. |
| CU-09 Diagnósticos | **Diagnósticos** → marcar como crónico o como no vigente. Un código CIE-10 que no existe queda "en revisión". |
| CU-20 Resumen | **Resumen y alertas**: edad, grupo sanguíneo, peso y talla, alergias y diagnósticos. |
| CU-19 y CU-21 | **Documentos** (cada uno con formato legible) e **Historial de atenciones**. |
| CU-18 Emergencia | **Acceso de emergencia** → motivo → queda pendiente de revisión del Responsable. |
| CU-40 Fallecimiento | **Fallecimiento** → después ya no acepta notas nuevas. Úselo con un paciente de prueba: no se deshace. |

**Addendum completo (CU-26), con dos usuarios**

1. `exp.medico`: crear una nota y **firmarla**. En la nota → **Solicitar addendum** → escribir el motivo. Solo el autor de la nota puede pedirlo.
2. **Salir** y entrar como `exp.responsable` → **Responsable del expediente** → **Addenda** → **Autorizar** (o **Rechazar**, que pide motivo).
3. **Salir** y entrar como `exp.medico` → **Mis addenda** → **Capturar addendum** → escribir el texto.
4. Abrir la nota: el original no cambió y el addendum aparece abajo, con quién lo autorizó.

**Enfermería (`exp.enfermeria`)**

| CU | Cómo mostrarlo |
|---|---|
| CU-10 Nota de enfermería | Paciente → **Nueva nota** → signos vitales con peso y talla → guardar y firmar. El peso aparece en el resumen. |
| Mínimo necesario | Enfermería no puede abrir la historia clínica completa: sale "sin permiso". |

**Responsable (`exp.responsable`) → Responsable del expediente**

| CU | Cómo mostrarlo |
|---|---|
| CU-18 | **Accesos de emergencia** → **Revisar**. |
| CU-22 Pasivos | **Activo / pasivo** → aparece "Ernesto Inactivo" (creado por `datos-demo.ps1`) → **Pasar seleccionados a PASIVO**. |
| CU-24 Depuración | **Depuración** → "Carmen Antigua" → **Autorizar depuración** → **Generar acta**. Con "proceso legal abierto" se rechaza. |
| CU-28 Solicitudes de instancias | **Solicitudes de instancias** → registrar (solicitante, fundamento, paciente) → **Resolver** → **Aprobar**, eligiendo documentos → **Generar copia PDF** → **Descargar copia**. |
| CU-30 Reportes | **Reportes** → elegir el tipo y las fechas → **Generar** → **Exportar CSV**. No muestra nombres de pacientes. |

**Administrador (`exp.admin`) → Respaldos (CU-23)**

**Generar respaldo** → aparece con estado OK. **Restaurar** regresa la base a ese momento y verifica la integridad. Ojo: borra lo capturado después del respaldo, así que úselo al final de la presentación.

## 7. Commits

El historial está en la rama `features/expediente-clinico`. Los mensajes siguen el formato `tipo: descripción` (`feat`, `fix`, `docs`, `build`, `ci`). Para verlo rápido:

```powershell
git log --oneline
```

## Preguntas que pueden hacer

- **¿Por qué MongoDB?** Cada módulo manda un contenido clínico diferente y hay que guardarlo completo; un documento flexible lo permite sin cambiar tablas. Además, el replica set da la réplica que pide el proyecto.
- **¿Qué pasa si Trabajo Social está caído al abrir un expediente?** Se puede reintentar o abrirlo como "pendiente de validar".
- **¿Cómo sabe la API quién llama?** Por el token de Seguridad: valida la firma con la llave pública y lee el rol o el módulo.
- **¿Se puede borrar un documento?** No. Un documento firmado nunca cambia; las correcciones se agregan como *addendum*, con autorización del Responsable del expediente.
