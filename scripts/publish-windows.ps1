[CmdletBinding()]
param(
    [ValidateSet("Release", "Debug")]
    [string]$Configuration = "Release",
    [string[]]$Profiles = @("win-x64", "win-x86"),
    [switch]$NoRestore
)

$ErrorActionPreference = "Stop"

$repoRoot = Resolve-Path (Join-Path $PSScriptRoot "..")
$projectPath = Join-Path $repoRoot "ModbusLab\ModbusLab.csproj"

foreach ($profile in $Profiles) {
    Write-Host "Publishing ModbusLab ($profile, $Configuration)..."

    $arguments = @(
        "publish",
        $projectPath,
        "-c", $Configuration,
        "/p:PublishProfile=$profile"
    )

    if ($NoRestore) {
        $arguments += "--no-restore"
    }

    & dotnet @arguments
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish failed for profile '$profile'."
    }
}

Write-Host "Publish outputs:"
foreach ($profile in $Profiles) {
    Write-Host " - artifacts\publish\ModbusLab\$profile\ModbusLab.exe"
}
