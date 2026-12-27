[CmdletBinding()]
param(
    [string]$GameDir,
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release"
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$ScriptDir = $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($GameDir)) {
    $GameDir = Join-Path (Split-Path -Parent $ScriptDir) "SUPERHOT"
}

$Project = Join-Path $ScriptDir "SuperhotCrouch.csproj"
$OutputDll = Join-Path $ScriptDir "bin/$Configuration/net472/SuperhotCrouch.dll"
$ModsDir = Join-Path $GameDir "Mods"
$DestinationDll = Join-Path $ModsDir "SuperhotCrouch.dll"

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw "The dotnet SDK is required but was not found on PATH."
}

dotnet build $Project --configuration $Configuration --nologo "-p:GameDir=$GameDir"
if ($LASTEXITCODE -ne 0) {
    throw "Build failed with exit code $LASTEXITCODE."
}

if (-not (Test-Path $OutputDll)) {
    throw "Build output was not found at $OutputDll."
}

New-Item -ItemType Directory -Path $ModsDir -Force | Out-Null
Copy-Item -Path $OutputDll -Destination $DestinationDll -Force

Write-Host "Built $DestinationDll"
