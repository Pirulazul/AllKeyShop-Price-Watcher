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
$stage = Join-Path $root ('obj\Package-' + [guid]::NewGuid().ToString('N'))
$toolboxOutput = Join-Path $root 'obj\ToolboxOutput'
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force $stage, $toolboxOutput, $dist | Out-Null
foreach ($file in 'AllKeyShopPriceWatcher.dll', 'extension.yaml', 'icon.png') {
    Copy-Item -LiteralPath (Join-Path $build $file) -Destination $stage -Force
}
foreach ($file in 'LICENSE', 'THIRD-PARTY-NOTICES.md') {
    Copy-Item -LiteralPath (Join-Path $root $file) -Destination $stage -Force
}

$languages = Join-Path $stage 'Localization'
New-Item -ItemType Directory -Path $languages | Out-Null
foreach ($resource in Get-ChildItem (Join-Path $root 'Localization') -Filter '*.xaml' -File) {
    Copy-Item -LiteralPath (Join-Path $build "Localization\$($resource.Name)") -Destination $languages
}
if (!(Test-Path (Join-Path $languages 'en_US.xaml'))) { throw 'Falta el idioma de respaldo.' }

$manifest = Get-Content -LiteralPath (Join-Path $stage 'extension.yaml') -Raw
$id = [regex]::Match($manifest, '(?m)^Id:[ \t]*([a-zA-Z0-9._-]+)[ \t]*\r?$').Groups[1].Value
$version = [regex]::Match($manifest, '(?m)^Version:[ \t]*([0-9]+(?:\.[0-9]+){1,3})[ \t]*\r?$').Groups[1].Value
if (-not $id -or -not $version) { throw 'El manifiesto debe incluir un Id y una versión válidos.' }

& $Toolbox pack $stage $toolboxOutput
if ($LASTEXITCODE -ne 0) { throw 'Toolbox no pudo generar el paquete.' }

$generated = Join-Path $toolboxOutput "${id}_$($version.Replace('.', '_')).pext"
$package = Join-Path $dist "AllKeyShopWatcher_${version}.pext"
Move-Item -LiteralPath $generated -Destination $package -Force
Write-Output $package
