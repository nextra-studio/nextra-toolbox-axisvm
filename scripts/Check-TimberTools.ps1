# Checks of the timber tools against hand calculations (AxisVM plugin\Checks\TimberToolsChecks*.cs).
# Part "math" needs no AxisVM; every other part starts its own AxisVM and closes it again; an open one is never touched.
# Usage: scripts\Check-TimberTools.ps1 [-Part math,joist] [-AxisVMDir 'C:\AXISVM 27'] [-OutputDir D:\out] [-NoBuild]
[CmdletBinding()]
param([string[]]$Part = @('math', 'joist'), [string]$AxisVMDir = 'C:\AXISVM X8', [string]$OutputDir = (Join-Path ([IO.Path]::GetTempPath()) 'nextra-timber'), [switch]$NoBuild)
$ErrorActionPreference = 'Stop'
$checks = Join-Path (Split-Path $PSScriptRoot -Parent) 'AxisVM plugin\Checks'
if (-not $NoBuild) { dotnet build (Join-Path $checks 'TimberToolsChecks.csproj') -c Release -v:q -nologo; if ($LASTEXITCODE) { throw 'Build failed.' } }
$env:AXISVM_DIR = $AxisVMDir; $bad = 0
foreach ($p in ($Part -split ',')) { & (Join-Path $checks 'bin\TimberToolsChecks\TimberToolsChecks.exe') $OutputDir $p; if ($LASTEXITCODE) { $bad++ } }
exit $bad
