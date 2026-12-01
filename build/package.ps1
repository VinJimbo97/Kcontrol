# Construye los paquetes de KControl en artifacts\:
#   KControl-<version>-portable.zip   (descomprimir y usar; datos junto al .exe)
#   KControl-<version>-setup.exe      (instalador; comprueba e instala los drivers)
#
# Uso:  powershell -ExecutionPolicy Bypass -File build\package.ps1 [-SkipTests] [-SkipInstaller]
# Requisitos: .NET 10 SDK, Inno Setup 6 (solo para el instalador). Los drivers se descargan solos.
# (Script solo en ASCII a proposito: Windows PowerShell 5.1 lee los .ps1 sin BOM como ANSI.)

param([switch]$SkipTests, [switch]$SkipInstaller)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$artifacts = Join-Path $root 'artifacts'
$utf8Bom = New-Object System.Text.UTF8Encoding $true

function Write-Step($text) { Write-Host "==> $text" -ForegroundColor Cyan }
function Invoke-Checked([scriptblock]$command, [string]$what) {
    & $command
    if ($LASTEXITCODE -ne 0) { throw "$what fallo (codigo $LASTEXITCODE)" }
}
# Copia un texto en UTF-8 CON BOM: el Bloc de notas antiguo e Inno Setup lo necesitan para las tildes.
function Copy-TextWithBom([string]$source, [string]$destination, [hashtable]$replace = @{}) {
    $text = [IO.File]::ReadAllText($source)
    foreach ($key in $replace.Keys) { $text = $text.Replace($key, $replace[$key]) }
    [IO.File]::WriteAllText($destination, $text, $utf8Bom)
}

# ---------------------------------------------------------------- version
[xml]$props = Get-Content (Join-Path $root 'Directory.Build.props')
$version = @($props.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { $_ })[0]
if (-not $version) { throw 'No se encontro <Version> en Directory.Build.props' }
Write-Host "KControl $version" -ForegroundColor Green

# ---------------------------------------------------------------- drivers
$lib = Join-Path $root 'lib'
$needed = @('interception\install-interception.exe', 'interception\x64\interception.dll', 'interception\LICENSE-LGPL-3.0.txt', 'vigembus\LICENSE.txt')
$missing = $needed | Where-Object { -not (Test-Path (Join-Path $lib $_)) }
$vigemInstaller = Get-ChildItem (Join-Path $lib 'vigembus') -Filter 'ViGEmBus_*.exe' -ErrorAction SilentlyContinue | Select-Object -First 1
if ($missing -or -not $vigemInstaller) {
    Write-Step 'Faltan drivers en lib\: descargando'
    Invoke-Checked { powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'get-drivers.ps1') } 'get-drivers.ps1'
    $vigemInstaller = Get-ChildItem (Join-Path $lib 'vigembus') -Filter 'ViGEmBus_*.exe' | Select-Object -First 1
}

# ---------------------------------------------------------------- tests
if (-not $SkipTests) {
    Write-Step 'Tests'
    Invoke-Checked { dotnet test (Join-Path $root 'tests\KControl.Core.Tests') -c Release -v q --nologo } 'dotnet test'
}

# ---------------------------------------------------------------- publish
$publish = Join-Path $artifacts 'publish'
if (Test-Path $artifacts) { Remove-Item -Recurse -Force $artifacts }
Write-Step 'Publicando (self-contained, un solo .exe)'
Invoke-Checked {
    dotnet publish (Join-Path $root 'src\KControl.UI') -c Release -o $publish -p:PublishProfileKControl=true -v q --nologo
} 'dotnet publish'

$exe = Join-Path $publish 'KControl.exe'
$dll = Join-Path $publish 'interception.dll'
if (-not (Test-Path $exe)) { throw 'No se genero KControl.exe' }
if (-not (Test-Path $dll)) { throw 'interception.dll no esta junto al .exe publicado' }
Write-Host '    Publicado:'
Get-ChildItem $publish -File | ForEach-Object { Write-Host ('      {0,-28} {1,10:N0} KB' -f $_.Name, ($_.Length / 1KB)) }

# ---------------------------------------------------------------- carpeta comun (stage)
Write-Step 'Preparando archivos'
$stage = Join-Path $artifacts 'stage\KControl'
New-Item -ItemType Directory -Force $stage | Out-Null
Copy-Item $exe, $dll $stage
New-Item -ItemType Directory -Force (Join-Path $stage 'Drivers\Interception'), (Join-Path $stage 'Drivers\ViGEmBus') | Out-Null
Copy-Item (Join-Path $lib 'interception\install-interception.exe') (Join-Path $stage 'Drivers\Interception')
Copy-Item (Join-Path $lib 'interception\LICENSE-LGPL-3.0.txt') (Join-Path $stage 'Drivers\Interception')
Copy-Item $vigemInstaller.FullName (Join-Path $stage 'Drivers\ViGEmBus')
Copy-Item (Join-Path $lib 'vigembus\LICENSE.txt') (Join-Path $stage 'Drivers\ViGEmBus')
Copy-TextWithBom (Join-Path $root 'installer\LEEME.txt') (Join-Path $stage 'LEEME.txt') @{ '{VERSION}' = $version }
Copy-TextWithBom (Join-Path $root 'THIRD-PARTY-NOTICES.txt') (Join-Path $stage 'THIRD-PARTY-NOTICES.txt')

# ---------------------------------------------------------------- portable
Write-Step 'Portable'
$portableRoot = Join-Path $artifacts 'portable'
$portable = Join-Path $portableRoot 'KControl'
New-Item -ItemType Directory -Force $portableRoot | Out-Null
Copy-Item -Recurse $stage $portable
# Este archivo es la "marca" de version portable: con el, los datos se guardan en Data\ junto al .exe.
Set-Content -Path (Join-Path $portable 'KControl.portable') -Encoding ASCII -Value @(
    'Este archivo indica que KControl es la version portable:',
    'los perfiles y el registro se guardan en la carpeta Data, junto a KControl.exe.',
    'Si lo borras, KControl usara %APPDATA%\KControl como la version instalada.')
$zip = Join-Path $artifacts "KControl-$version-portable.zip"
Compress-Archive -Path $portable -DestinationPath $zip -CompressionLevel Optimal

# ---------------------------------------------------------------- instalador
if (-not $SkipInstaller) {
    Write-Step 'Instalador (Inno Setup)'
    $iscc = @("${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe", "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe") |
        Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $iscc) { throw 'No se encontro Inno Setup 6 (winget install JRSoftware.InnoSetup) o usa -SkipInstaller' }

    # Inno Setup necesita el .iss en UTF-8 CON BOM para leer bien las tildes.
    $iss = Join-Path $artifacts 'KControl.iss'
    Copy-TextWithBom (Join-Path $root 'installer\KControl.iss') $iss
    Invoke-Checked {
        & $iscc /Q "/DAppVersion=$version" "/DRoot=$root" "/DStage=$stage" "/DOut=$artifacts" "/DViGEmInstaller=$($vigemInstaller.Name)" $iss
    } 'ISCC'
}

# ---------------------------------------------------------------- resumen
Write-Step 'Listo'
Get-ChildItem $artifacts -File | Where-Object { $_.Extension -in '.zip', '.exe' } | ForEach-Object {
    $hash = (Get-FileHash $_.FullName -Algorithm SHA256).Hash.Substring(0, 16)
    Write-Host ('    {0,-36} {1,8:N1} MB   SHA256 {2}...' -f $_.Name, ($_.Length / 1MB), $hash) -ForegroundColor Green
}
