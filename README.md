# TAIH_ExpedienteClinico

Módulo **Expediente Clínico (EXP)** del proyecto Hospitalin TAI: API REST (.NET 10, CQRS con MediatR, MongoDB replica set) y frontend Bootstrap separado.
El diseño completo (colecciones, reglas, permisos y endpoints EXP-1 a EXP-9) está en [CLAUDE.md](CLAUDE.md).

| Pieza | Proyecto | Puerto |
|---|---|---|
| API | `TAIH_ExpedienteClinico` | **5104** (http, sin redirección a https) |
| Frontend Bootstrap | `TAIH_ExpedienteClinico.Web` | **5105** |
| MongoDB replica set `rs0` | `docker-compose.yml` | 27017, 27018, 27019 (solo desde la misma máquina) |

Especificación OpenAPI: `http://localhost:5104/openapi/v1.json`. Estado: `GET /health`. (La página `/docs` de Scalar queda bloqueada por la CSP de la librería de Seguridad, que no permite scripts en línea.)

## Requisitos

- .NET SDK 10
- La librería de Seguridad viene **dentro de este repositorio** como submódulo (`externos/TAIH_Seguridad`, rama `features/develop`, CLAUDE.md 14.4). Clone con `git clone --recurse-submodules <url>`; si ya lo clonó sin esa opción, corra `git submodule update --init`. Los submódulos `externos/TAIH_Urgencias` y `externos/TAIH_PisoHospitalario` solo se usan para la demostración con módulos reales (ver abajo); no hacen falta para compilar. No hace falta tener encendido ningún otro módulo: Trabajo Social y los tokens de servicio están en modo `Simulado` y `scripts/iniciar.ps1` levanta una Seguridad local desde el submódulo.
- Docker Desktop (para el replica set). Sin Docker, ver "Mongo sin Docker" abajo.
- Opcional, para el reporte de cobertura: `dotnet tool install --global dotnet-reportgenerator-globaltool`

## Autenticación (CLAUDE.md 14)

Seguridad es el **único emisor** de tokens: RS256, `iss=hospital-seguridad`, `aud=hospital-api`. Expediente solo los **valida** con la llave pública que descarga del JWKS de Seguridad (`Seguridad:Url`, en desarrollo `http://localhost:5089`). No hay llaves compartidas, HS256 ni emisores por módulo, y Expediente no emite tokens.

- Usuarios: `rol` y `modulo` pueden venir como lista. Cuentan los roles que empiezan con `EXP_` (`EXP_REGISTRO`, `EXP_MEDICO`, `EXP_ENFERMERIA`, `EXP_RESPONSABLE`, `EXP_ADMIN`) y `modulo` debe contener `EXP`. Los permisos son la unión de esos roles (tabla 6.2).
- Otros módulos: token de servicio de Seguridad con `rol=SERVICIO` y `modulo=<código>` (CE, URG, HOS, QX, IMG, FAR, TS, ALM). Seguridad los emite en `POST /connect/token` (contrato v1.3); cada módulo debe registrar ahí su aplicación.
- Plan B, si el Discovery de Seguridad falla: `Seguridad:JwksDirecto=true` descarga `{Seguridad:Url}/.well-known/jwks.json` directo (en caché).

**Modo de pruebas locales (solo Development).** Mientras Seguridad no entregue usuarios de prueba, la API puede aceptar tokens RS256 firmados con una llave de prueba propia. La API **no arranca** si este modo está activo fuera de Development.

```powershell
# 1. Llave pública de prueba (la privada se crea la primera vez en %LOCALAPPDATA%\TAIH_Expediente, fuera del repo)
$llave = dotnet run --project tests/TAIH_ExpedienteClinico.TokensPrueba -- llave
cd TAIH_ExpedienteClinico
dotnet user-secrets set "Autenticacion:ModoPruebas" "true"
dotnet user-secrets set "Autenticacion:PruebasLocales:LlavePublicaPem" "$llave"
cd ..
# 2. Un token de 60 minutos por rol, o de servicio de un módulo
dotnet run --project tests/TAIH_ExpedienteClinico.TokensPrueba -- EXP_MEDICO
dotnet run --project tests/TAIH_ExpedienteClinico.TokensPrueba -- SERVICIO CE
```

## Secretos (nunca en el repositorio)

