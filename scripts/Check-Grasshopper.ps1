# The full circle, live: Grasshopper builds a model and sends it, AxisVM loads and calculates it, Grasshopper reads the results
# back for its own elements. Starts its own Rhino (twice) and its own AxisVM, installs nothing, and never touches open ones.
# Usage: scripts\Check-Grasshopper.ps1 [-OutputDir D:\out] [-AxisVMDir 'C:\AXISVM 27'] [-Only send|axisvm|results]
[CmdletBinding()]
param([string]$OutputDir = (Join-Path ([IO.Path]::GetTempPath()) 'nextra-gh'), [string]$AxisVMDir = 'C:\AXISVM X8', [ValidateSet('', 'send', 'axisvm', 'results', 'reference', 'example', 'look', 'film')][string]$Only = '')
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$out = (New-Item -ItemType Directory -Force $OutputDir).FullName
$bin = (New-Item -ItemType Directory -Force (Join-Path $out ('bin-' + [guid]::NewGuid().ToString('N').Substring(0, 6)))).FullName
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$failed = 0

function Invoke-Canvas([string]$phase) {
    $done = Join-Path $out 'rhino.done'; if (Test-Path $done) { Remove-Item $done }
    @"
import clr, System
try:
    import Rhino
    Rhino.RhinoApp.GetPlugInObject('Grasshopper')
    for n in ('Newtonsoft.Json', 'NextraAxisVM.Grasshopper', 'GrasshopperChecks'): clr.AddReferenceToFileAndPath(r'$bin' + '\\' + n + '.dll')
    import GrasshopperChecks
    GrasshopperChecks.Run(r'$out', '$phase')
except System.Exception as e: System.IO.File.WriteAllText(r'$done', 'error: ' + str(e))
except Exception as e: System.IO.File.WriteAllText(r'$done', 'error: ' + str(e))
"@ | Out-File "$bin\run.py" -Encoding utf8
    $p = Start-Process 'C:\Program Files\Rhino 8\System\Rhino.exe' -PassThru -ArgumentList '/nosplash', '/notemplate', '/scheme=NextraFilms', "/runscript=`"-_RunPythonScript ($bin\run.py)`""
    try {
        $end = (Get-Date).AddSeconds(400)
        while (-not (Test-Path $done) -and -not $p.HasExited -and (Get-Date) -lt $end) { Start-Sleep -Milliseconds 300 }
        Start-Sleep -Milliseconds 300
        $r = if (Test-Path $done) { Get-Content $done -Raw } else { 'Rhino did not finish.' }
    } finally { if (-not $p.HasExited) { Stop-Process -Id $p.Id -Force } }
    Write-Host "== Grasshopper, $phase"; $log = Join-Path $out "gh-$phase.log"; if (Test-Path $log) { Get-Content $log -Encoding UTF8 | Out-Host }
    if ("$r".Trim() -ne '0') { Write-Host $r; return 1 }; return 0
}

if ($Only -ne 'axisvm') {
    dotnet build (Join-Path $repo 'Rhino\AxisGrasshopper\AxisGrasshopper.csproj') -c Release -v:q -nologo "-p:OutputPath=$bin\build\" | Out-Host
    if ($LASTEXITCODE) { throw 'The components did not build.' }
    Copy-Item "$bin\build\NextraAxisVM.Grasshopper.gha" "$bin\NextraAxisVM.Grasshopper.dll"; Copy-Item "$bin\build\Newtonsoft.Json.dll" $bin
    $nu = Join-Path $env:USERPROFILE '.nuget\packages'; $rc = "$nu\rhinocommon\8.0.23304.9001\lib\net48"; $gh = "$nu\grasshopper\8.0.23304.9001\lib\net48"
    & $csc /nologo /codepage:65001 /target:library /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll "/r:$bin\NextraAxisVM.Grasshopper.dll" "/r:$bin\Newtonsoft.Json.dll" "/r:$rc\RhinoCommon.dll" "/r:$gh\Grasshopper.dll" "/r:$gh\GH_IO.dll" "/out:$bin\GrasshopperChecks.dll" (Join-Path $repo 'Rhino\Checks\GrasshopperChecks.cs') (Join-Path $repo 'Rhino\Checks\Films\GrasshopperFilms.cs') (Join-Path $repo 'AxisVM plugin\Checks\Films\ControlMap.cs')
    if ($LASTEXITCODE) { throw 'Compilation failed.' }
}
if ($Only -eq 'reference') { $failed += Invoke-Canvas 'reference' }   # writes grasshopper.md for the skill (Build-Assistant.ps1)
if ($Only -eq 'look') { $failed += Invoke-Canvas 'look' }   # a picture of every component
if ($Only -eq 'film') { $failed += Invoke-Canvas 'film' }   # the pictures of the films, from the example that -Only example made in the same folder
if ($Only -eq 'example') {
    # the example that comes with the toolbox: send it, calculate it, then draw it with the results on the canvas
    Get-ChildItem $out -Filter 'Toolbox-example.ax*' | Remove-Item
    $failed += Invoke-Canvas 'example'
    & (Join-Path $PSScriptRoot 'Check-Assistant.ps1') -Circle (Join-Path $out 'Toolbox-example.axlink.json') -CircleOf example -OutputDir $out -AxisVMDir $AxisVMDir; $failed += $LASTEXITCODE
    $failed += Invoke-Canvas 'example'
}
if ($Only -in '', 'send') { $failed += Invoke-Canvas 'send' }
if ($Only -in '', 'axisvm') {
    $interop = Join-Path $repo 'AxisVM plugin\lib\Interop.AxisVM.FW4.dll'; Copy-Item $interop $bin
    $core = Join-Path $repo 'AxisVM plugin\AxisVM plugin'
    $sources = @('Core\AxisModelBuilder.cs', 'Core\AxisModelBuilder.Elements.cs', 'Core\AxisModelBuilder.Surfaces.cs', 'Core\AxisModelBuilder.Loads.cs',
        'Core\AxisModelBuilder.Helpers.cs', 'Core\AxisModelBuilder.Link.cs', 'Core\AxisModelBuilder.Diff.cs', 'Core\LinkSignature.cs', 'Core\LinkLoader.cs', 'Core\LinkExtras.cs','Core\LinkFile.cs', 'Core\LinkState.cs', 'Core\ModelTable.cs', 'Core\LinkLibrary.cs', 'Core\LinkLoads.cs', 'Core\RhinoLinkSender.cs', 'Core\SpringParamResolver.cs', 'Core\AttributeParser.cs', 'Core\CatalogResolver.cs',
        'Core\CatalogExport.cs', 'Core\Json.cs', 'Core\RhinoModelDto.cs', 'Core\AxisVMHelper.cs', 'Functions\OneWayPanelBuilder.cs',
        'Functions\EdgeChainBuilder.cs') | ForEach-Object { Join-Path $core $_ }
    $sources += @('Core\ModelResults.cs', 'Core\ResultLevels.cs', 'Core\LiveResults.cs', 'Core\PropertyReader.cs') | ForEach-Object { Join-Path $core $_ }
    $sources += @('ResultData.cs', 'ModelProperties.cs', 'ResultFile.cs') | ForEach-Object { Join-Path $repo "Shared\Results\$_" }
    $sources += @('GrasshopperRoundTrip.cs', 'AxisVmDialogGuard.cs') | ForEach-Object { Join-Path $repo "AxisVM plugin\Checks\$_" }
    & $csc /nologo /codepage:65001 /target:exe /platform:x64 /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll "/r:$bin\Interop.AxisVM.FW4.dll" "/out:$bin\GrasshopperRoundTrip.exe" @sources
    if ($LASTEXITCODE) { throw 'Compilation failed.' }
    Write-Host '== AxisVM'; $env:AXISVM_DIR = $AxisVMDir
    & "$bin\GrasshopperRoundTrip.exe" (Join-Path $out 'Canvas.axlink.json') | Out-Host; $failed += $LASTEXITCODE
}
if ($Only -in '', 'results') { $failed += Invoke-Canvas 'results' }
if ($failed) { Write-Host 'Grasshopper checks failed.'; exit 1 }
Write-Host 'All Grasshopper checks passed.'
