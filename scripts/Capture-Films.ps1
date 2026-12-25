# Live checks of every AxisVM add-on, with the pictures for the how-to films (AxisVM plugin\Checks\Films).
# Starts its own AxisVM and closes it again; an AxisVM that is already open is never touched. Runs the installed DLLs.
# Usage: scripts\Capture-Films.ps1 -OutputDir D:\films\raw [-Scenes end-pins,section-modifier] [-AxisVMDir 'C:\AXISVM 27']
[CmdletBinding()]
param([Parameter(Mandatory)][string]$OutputDir, [string[]]$Scenes = @(), [string]$AxisVMDir = 'C:\AXISVM X8', [string]$AddOnsDir, [switch]$CompileOnly)
$ErrorActionPreference = 'Stop'
$Scenes = @($Scenes -split ',' | Where-Object { $_ })   # -File hands over a list as one text
$repo = Split-Path $PSScriptRoot -Parent
$checks = Join-Path $repo 'AxisVM plugin\Checks'
$interop = Join-Path $repo 'AxisVM plugin\lib\Interop.AxisVM.FW4.dll'
$temp = Join-Path ([IO.Path]::GetTempPath()) ('nextra-films-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $temp | Out-Null
Copy-Item $interop $temp   # a few interop types (struct arrays) cannot be embedded
$exe = Join-Path $temp 'Films.exe'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$sources = @(Get-ChildItem (Join-Path $checks 'Films') -Filter *.cs | ForEach-Object FullName) + (Join-Path $checks 'AxisVmDialogGuard.cs')
& $csc /nologo /target:exe /platform:x64 /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll /r:Microsoft.CSharp.dll "/r:$temp\Interop.AxisVM.FW4.dll" "/out:$exe" @sources
if ($LASTEXITCODE) { throw 'Compilation failed.' }
if ($CompileOnly) { 'compiled'; exit 0 }
if ($AddOnsDir) { $env:FILMS_ADDONS = $AddOnsDir }   # test a fresh build without installing it
$env:AXISVM_DIR = $AxisVMDir
& $exe $OutputDir @Scenes
exit $LASTEXITCODE
