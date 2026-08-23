#!/usr/bin/env pwsh
<#
.SYNOPSIS
    Builds SharpToon in Debug and optionally runs the test suite.
#>
[CmdletBinding()]
param(
    [switch]$NoRestore,
    [switch]$SkipTests
)

$ErrorActionPreference = 'Stop'
Set-Location -Path $PSScriptRoot

$arguments = @('sharptoon.slnx', '-c', 'Debug', '--nologo')
if ($NoRestore) { $arguments += '--no-restore' }

dotnet build @arguments
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

if (-not $SkipTests) {
    dotnet test sharptoon.slnx -c Debug --nologo --no-build
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

Write-Host 'Debug build completed.' -ForegroundColor Green
