# The scripts for assistants in Rhino (Assistant\Package\scripts\axisvm_rhino.py on AxisBridge.Api.AxApi), live: tag and send a small
# hall, load and calculate it in AxisVM with the assistant tools, read the results back by Rhino object. Starts its own Rhino (twice)
# and its own AxisVM, installs nothing, and never touches open ones.
# Usage: scripts\Check-RhinoApi.ps1 [-OutputDir D:\out] [-AxisVMDir 'C:\AXISVM 27'] [-Only send|axisvm|results] [-Iron]     -Iron: IronPython instead of Python 3
[CmdletBinding()]
param([string]$OutputDir = (Join-Path ([IO.Path]::GetTempPath()) 'nextra-api'), [string]$AxisVMDir = 'C:\AXISVM X8', [ValidateSet('', 'send', 'axisvm', 'results')][string]$Only = '', [switch]$Iron)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent; $out = (New-Item -ItemType Directory -Force $OutputDir).FullName; $failed = 0
$bin = (New-Item -ItemType Directory -Force (Join-Path $out ('bin-' + [guid]::NewGuid().ToString('N').Substring(0, 6)))).FullName

function Invoke-InRhino([string]$phase) {
    $done = Join-Path $out 'rhino.done'; if (Test-Path $done) { Remove-Item $done }
    @"
#! python 3
import sys, io
try:
    import clr, System, Rhino
    System.Reflection.Assembly.LoadFrom(r'$bin\Newtonsoft.Json.dll'); System.Reflection.Assembly.LoadFrom(r'$bin\AxisBridgeChecks.dll')
    sys.path.insert(0, r'$repo\Rhino\Checks'); sys.dont_write_bytecode = True
    import api_checks
    # when Rhino is idle, so not inside the command that runs this script: Undo works only then
    steps = api_checks.main(r'$repo\Assistant\Package\scripts\axisvm_rhino.py', r'$out', '$phase')
    def idle(sender, e):
        try: next(steps)
        except StopIteration: Rhino.RhinoApp.Idle -= sys.nextra_idle
    sys.nextra_idle = System.EventHandler(idle); Rhino.RhinoApp.Idle += sys.nextra_idle
except Exception as e:
    with io.open(r'$done', 'w', encoding='utf-8') as f: f.write(u'error: %r' % (e,))
"@ | Out-File "$bin\run.py" -Encoding ascii
    $go = if ($Iron) { "-_RunPythonScript ($bin\run.py)" } else { "-_ScriptEditor _Run $bin\run.py" }
    $open = @('/nosplash', '/notemplate', '/scheme=NextraFilms', "/runscript=`"$go`""); if ($phase -eq 'results') { $open += "`"$out\Hall.3dm`"" }
    $p = Start-Process 'C:\Program Files\Rhino 8\System\Rhino.exe' -PassThru -ArgumentList $open
    try {
        $end = (Get-Date).AddSeconds(150)
        while (-not (Test-Path $done) -and -not $p.HasExited -and (Get-Date) -lt $end) { Start-Sleep -Milliseconds 300 }
        Start-Sleep -Milliseconds 300; $r = if (Test-Path $done) { Get-Content $done -Raw } else { 'Rhino did not finish.' }
    } finally { if (-not $p.HasExited) { Stop-Process -Id $p.Id -Force } }
    Write-Host "== Rhino, $phase"; $log = Join-Path $out "api-$phase.log"; if (Test-Path $log) { Get-Content $log -Encoding UTF8 | Out-Host }
    if ("$r".Trim() -ne '0') { Write-Host $r; return 1 }; return 0
}

if ($Only -ne 'axisvm') {
    dotnet build (Join-Path $repo 'Rhino\AxisBridge\AxisBridge.csproj') -c Release -v:q -nologo "-p:OutputPath=$bin\build\" -p:AssemblyName=AxisBridgeChecks | Where-Object { $_ -match 'error' } | Out-Host
    if ($LASTEXITCODE) { throw 'The plug-in did not build.' }
    Copy-Item "$bin\build\AxisBridgeChecks.rhp" "$bin\AxisBridgeChecks.dll"; Copy-Item "$bin\build\Newtonsoft.Json.dll" $bin
}
if ($Only -in '', 'send') { $failed += Invoke-InRhino 'send' }
if ($Only -in '', 'axisvm') { & (Join-Path $PSScriptRoot 'Check-Assistant.ps1') -Circle (Join-Path $out 'Hall.axlink.json') -OutputDir $out -AxisVMDir $AxisVMDir; $failed += $LASTEXITCODE }
if ($Only -in '', 'results') { $failed += Invoke-InRhino 'results' }
if ($failed) { Write-Host 'Checks of the Rhino scripts failed.'; exit 1 }
Write-Host 'All checks of the Rhino scripts passed.'
