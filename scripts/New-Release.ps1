# Builds everything and assembles the downloadable toolbox ZIP: dist\nextra-axisvm-toolbox.zip
#   AddOns\*.dll   Rhino\*   Assistant\*   Install-AxisVM-X8.bat   Install-AxisVM-2027.bat   Install-Addons.bat   Install-Addons.ps1   tools.json   INSTALL.md   TERMS.md
# Publish it with:  gh release create v<version> dist\nextra-axisvm-toolbox.zip --title "..." --notes "..."
# (keep the asset name unchanged: the README links to releases/latest/download/nextra-axisvm-toolbox.zip)
[CmdletBinding()]
param([string]$Dist)
$ErrorActionPreference = 'Stop'
$repo = Resolve-Path (Join-Path $PSScriptRoot '..')
if (-not $Dist) { $Dist = Join-Path $repo 'dist' }
$tools = Get-Content -LiteralPath (Join-Path $repo 'tools.json') -Raw | ConvertFrom-Json

dotnet build (Join-Path $repo 'AxisVM plugin\AxisVM plugin.slnx') -c Release -t:Rebuild -p:DebugType=none -m:1 | Out-Host
if ($LASTEXITCODE) { throw 'Add-on build failed.' }
dotnet build (Join-Path $repo 'Rhino\AxisBridge\AxisBridge.csproj') -c Release -t:Rebuild -p:DebugType=none | Out-Host
if ($LASTEXITCODE) { throw 'AxisBridge build failed.' }

dotnet build (Join-Path $repo 'Rhino\AxisGrasshopper\AxisGrasshopper.csproj') -c Release -t:Rebuild -p:DebugType=none | Out-Host
if ($LASTEXITCODE) { throw 'Grasshopper plug-in build failed.' }
python (Join-Path $repo 'scripts\Build-Assistant.py') | Out-Host
if ($LASTEXITCODE) { throw 'The assistant part was not packed.' }

$stage = Join-Path $Dist 'nextra-axisvm-toolbox'
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Path "$stage\AddOns", "$stage\Rhino" -Force | Out-Null
$bin = Join-Path $repo 'AxisVM plugin\AxisVM plugin\bin\Release'
foreach ($t in $tools.tools) {
    $dll = Join-Path $bin $t.dll
    if (-not (Test-Path $dll)) { throw "Build output missing: $($t.dll)" }
    Copy-Item $dll "$stage\AddOns"
}
$rb = Join-Path $repo 'Rhino\AxisBridge\bin\Release'
foreach ($f in $tools.rhino.files) { Copy-Item (Join-Path $rb $f) "$stage\Rhino" }
Copy-Item (Join-Path $repo 'Rhino\AxisGrasshopper\Example\Toolbox-example.gh') "$stage\Rhino"
Copy-Item (Join-Path $repo "Rhino\AxisGrasshopper\bin\Release\net48\$($tools.rhino.grasshopper)") "$stage\Rhino"
$assistant = Join-Path $repo 'dist\assistant'
Copy-Item "$assistant\program" "$stage\Assistant" -Recurse
Copy-Item "$assistant\nextra-axisvm-toolbox.mcpb", "$assistant\nextra-axisvm-toolbox-skill.zip" "$stage\Assistant"
Copy-Item (Join-Path $repo 'scripts\Install-Addons.ps1'), (Join-Path $repo 'scripts\Install-Addons.bat'), (Join-Path $repo 'scripts\Install-AxisVM-X8.bat'), (Join-Path $repo 'scripts\Install-AxisVM-2027.bat'), (Join-Path $repo 'tools.json') $stage
Copy-Item (Join-Path $repo 'AxisVM plugin\docs\INSTALLATION.md') (Join-Path $stage 'INSTALL.md')
Copy-Item (Join-Path $repo 'TERMS.md') $stage

$zip = Join-Path $Dist 'nextra-axisvm-toolbox.zip'
if (Test-Path $zip) { Remove-Item $zip }
Compress-Archive -Path "$stage\*" -DestinationPath $zip
Write-Output "Built $zip ($($tools.tools.Count) add-ons, Rhino and Grasshopper plug-ins, assistant part)"
