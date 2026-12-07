<#
.SYNOPSIS
    Compila y firma File Manager para Android: AAB para Play y APK para instalar a mano.

.DESCRIPTION
    Firma con la clave compartida de todas las apps (Mobile\Shared\socratic.keystore, alias
    smsforwarder), que ya pone Mobile\Shared\signing.props: este script no la cambia (constitucion
    Mobile 2). La contrasena nunca se guarda en el repositorio; se toma, por este orden, de
    -KeystorePassword, de SOC_KEYSTORE_PASS, de FILEMANAGER_KEYSTORE_PASSWORD o del fichero
    D:\sOCProjects\password.txt (fuera de los repositorios).

    La version sale del csproj (ApplicationDisplayVersion / ApplicationVersion): hay que subirla antes
    de cada paquete. Los paquetes quedan en releases\ con la version en el nombre. El AAB lleva las ABI
    de 32 y 64 bits que fija el csproj (RuntimeIdentifiers).

    Antes estaba roto: buscaba un socratic.keystore con alias «socratic» en la carpeta de la app (que
    no existe) y compilaba para un TFM fijo.

.EXAMPLE
    pwsh ./build_and_sign.ps1                 # AAB y APK
    pwsh ./build_and_sign.ps1 -Only aab
#>
[CmdletBinding()]
param(
    [string]$KeystorePassword,
    [ValidateSet('both', 'aab', 'apk')]
    [string]$Only = 'both',
    [string]$OutputDir = 'releases',
    [switch]$NoClean
)

$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

if ([string]::IsNullOrWhiteSpace($KeystorePassword)) { $KeystorePassword = $env:SOC_KEYSTORE_PASS }
if ([string]::IsNullOrWhiteSpace($KeystorePassword)) { $KeystorePassword = $env:FILEMANAGER_KEYSTORE_PASSWORD }
if ([string]::IsNullOrWhiteSpace($KeystorePassword)) {
    $passwordFile = Join-Path $PSScriptRoot '..\..\password.txt'
    if (Test-Path $passwordFile) { $KeystorePassword = (Get-Content $passwordFile -Raw).Trim() }
}
if ([string]::IsNullOrWhiteSpace($KeystorePassword)) {
    throw 'Sin contrasena de la clave: pasa -KeystorePassword o define SOC_KEYSTORE_PASS.'
}

$keystore = Join-Path $PSScriptRoot '..\Shared\socratic.keystore'
if (-not (Test-Path $keystore)) { throw "No esta la clave compartida: $keystore" }

# Version y TFM del csproj: es la unica fuente de verdad.
[xml]$project = Get-Content 'FileManager.csproj'
$groups = $project.Project.PropertyGroup
$displayVersion = $groups.ApplicationDisplayVersion | Where-Object { $_ } | Select-Object -First 1
$versionCode = $groups.ApplicationVersion | Where-Object { $_ } | Select-Object -First 1
$framework = ($groups.TargetFrameworks | Where-Object { $_ } | Select-Object -First 1).Split(';')[0].Trim()

Write-Host "File Manager $displayVersion (versionCode $versionCode, $framework)" -ForegroundColor Cyan

if (-not $NoClean) {
    # Compilacion limpia: tras cambiar recursos el incremental deja ids desfasados.
    foreach ($dir in 'bin', 'obj') { if (Test-Path $dir) { Remove-Item $dir -Recurse -Force } }
}

New-Item -ItemType Directory -Force $OutputDir | Out-Null
$publishDir = Join-Path 'bin' 'publish-firmado'

function Invoke-Publish([string]$format) {
    $arguments = @(
        'publish', 'FileManager.csproj', '-c', 'Release', '-f', $framework,
        "-p:AndroidPackageFormat=$format",
        "-p:AndroidSigningStorePass=$KeystorePassword",
        "-p:AndroidSigningKeyPass=$KeystorePassword",
        '-o', $publishDir
    )
    # El AAB falla a menudo a la primera con XABBA7000 «Renaming temporary file failed» (algo bloquea
    # un instante el zip recien escrito): se reintenta antes de dar el error por bueno.
    for ($attempt = 1; $attempt -le 3; $attempt++) {
        Write-Host "Publicando $format (intento $attempt)..." -ForegroundColor Cyan
        & dotnet @arguments
        if ($LASTEXITCODE -eq 0) { return }
    }
    throw "No se pudo publicar el $format."
}

$made = @()
if ($Only -in 'both', 'aab') {
    Invoke-Publish 'aab'
    $aab = Get-ChildItem $publishDir -Filter '*-Signed.aab' | Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if (-not $aab) { throw 'El publish no ha dejado ningun AAB firmado.' }
    $target = Join-Path $OutputDir "FileManager-$displayVersion.aab"
    Copy-Item $aab.FullName $target -Force
    $made += $target
}
if ($Only -in 'both', 'apk') {
    Invoke-Publish 'apk'
    $apk = Get-ChildItem $publishDir -Filter '*-Signed.apk' | Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if (-not $apk) { throw 'El publish no ha dejado ningun APK firmado.' }
    $target = Join-Path $OutputDir "FileManager-$displayVersion.apk"
    Copy-Item $apk.FullName $target -Force
    $made += $target
}

# El versionCode de verdad es el del manifiesto generado (constitucion Mobile 6).
$manifest = Get-ChildItem 'obj\Release' -Recurse -Filter 'AndroidManifest.xml' -ErrorAction SilentlyContinue |
    Where-Object { $_.FullName -match '\\android\\AndroidManifest.xml$' } | Select-Object -First 1
if ($manifest) {
    $code = ([xml](Get-Content $manifest.FullName)).manifest.versionCode
    if ($code -ne $versionCode) { throw "El manifiesto dice versionCode $code y el csproj $versionCode." }
}

Write-Host "`nPaquetes firmados:" -ForegroundColor Green
$made | ForEach-Object { '{0,-50} {1,8:N1} MB' -f $_, ((Get-Item $_).Length / 1MB) | Write-Host }
