[CmdletBinding()]
param(
    [string]$Version = "1.1.0",
    [ValidateSet("Release", "Debug")]
    [string]$Configuration = "Release",
    [switch]$SkipScreenshots,
    [switch]$SkipPublish,
    [switch]$SkipDocs
)

$ErrorActionPreference = "Stop"

$repoRoot = Resolve-Path (Join-Path $PSScriptRoot "..")
$projectPath = Join-Path $repoRoot "ModbusLab\ModbusLab.csproj"

if ($Version -notmatch '^\d+\.\d+\.\d+$') {
    throw "Version must use <major>.<minor>.<patch>, for example 1.1.0."
}

$assemblyVersion = "$Version.0"

function Invoke-Checked {
    param(
        [string]$Label,
        [scriptblock]$Command
    )

    Write-Host ""
    Write-Host "== $Label =="
    & $Command
    if ($LASTEXITCODE -ne 0) {
        throw "$Label failed with exit code $LASTEXITCODE."
    }
}

function Set-ProjectVersion {
    param([string]$Path)

    $content = Get-Content -LiteralPath $Path -Raw
    $content = [regex]::Replace($content, '<Version>[^<]+</Version>', "<Version>$Version</Version>")
    $content = [regex]::Replace($content, '<AssemblyVersion>[^<]+</AssemblyVersion>', "<AssemblyVersion>$assemblyVersion</AssemblyVersion>")
    $content = [regex]::Replace($content, '<FileVersion>[^<]+</FileVersion>', "<FileVersion>$assemblyVersion</FileVersion>")
    $content = [regex]::Replace($content, '<InformationalVersion>[^<]+</InformationalVersion>', "<InformationalVersion>$Version</InformationalVersion>")
    Set-Content -LiteralPath $Path -Value $content -NoNewline
}

Push-Location $repoRoot
try {
    Write-Host "Preparing ModbusLab release $Version"
    Set-ProjectVersion -Path $projectPath

    Invoke-Checked "Build (warnings as errors)" {
        dotnet build .\ModbusLab.slnx -c $Configuration /warnaserror
    }

    Invoke-Checked "Tests" {
        dotnet test .\ModbusLab.slnx -c $Configuration --no-build --no-restore
    }

    if (-not $SkipScreenshots) {
        Invoke-Checked "Screenshot refresh" {
            .\scripts\update-screenshots.ps1
        }
    }

    if (-not $SkipDocs) {
        Invoke-Checked "Documentation validation" {
            .\scripts\build-docs.ps1
        }
    }

    if (-not $SkipPublish) {
        Invoke-Checked "Publish" {
            .\scripts\publish-windows.ps1 -Configuration $Configuration -NoRestore
        }
    }

    Write-Host ""
    Write-Host "Release prep summary:"
    Write-Host " - Version: $Version"
    Write-Host " - Project: ModbusLab\ModbusLab.csproj"
    if (-not $SkipScreenshots) {
        Write-Host " - Screenshots: docs\assets\screenshots"
    }
    if (-not $SkipDocs) {
        Write-Host " - Docs site: site"
    }
    if (-not $SkipPublish) {
        Write-Host " - Publish root: artifacts\publish\ModbusLab"
    }

    if (Get-Command git -ErrorAction SilentlyContinue) {
        Write-Host ""
        Write-Host "Git status:"
        git status --short
    }
}
finally {
    Pop-Location
}
