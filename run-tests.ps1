#!/usr/bin/env pwsh
<#
.SYNOPSIS
    Runs the SharpToon test suite. MSBuild rebuilds only the projects whose inputs changed.
.EXAMPLE
    ./run-tests.ps1
    ./run-tests.ps1 -Configuration Release -Filter 'FullyQualifiedName~Strict'
#>
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Debug',
    [string]$Filter,
    [switch]$Coverage
)

$ErrorActionPreference = 'Stop'
Set-Location -Path $PSScriptRoot

$arguments = @('test', 'sharptoon.slnx', '-c', $Configuration, '--nologo')
if ($Filter) { $arguments += @('--filter', $Filter) }
if ($Coverage) { $arguments += @('--collect', 'XPlat Code Coverage') }

dotnet @arguments
exit $LASTEXITCODE
