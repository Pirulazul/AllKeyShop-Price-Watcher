param(
    [string]$Toolbox = (Join-Path $env:LOCALAPPDATA 'Playnite\Toolbox.exe')
)

$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $Toolbox -PathType Leaf)) {
    throw 'Indica la ruta de Toolbox.exe con -Toolbox.'
}

$root = $PSScriptRoot
$project = Join-Path $root 'AllKeyShopPriceWatcher.csproj'
dotnet build $project -c Release
if ($LASTEXITCODE -ne 0) { throw 'Falló la compilación.' }

$build = Join-Path $root 'bin\Release\net462'
$stage = Join-Path $root 'obj\Package'
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force $stage, $dist | Out-Null
foreach ($file in 'AllKeyShopPriceWatcher.dll', 'extension.yaml') {
    Copy-Item -LiteralPath (Join-Path $build $file) -Destination $stage -Force
}
foreach ($file in 'LICENSE', 'THIRD-PARTY-NOTICES.md') {
    Copy-Item -LiteralPath (Join-Path $root $file) -Destination $stage -Force
}

& $Toolbox pack $stage $dist
if ($LASTEXITCODE -ne 0) { throw 'Toolbox no pudo generar el paquete.' }
