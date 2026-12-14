# Simula que Trabajo Social da de alta a una persona como derechohabiente, para enseñar después que Expediente abre su
# expediente validando con Trabajo Social (CU-01 y CU-02: "el que pide, pregunta"; Trabajo Social no nos avisa).
# Lo escribe directo en SU base (contenedor trabajo-social-local-db), porque su sistema no tiene pantalla ni API para
# dar de alta personas: en su tabla paciente_paciente el paciente "viene de Expediente" (espejo de solo lectura) y su
# POST /api/Pacientes/derechohabiencia solo agrega derechohabiencia a un paciente que ya existe allá.
#
#   powershell -ExecutionPolicy Bypass -File dependencias/trabajo-social/alta-derechohabiente.ps1
#   powershell -ExecutionPolicy Bypass -File dependencias/trabajo-social/alta-derechohabiente.ps1 -Vencida
param(
    [string]$Nombre = "Laura Gómez Ruiz",
    [string]$FechaNacimiento = "1985-03-15",
    [ValidateSet("F", "M")][string]$Sexo = "F",
    [switch]$Vencida
)

$ErrorActionPreference = "Stop"
$archivoEnv = Join-Path $env:LOCALAPPDATA "TAIH_Expediente\trabajo-social-local\modulo.env"
if (-not (Test-Path $archivoEnv)) { throw "Primero levante Trabajo Social: scripts/modulo-local.ps1 -Modulo trabajo-social" }
$linea = [IO.File]::ReadAllLines($archivoEnv) | Where-Object { $_ -like "TS_SA_PASSWORD=*" } | Select-Object -Last 1
$contrasena = $linea.Substring("TS_SA_PASSWORD=".Length)

# CURP nueva con el formato válido (no se cruza con datos reales): 4 letras, fecha AAMMDD, sexo H/M, DG, 3 consonantes, 2 dígitos.
$letras = "ABCDEFGHIJKLMNOPQRSTUVWXYZ"; $consonantes = "BCDFGHJKLMNPQRSTVWXYZ"
$azar = New-Object Random
$fecha = [datetime]::ParseExact($FechaNacimiento, "yyyy-MM-dd", $null)
$curp = (-join (1..4 | ForEach-Object { $letras[$azar.Next(26)] })) + $fecha.ToString("yyMMdd") + $(if ($Sexo -eq "F") { "M" } else { "H" }) +
        "DG" + (-join (1..3 | ForEach-Object { $consonantes[$azar.Next(21)] })) + $azar.Next(10) + $azar.Next(10)
$afiliacion = -join (1..11 | ForEach-Object { $azar.Next(10) })
$estado = if ($Vencida) { "NoVigente" } else { "Vigente" }
$hasta = if ($Vencida) { "2025-06-30" } else { "2027-12-31" }

$sql = @"
SET NOCOUNT ON;
DECLARE @id INT = (SELECT ISNULL(MAX(id_paciente), 0) + 1 FROM dbo.paciente_paciente);
INSERT INTO dbo.paciente_paciente (id_paciente, nombre, curp, fecha_nacimiento, sexo)
VALUES (@id, N'$Nombre', '$curp', '$FechaNacimiento', '$Sexo');
INSERT INTO dbo.paciente_derechohabiencia (id_paciente, institucion, numero_afiliacion, estado, tipo, vigente_hasta, clinica_adscripcion)
VALUES (@id, 'ISSSTE', '$afiliacion', '$estado', 'TITULAR', '$hasta', 'UMF 05 Durango');
"@
$ErrorActionPreference = "Continue"
docker exec trabajo-social-local-db /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P $contrasena -C -I -b -d TAIH_TrabajoSocial -Q $sql 2>&1 | Out-Null
$ErrorActionPreference = "Stop"
if ($LASTEXITCODE -ne 0) { throw "No se pudo registrar en la base de Trabajo Social. ¿Está levantado? scripts/modulo-local.ps1 -Modulo trabajo-social" }

Write-Host "Trabajo Social registró a $Nombre como derechohabiente $(if ($Vencida) { 'VENCIDO' } else { 'VIGENTE' })." -ForegroundColor Green
Write-Host "  CURP:               $curp"
Write-Host "  Fecha de nacimiento: $FechaNacimiento   Sexo: $Sexo"
Write-Host "  Afiliación:         $afiliacion (ISSSTE, TITULAR, hasta $hasta, UMF 05 Durango)"
Write-Host ""
Write-Host "Así lo ve Trabajo Social (TS-A): http://localhost:5080/api/derechohabiencias?curp=$curp"
Write-Host "Ahora, en Expediente (http://localhost:5105) con exp.registro: Abrir expediente con esa CURP y esos datos."
