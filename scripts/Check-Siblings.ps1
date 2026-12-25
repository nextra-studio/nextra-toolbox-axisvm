# The assistant scripts and the skill together with nextra.rhinogh and nextra.axisvm (Assistant\Checks\siblings.py), live. Needs the
# repositories RhinoGh and AxisVM beside this one, and their add-ons in Rhino and in the AxisVM of -AxisVMDir. Starts its own Rhino and AxisVM.
# Usage: scripts\Check-Siblings.ps1 [-OutputDir D:\out] [-AxisVMDir 'C:\AXISVM X8'] [-BenchOnly]     -BenchOnly: only build the test folder
[CmdletBinding()]
param([string]$OutputDir = (Join-Path ([IO.Path]::GetTempPath()) 'nextra-siblings'), [string]$AxisVMDir = 'C:\AXISVM X8', [switch]$BenchOnly)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent; $out = (New-Item -ItemType Directory -Force $OutputDir).FullName; $bench = Join-Path $out 'bench'
New-Item -ItemType Directory -Force "$bench\bin", "$bench\gha" | Out-Null
foreach ($b in @(@('Rhino\AxisBridge\AxisBridge.csproj', 'AxisBridgeChecks', 'AxisBridgeChecks.rhp', 'bin\AxisBridgeChecks.dll'), @('Rhino\AxisGrasshopper\AxisGrasshopper.csproj', '', 'NextraAxisVM.Grasshopper.gha', 'gha\NextraAxisVM.Grasshopper.gha'))) {
    $a = @((Join-Path $repo $b[0]), '-c', 'Release', '-v:q', '-nologo', "-p:OutputPath=$bench\build\"); if ($b[1]) { $a += "-p:AssemblyName=$($b[1])" }   # its own name: an installed plug-in may be loaded as well
    dotnet build @a | Where-Object { $_ -match ' error ' } | Out-Host; if ($LASTEXITCODE) { throw "$($b[0]) did not build." }
    Copy-Item "$bench\build\$($b[2])" "$bench\$($b[3])" -Force; Copy-Item "$bench\build\Newtonsoft.Json.dll" (Split-Path "$bench\$($b[3])") -Force
}
& (Join-Path $PSScriptRoot 'Check-Assistant.ps1') -BuildOnly -OutputDir $out -AxisVMDir $AxisVMDir; if ($LASTEXITCODE) { exit 1 }
if ($BenchOnly) { exit 0 }
$env:AXISVM_DIR = $AxisVMDir; $bin = Join-Path $out 'server'
python (Join-Path $repo 'Assistant\Checks\siblings.py') "$bin\nextra-axisvm-toolbox.exe" "$bin\Stage.exe" $bench $out; exit $LASTEXITCODE
