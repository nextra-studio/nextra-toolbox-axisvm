# Live checks of the results reader and the results file against hand calculations (AxisVM plugin\Checks\ResultsLiveChecks.cs).
# Starts its own AxisVM and closes it again; an open one is never touched.
# Usage: scripts\Check-Results.ps1 [-AxisVMDir 'C:\AXISVM 27'] [-OutputDir D:\out] [-CompileOnly]
[CmdletBinding()]
param([string]$AxisVMDir = 'C:\AXISVM X8', [string]$OutputDir = (Join-Path ([IO.Path]::GetTempPath()) 'nextra-results'), [switch]$CompileOnly)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$plugin = Join-Path $repo 'AxisVM plugin'
$bin = Join-Path $OutputDir 'bin'
New-Item -Force -ItemType Directory $bin | Out-Null
$interop = Join-Path $plugin 'lib\Interop.AxisVM.FW4.dll'
Copy-Item $interop $bin   # a few interop types (struct arrays) cannot be embedded
$sources = @('Core\ModelResults.cs', 'Core\ResultLevels.cs', 'Core\LiveResults.cs', 'Core\ModelTable.cs', 'Core\PropertyReader.cs', 'Core\LinkState.cs', 'Core\LinkLibrary.cs', 'Core\LinkFile.cs', 'Core\Json.cs') | ForEach-Object { Join-Path $plugin "AxisVM plugin\$_" }
$sources += @('ResultData.cs', 'ModelProperties.cs', 'ResultFile.cs') | ForEach-Object { Join-Path $repo "Shared\Results\$_" }
$sources += @('ResultsLiveChecks.cs', 'AxisVmDialogGuard.cs') | ForEach-Object { Join-Path $plugin "Checks\$_" }
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $csc /nologo /codepage:65001 /target:exe /platform:x64 /r:System.Core.dll "/r:$bin\Interop.AxisVM.FW4.dll" "/out:$bin\ResultsLiveChecks.exe" @sources
if ($LASTEXITCODE) { throw 'Compilation failed.' }
if ($CompileOnly) { 'compiled'; exit 0 }
$env:AXISVM_DIR = $AxisVMDir
& "$bin\ResultsLiveChecks.exe" $OutputDir
exit $LASTEXITCODE
