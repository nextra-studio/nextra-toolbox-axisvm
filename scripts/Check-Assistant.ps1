# The assistant server. Offline: protocol, schemas, every example valid, wrong calls answered with the right one. Live (-Live): every
# tool on a scratch model in its own AxisVM, changes and their undo compared. Never touches an open AxisVM.
# Usage: scripts\Check-Assistant.ps1 [-Live] [-Stage] [-OutputDir D:\out] [-AxisVMDir 'C:\AXISVM 27']      -Stage: only start the model, until Enter; -Part timber or model: half of the live steps
[CmdletBinding()]
param([switch]$Live, [switch]$Stage, [switch]$BuildOnly, [ValidateSet('', 'timber', 'model')][string]$Part = '', [string]$Circle, [string[]]$CircleOf = @(), [string]$OutputDir = (Join-Path ([IO.Path]::GetTempPath()) 'nextra-assistant'), [string]$AxisVMDir = 'C:\AXISVM X8')
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent; $out = (New-Item -ItemType Directory -Force $OutputDir).FullName
$bin = (New-Item -ItemType Directory -Force (Join-Path $out $(if ($BuildOnly) { 'server' } else { 'bin-' + [guid]::NewGuid().ToString('N').Substring(0, 6) }))).FullName
dotnet build (Join-Path $repo 'Assistant\NextraToolbox.csproj') -c Release -v:q -nologo "-p:OutputPath=$bin\" | Where-Object { $_ -match 'error' } | Out-Host
if ($LASTEXITCODE) { throw 'The server did not build.' }
$env:AXISVM_DIR = $AxisVMDir
if ($Live -or $Stage -or $Circle -or $BuildOnly) {
    # the same source list as the Grasshopper round trip: the import, the results and the dialog guard
    $core = Join-Path $repo 'AxisVM plugin\AxisVM plugin'; Copy-Item (Join-Path $repo 'AxisVM plugin\lib\Interop.AxisVM.FW4.dll') $bin
    $text = Get-Content (Join-Path $PSScriptRoot 'Check-Grasshopper.ps1') -Raw; $i = $text.IndexOf('$sources = @('); $j = $text.IndexOf('$sources += @(''Core\ModelResults.cs''')
    . ([scriptblock]::Create($text.Substring($i, $j - $i)))
    $sources += Join-Path $repo 'Assistant\Checks\Stage.cs'; $sources += Join-Path $repo 'AxisVM plugin\Checks\AxisVmDialogGuard.cs'
    & (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe') /nologo /nowarn:0649 /codepage:65001 /target:exe /platform:x64 /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll "/r:$bin\Interop.AxisVM.FW4.dll" "/out:$bin\Stage.exe" @sources
    if ($LASTEXITCODE) { throw 'Compilation failed.' }
}
if ($BuildOnly) { exit 0 }   # the server and the stage, in <OutputDir>\server
if ($Stage) { & "$bin\Stage.exe" (Join-Path $repo 'Assistant\Checks\stage.axlink.json') $out; exit $LASTEXITCODE }
if ($Circle) { python (Join-Path $repo 'Assistant\Checks\circle.py') "$bin\nextra-axisvm-toolbox.exe" "$bin\Stage.exe" $Circle $out @CircleOf; exit $LASTEXITCODE }   # used by Check-RhinoApi.ps1
$a = @((Join-Path $repo 'Assistant\Checks\check.py'), "$bin\nextra-axisvm-toolbox.exe", $out); if ($Live) { $a += "$bin\Stage.exe"; if ($Part) { $a += $Part } }
python @a; exit $LASTEXITCODE
