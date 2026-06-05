[CmdletBinding()]
param(
    [switch]$Clean,
    [switch]$Serve,
    [switch]$SkipInstall,
    [string]$Address = "127.0.0.1:8001"
)

$ErrorActionPreference = "Stop"

$repoRoot = Resolve-Path (Join-Path $PSScriptRoot "..")
$venvDir = Join-Path $repoRoot ".venv-docs"
$docsConfig = Join-Path $repoRoot "docs\config\mkdocs.yml"
$requirements = Join-Path $repoRoot "docs\config\requirements-docs.txt"
$siteDir = Join-Path $repoRoot "site"

function Get-VenvPython {
    $windowsPython = Join-Path $venvDir "Scripts\python.exe"
    $unixPython = Join-Path $venvDir "bin/python"

    if (Test-Path $windowsPython) {
        return $windowsPython
    }

    if (Test-Path $unixPython) {
        return $unixPython
    }

    return $null
}

function New-DocsVenv {
    if (Get-Command python -ErrorAction SilentlyContinue) {
        & python -m venv $venvDir
        return
    }

    if (Get-Command py -ErrorAction SilentlyContinue) {
        & py -3 -m venv $venvDir
        return
    }

    throw "Python was not found. Install Python 3.12+ and retry."
}

if (-not (Test-Path $requirements)) {
    throw "Documentation requirements file not found: $requirements"
}

if (-not (Test-Path $docsConfig)) {
    throw "MkDocs configuration file not found: $docsConfig"
}

if ($Clean -and (Test-Path $siteDir)) {
    Remove-Item -LiteralPath $siteDir -Recurse -Force
}

if (-not (Get-VenvPython)) {
    Write-Host "Creating documentation virtual environment..."
    New-DocsVenv
}

$python = Get-VenvPython
if (-not $python) {
    throw "Virtual environment was created, but its Python executable was not found."
}

if (-not $SkipInstall) {
    Write-Host "Installing documentation dependencies..."
    & $python -m pip install --upgrade pip
    & $python -m pip install -r $requirements
}

Write-Host "Building documentation..."
Push-Location $repoRoot
try {
    & $python -m mkdocs build --strict -f $docsConfig

    if ($Serve) {
        Write-Host "Serving documentation at http://$Address/"
        & $python -m mkdocs serve -a $Address -f $docsConfig
    }
}
finally {
    Pop-Location
}
