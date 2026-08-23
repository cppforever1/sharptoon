#!/usr/bin/env pwsh
<#
.SYNOPSIS
    Builds SharpToon in Release, runs the test suite and produces the NuGet package.
#>
[CmdletBinding()]
param(
    [switch]$NoRestore,
    [switch]$SkipTests,
    [switch]$SkipPack,
    [string]$OutputPath = 'artifacts'
)

$ErrorActionPreference = 'Stop'
Set-Location -Path $PSScriptRoot

$arguments = @('sharptoon.slnx', '-c', 'Release', '--nologo')
if ($NoRestore) { $arguments += '--no-restore' }

dotnet build @arguments
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

if (-not $SkipTests) {
    dotnet test sharptoon.slnx -c Release --nologo --no-build
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

if (-not $SkipPack) {
    dotnet pack src/SharpToon/SharpToon.csproj -c Release --nologo --no-build -o $OutputPath
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

Write-Host 'Release build completed.' -ForegroundColor Green
