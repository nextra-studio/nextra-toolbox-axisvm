# Live checks of the Ax* commands in Rhino, with the pictures for the how-to films (Rhino\Checks\Films).
# Starts its own Rhino with its own settings scheme and closes it again; a Rhino that is already open is never touched, and no
# plug-in is registered (the commands run from a separately named build of the source).
# Usage: scripts\Capture-RhinoFilms.ps1 -OutputDir D:\films\raw [-Scenes rhino-line,rhino-export]
[CmdletBinding()]
param([Parameter(Mandatory)][string]$OutputDir, [string[]]$Scenes = @(), [int]$TimeoutSeconds = 240)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$temp = Join-Path ([IO.Path]::GetTempPath()) ('nextra-rhinofilms-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $temp | Out-Null
dotnet build (Join-Path $repo 'Rhino\AxisBridge\AxisBridge.csproj') -c Release -v:q -nologo -p:AssemblyName=AxisBridgeFilms "-p:OutputPath=$temp\build\" "-p:IntermediateOutputPath=$temp\obj\"
if ($LASTEXITCODE) { throw 'AxisBridge build failed.' }
Copy-Item "$temp\build\AxisBridgeFilms.rhp" "$temp\AxisBridgeFilms.dll"; Copy-Item "$temp\build\Newtonsoft.Json.dll" $temp
$rc = Join-Path $env:USERPROFILE '.nuget\packages\rhinocommon\8.0.23304.9001\lib\net48'
& (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe') /nologo /target:library /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll "/r:$temp\AxisBridgeFilms.dll" "/r:$rc\RhinoCommon.dll" "/out:$temp\RhinoFilms.dll" (Join-Path $repo 'Rhino\Checks\Films\RhinoFilms.cs') (Join-Path $repo 'AxisVM plugin\Checks\Films\ControlMap.cs')
if ($LASTEXITCODE) { throw 'Compilation failed.' }
$out = (New-Item -ItemType Directory -Force $OutputDir).FullName
$done = Join-Path $out 'rhino.done'; if (Test-Path $done) { Remove-Item $done }
@"
import clr, sys, System
sys.path.append(r'$temp')
try:
    for n in ('Newtonsoft.Json', 'AxisBridgeFilms', 'RhinoFilms'): clr.AddReferenceToFileAndPath(r'$temp' + '\\' + n + '.dll')
    import RhinoFilms
    RhinoFilms.Run(r'$out', '$($Scenes -join ',')')
except System.Exception as e: System.IO.File.WriteAllText(r'$done', 'error: ' + str(e))
except Exception as e: System.IO.File.WriteAllText(r'$done', 'error: ' + str(e))
"@ | Out-File "$temp\run.py" -Encoding utf8
$p = Start-Process 'C:\Program Files\Rhino 8\System\Rhino.exe' -PassThru -ArgumentList '/nosplash', '/notemplate', '/scheme=NextraFilms', "/runscript=`"-_RunPythonScript ($temp\run.py)`""
try {
    $end = (Get-Date).AddSeconds($TimeoutSeconds)
    while (-not (Test-Path $done) -and -not $p.HasExited -and (Get-Date) -lt $end) { Start-Sleep -Milliseconds 500 }
    if (-not (Test-Path $done)) { Write-Host 'Rhino did not finish.'; $code = 2 } else { $r = Get-Content $done -Raw; if ($r -eq '0') { $code = 0 } else { Write-Host $r; $code = 1 } }
}
finally { if (-not $p.HasExited) { Stop-Process -Id $p.Id -Force } }
$log = Join-Path $out 'rhino.log'; if (Test-Path $log) { Get-Content $log }
exit $code
