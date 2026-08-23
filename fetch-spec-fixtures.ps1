#!/usr/bin/env pwsh
<#
.SYNOPSIS
    Downloads the official toon-format/spec fixture suite into tests/SharpToon.Tests/SpecFixtures.
.DESCRIPTION
    The fixtures are vendored so the test run stays offline and deterministic. Re-run this script to pick up
    a newer spec revision, then run ./run-tests.ps1.
#>
[CmdletBinding()]
param(
    [string]$Ref = 'main'
)

$ErrorActionPreference = 'Stop'
Set-Location -Path $PSScriptRoot

$root = Join-Path $PSScriptRoot 'tests/SharpToon.Tests/SpecFixtures'
$headers = @{ 'User-Agent' = 'sharptoon-fixture-sync' }

foreach ($kind in @('encode', 'decode')) {
    $target = Join-Path $root $kind
    New-Item -ItemType Directory -Force -Path $target | Out-Null
    Get-ChildItem -Path $target -Filter '*.json' | Remove-Item -Force

    $uri = "https://api.github.com/repos/toon-format/spec/contents/tests/fixtures/$kind`?ref=$Ref"
    $entries = Invoke-RestMethod -Uri $uri -Headers $headers

    foreach ($entry in $entries) {
        if ($entry.type -ne 'file') { continue }
        $destination = Join-Path $target $entry.name
        Invoke-WebRequest -Uri $entry.download_url -OutFile $destination -Headers $headers -UseBasicParsing
        Write-Host "$kind/$($entry.name)"
    }
}

Write-Host "Fixture suite synced from toon-format/spec@$Ref." -ForegroundColor Green
