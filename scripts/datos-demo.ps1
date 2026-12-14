# Crea expedientes ANTIGUOS de ejemplo para mostrar CU-22 (proponer pasivos: más de 730 días sin actividad) y
# CU-24 (depuración: más de 5 años). Con datos recién capturados esas listas salen vacías.
# Cada corrida agrega dos pacientes nuevos (datos inventados), así se puede repetir la demostración.
#
# Uso:  powershell -ExecutionPolicy Bypass -File scripts/datos-demo.ps1
$ErrorActionPreference = "Stop"
$contenedor = "expediente-mongo"
$n = Get-Random -Minimum 100000 -Maximum 999999

$script = @"
const db0 = db.getSiblingDB('hospital_expediente');
const ahora = new Date();
const haceAnios = a => new Date(ahora.getTime() - a * 365.25 * 24 * 3600 * 1000);
function paciente(sufijo, nombre, ap, am, curp, nacimiento, sexo, estado, anios, anioExp) {
  const uuid = crypto.randomUUID();
  const viejo = haceAnios(anios);
  return {
    pacienteUuid: uuid, numeroExpediente: 'EXP-' + anioExp + '-' + sufijo,
    nombre: nombre, apellidoPaterno: ap, apellidoMaterno: am,
    nombreBusqueda: (nombre + ' ' + ap + ' ' + am).toUpperCase(),
    curp: curp, fechaNacimiento: nacimiento, sexo: sexo, identidadProvisional: false, edadAproximadaAnios: null,
    descripcion: null, grupoSanguineo: null, rh: null, domicilio: null, contacto: null, personaResponsable: null,
    estadoExpediente: estado, derechohabienciaValidada: true, derechohabiencia: null, fallecido: false,
    fechaFallecimiento: null, origen: { moduloOrigen: 'REGISTRO', folioReferencia: 'EXP-UI-DEMO' + anioExp + sufijo },
    ultimaActividad: viejo, historialCambios: [], creadoEn: viejo,
    creadoPorPersonalUuid: 'b2c3d4e5-f6a7-4b8c-9d0e-1f2a3b4c5d6e', actualizadoEn: viejo
  };
}
const pasivo = paciente('$n', 'Ernesto', 'Inactivo', 'Demo', 'INAE$($n)HDGRRS01', '1970-02-10', 'M', 'ACTIVO', 3, 2023);
const antiguo = paciente('$n', 'Carmen', 'Antigua', 'Demo', 'ANTC$($n)MDGRRS02', '1955-07-21', 'F', 'PASIVO', 6, 2020);
db0.pacientes.insertMany([pasivo, antiguo]);
print('Para pasar a pasivo (3 años sin actividad): ' + pasivo.nombre + ' ' + pasivo.apellidoPaterno + ' · ' + pasivo.numeroExpediente);
print('Para depurar (6 años sin actividad):        ' + antiguo.nombre + ' ' + antiguo.apellidoPaterno + ' · ' + antiguo.numeroExpediente);
"@

$archivo = Join-Path $env:TEMP "expediente-datos-demo.js"
[IO.File]::WriteAllText($archivo, $script, (New-Object Text.UTF8Encoding($false)))
docker cp $archivo "${contenedor}:/tmp/datos-demo.js" | Out-Null
docker exec $contenedor mongosh "mongodb://localhost:27017,localhost:27018,localhost:27019/?replicaSet=rs0" --quiet --file /tmp/datos-demo.js
if ($LASTEXITCODE -ne 0) { throw "No se pudieron crear los datos de ejemplo (vea el mensaje de arriba). Si Docker está apagado, corra scripts/iniciar.ps1" }
Remove-Item $archivo
Write-Host "Entre como exp.responsable -> Responsable del expediente: pestañas 'Activo / pasivo' y 'Depuración'." -ForegroundColor Cyan
