param(
    [switch]$Installer,
    [string]$IsccPath = ""
)
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $root "src/Solaris.App/Solaris.App.csproj"
[xml]$projectXml = Get-Content $project
$version = [string]$projectXml.Project.PropertyGroup.Version
$stage = Join-Path $root ("releases/staging/" + [guid]::NewGuid().ToString("N"))
$app = Join-Path $stage "app"
$helper = Join-Path $stage "helper"
$output = Join-Path $root ("releases/" + $version)
New-Item -ItemType Directory -Force $app,$helper,$output | Out-Null
function Publish-SolarisProject([string]$ProjectPath, [string]$Destination) {
    dotnet publish $ProjectPath -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o $Destination
    if ($LASTEXITCODE -ne 0) { throw "Falha na publicação de $ProjectPath" }
}
Publish-SolarisProject $project $app
Publish-SolarisProject (Join-Path $root "src/Solaris.Elevated/Solaris.Elevated.csproj") $helper
Copy-Item (Join-Path $helper "*") $app -Recurse -Force
if ($Installer) {
    if (!$IsccPath) {
        $command = Get-Command ISCC.exe -ErrorAction SilentlyContinue
        if ($command) { $IsccPath = $command.Source }
    }
    if (!$IsccPath -or !(Test-Path -LiteralPath $IsccPath)) {
        throw "Informe -IsccPath com o caminho do compilador Inno Setup."
    }
    $oldVersion = $env:SOLARIS_BUILD_VERSION
    $oldSource = $env:SOLARIS_BUILD_SOURCE
    $oldOutput = $env:SOLARIS_BUILD_OUTPUT
    try {
        $env:SOLARIS_BUILD_VERSION = $version
        $env:SOLARIS_BUILD_SOURCE = $app
        $env:SOLARIS_BUILD_OUTPUT = $output
        & $IsccPath (Join-Path $root "installer/SOLARIS.iss")
        if ($LASTEXITCODE -ne 0) { throw "Falha na compilação do instalador." }
    }
    finally {
        $env:SOLARIS_BUILD_VERSION = $oldVersion
        $env:SOLARIS_BUILD_SOURCE = $oldSource
        $env:SOLARIS_BUILD_OUTPUT = $oldOutput
    }
}
Write-Output "Publicação: $app"
Write-Output "Saída do instalador: $output"