| Variable | Qué es |
|---|---|
| `MONGO_CONNECTION_STRING` | Cadena de conexión con `replicaSet=rs0`. |
| `SEG_CLIENT_SECRET` | Secreto de cliente de Expediente en Seguridad, para pedir tokens de servicio (`client_credentials`) al llamar a Trabajo Social. Solo con `Integraciones:TokenServicio:Modo=Seguridad`; mientras Seguridad no registre a Expediente se queda `Simulado`. |

Con `dotnet run` se pueden poner en **User Secrets**:

```powershell
cd TAIH_ExpedienteClinico
dotnet user-secrets set "Mongo:ConnectionString" "mongodb://localhost:27017,localhost:27018,localhost:27019/?replicaSet=rs0"
```

Con Docker: copie `.env.example` a `.env` (está en `.gitignore`) y llene solo lo que necesite.

## Cómo correrlo

**Lo más fácil: todo con un comando** (abre Docker, prepara Seguridad y el `.env`, y levanta la base, la API y la página):

```powershell
powershell -ExecutionPolicy Bypass -File scripts/iniciar.ps1                              # en esta máquina
powershell -ExecutionPolicy Bypass -File scripts/iniciar.ps1 -Red -IpSeguridad <IP>       # con otros equipos, misma Seguridad
powershell -ExecutionPolicy Bypass -File scripts/iniciar.ps1 -Red                         # con otros equipos, tokens de prueba
powershell -ExecutionPolicy Bypass -File scripts/iniciar.ps1 -Detener
```

Guía para los demás módulos: [docs/GUIA-INTEGRACION-EXPEDIENTE.md](docs/GUIA-INTEGRACION-EXPEDIENTE.md).

**Demostración para la revisión** (réplica, CQRS con MediatR y reglas del contrato, paso a paso; `-Falla` apaga el nodo primario de Mongo para mostrar que otro toma su lugar). Guion de la presentación: [docs/PRESENTACION.md](docs/PRESENTACION.md).

```powershell
powershell -ExecutionPolicy Bypass -File scripts/demo.ps1 -Falla
```

**Opción A: solo la base en Docker, la API y el frontend con dotnet**

```powershell
docker compose up -d                     # replica set rs0 (espera a que quede "healthy")
dotnet run --project TAIH_ExpedienteClinico         # API en http://localhost:5104
dotnet run --project TAIH_ExpedienteClinico.Web     # frontend en http://localhost:5105
```

**Opción B: todo en contenedores**

```powershell
copy .env.example .env    # opcional: SEGURIDAD_URL, modo de pruebas locales
docker compose -f docker-compose.yml -f docker-compose.completo.yml up -d --build
```

No combine las opciones: la A y la B usan el mismo puerto 5104 para la API.

**Si Docker "no abre" o la base se cae:**

- `docker compose ps` debe mostrar `expediente-mongo` como `healthy` (tarda de 30 a 60 s). Mientras diga `starting`, la API no puede escribir.
- Docker Desktop necesita unos 2 GB libres. Con poca memoria, su máquina virtual se pausa unos segundos, los nodos dejan de verse y Mongo elige otro primario. Por eso el replica set tolera 30 s sin heartbeat y la API reintenta su inicialización hasta 6 veces. Cierre otros programas, o limite la memoria de WSL con `%UserProfile%\.wslconfig` (`[wsl2]` y `memory=3GB`).
- El primer `--build` descarga los paquetes NuGet dentro del contenedor y puede tardar varios minutos.
- Para empezar desde cero (borra los datos de la base local): `docker compose down -v`.

**Mongo sin Docker (solo para probar en una máquina sin Docker).** Se puede usar un `mongod` 7 local de un solo nodo apagando las transacciones:

```powershell
$env:MONGO_CONNECTION_STRING = "mongodb://127.0.0.1:27017"
$env:Mongo__Transacciones = "false"
dotnet run --project TAIH_ExpedienteClinico
```

Así no hay réplica de lectura ni transacciones; para la entrega se usa el replica set.

## Usar el frontend

1. Abra `http://localhost:5105`.
2. Con Seguridad configurada, use **Iniciar sesión** (ver "Inicio de sesión con Seguridad"). Si no, pegue un JWT emitido por Seguridad (o, en Development, uno de la herramienta de tokens de prueba). El token vive solo en la memoria de la pestaña: al recargar hay que volver a pegarlo (14.5).

El menú y los botones se muestran según el rol (CLAUDE.md 6.2). La API vuelve a validar todo: el frontend solo decide qué mostrar.

**Derechohabiencia simulada (TS-A).** Mientras Trabajo Social no publique su API, la respuesta depende del inicio de la CURP:

| Inicio de CURP | Resultado |
|---|---|
| `VENC...` (p. ej. `VENC850505MDGRRS02`) | Vencida → no se abre el expediente (409) |
| `NOEX...` (p. ej. `NOEX000000HDGRRS00`) | Inexistente → no se abre (409) |
| `CAID...` | Servicio no disponible → se puede continuar sin validar |
| cualquier otra (p. ej. `VIGE900101HDGRRS01`) | Vigente |

## Integración con otros módulos

- Llaman a `http://<host>:5104` con un **token de servicio emitido por Seguridad** (`rol=SERVICIO`, `modulo=<código>`). Los formatos y endpoints están en la sección 7 de [CLAUDE.md](CLAUDE.md).
- Pacientes sin identificar (Urgencias, 15.5): `POST /api/pacientes` con `identificado: false`; Registro completa la identidad con `PUT /api/pacientes/{pacienteUuid}/identidad`.
- Trabajo Social (TS-A y TS-B): `Integraciones:*:Modo` = `Simulado` hasta que exista su API. Después se cambia a `Http` con `BaseUrl` = `http://<host>:5080`.
- Límite de peticiones (429), cabeceras de seguridad y CORS: librería de Seguridad, sección `Seguridad:Proteccion` de `appsettings.json` (`OrigenesPermitidos` = URL del frontend; cuerpo máximo 15 MB por los adjuntos de EXP-6).

## Inicio de sesión con Seguridad (SSO)

Con `SEG_CLIENT_SECRET` en `.env`, la página muestra **Iniciar sesión**: el usuario escribe su contraseña en Seguridad y regresa con su rol (OpenID Connect Authorization Code + PKCE, contrato v1.3). Los tokens se quedan en el servidor de la página; el navegador solo recibe una cookie `HttpOnly` y sus llamadas a `/api` pasan por el puerto 5105. Sin el secreto, la página pide pegar un token de pruebas.

Para probarlo en una sola máquina (Seguridad, roles, usuarios y aplicaciones incluidos):

```powershell
powershell -ExecutionPolicy Bypass -File scripts/seguridad-local.ps1
docker compose -f docker-compose.yml -f docker-compose.completo.yml up -d --build
powershell -ExecutionPolicy Bypass -File scripts/ejemplo-modulos.ps1 -Seguridad    # módulos con tokens reales
powershell -ExecutionPolicy Bypass -File scripts/seguridad-local.ps1 -Detener      # al terminar
```

Las contraseñas y llaves quedan en `%LOCALAPPDATA%\TAIH_Expediente\seguridad-local`, fuera del repositorio. Cada instalación de Seguridad firma con su propia llave: un token solo sirve si nuestra API y quien la llama usan **la misma** Seguridad (`SEGURIDAD_URL` en `.env`). Al usar una Seguridad en red hay que registrar ahí `http://<host>:5105/signin-oidc` y `http://<host>:5105/signout-callback-oidc`.

## Módulos reales de otros equipos en la misma máquina

Para demostrar las dependencias con el sistema real de cada equipo (no simulado), `scripts/modulo-local.ps1` levanta un módulo desde su propio código (submódulo en `externos/`, sin modificarlo) en versión ligera: una sola base sin réplica y sus propios simuladores para los módulos que no son Expediente. Su API se une a la red de Docker de Expediente (`expediente-mongo:5104`) y pide su token de servicio a la Seguridad local con su aplicación de prueba. Requiere Expediente levantado con `scripts/iniciar.ps1`. Por memoria corre **un módulo a la vez**: al levantar uno, el script apaga los demás.

| Módulo | Comando | Página | Relación con Expediente |
|---|---|---|---|
| Urgencias | `-Modulo urgencias` | http://localhost:5111 | Consulta ficha y resumen; manda nota inicial (`NOTA_MEDICA`/`CONSULTA`) y reporte de atención al egresar |
| Piso Hospitalario | `-Modulo piso` | http://localhost:4200 | Manda historial clínico de piso (`NOTA_MEDICA`/`EVOLUCION`) o resumen de estancia |
| Quirófano | `-Modulo quirofano` | http://localhost:5207 (SSO, usuario `qx.cirujano`) | Consulta el resumen clínico (EXP-4) en la verificación preoperatoria; manda incidencias y notas anestésica y postoperatoria |
| Imagenología | `-Modulo imagenologia` | http://localhost:5027 | Manda el resultado del estudio (EXP-6, `RESULTADO_IMAGENOLOGIA`). Exige HTTPS hacia Expediente: un proxy TLS con certificado propio de la laptop |
| Trabajo Social | `-Modulo trabajo-social` | http://localhost:4300 (API 5080) | Expediente le consulta derechohabiencia (TS-A, CU-01) y personal (TS-B): la API de Expediente pasa a modo `Http` mientras está arriba. Trabajo Social nos consulta la ficha con contacto (EXP-2, `GET /api/Integracion/paciente/{uuid}/expediente`). Su nota social (EXP-6) aún no la envía su código: `dependencias/trabajo-social/enviar-nota.ps1` la manda con su token y la forma del contrato |
| Farmacia | `-Modulo farmacia` | http://localhost:5209 | Consulta el resumen clínico y los laboratorios (EXP-4, EXP-9) al validar recetas |
| Consulta Externa | `-Modulo consulta-externa` | http://localhost:5203 | Corre completo, pero sus envíos van a **su** simulador de Expediente: aún firma sus tokens con HS256 propio y Seguridad v1.3 exige RS256 de Seguridad |

```powershell
powershell -ExecutionPolicy Bypass -File scripts/modulo-local.ps1 -Modulo quirofano            # levantar (apaga los demás)
powershell -ExecutionPolicy Bypass -File scripts/modulo-local.ps1 -Modulo quirofano -Detener   # apagar (conserva datos)
powershell -ExecutionPolicy Bypass -File scripts/modulo-local.ps1 -DetenerTodos                 # apagar todos
```

Para que Quirófano e Imagenología tengan trabajo de María, `dependencias/quirofano/enviar-solicitud.ps1` y `dependencias/imagenologia/enviar-solicitud.ps1` les mandan una solicitud como lo haría Urgencias (token de servicio de la Seguridad local).

Secretos, contraseñas y certificados se generan en `%LOCALAPPDATA%\TAIH_Expediente\<modulo>-local\`, fuera del repositorio. Los recorridos para mostrarlo están en [docs/PRESENTACION.md](docs/PRESENTACION.md), sección 6.0. Almacén no se incluye: su código no llama a Expediente (solo lo menciona una prueba).

## Ejemplo con los demás módulos

Simula a Urgencias, Imagenología, Quirófano y Piso enviando el caso de una paciente y muestra qué ve cada módulo. Requiere la API con el modo de pruebas locales:

```powershell
powershell -ExecutionPolicy Bypass -File scripts/ejemplo-modulos.ps1
```

## Pruebas y cobertura

```powershell
dotnet test tests/TAIH_ExpedienteClinico.UnitTests
dotnet test tests/TAIH_ExpedienteClinico.WebTests          # inicio de sesión de la página
dotnet test tests/TAIH_ExpedienteClinico.IntegrationTests   # levanta su propio MongoDB 7 temporal (EphemeralMongo); no necesita Docker
powershell -ExecutionPolicy Bypass -File scripts/cobertura.ps1   # ambas, una tras otra, y reporte en cobertura/reporte/index.html
```

Las pruebas de integración usan MongoDB **7** porque los binarios de MongoDB 8 no arrancan en Windows 10. Los dos proyectos de prueba se corren uno tras otro: en paralelo, el reporte de integración sale vacío. GitHub Actions (`.github/workflows/main.yml`) hace lo mismo, descarga también el submódulo de Seguridad (si es privado, necesita el secret `TAIH_SEGURIDAD_TOKEN`) y publica el reporte como artefacto.

## Respaldos (CU-23)

Se escriben en `Respaldos:Directorio` (por defecto `respaldos/` junto a la API; ignorado por git). **Contienen datos de pacientes**: en un despliegue real apunte `Respaldos__Directorio` a un volumen fuera del repositorio.
