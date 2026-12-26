# Install the Nextra AxisVM toolbox

Windows | AxisVM X8 or AxisVM 2027 (.NET Framework 4.8) | Rhino 8.6 or newer for the Rhino plug-in. This page is also included in the download ZIP as `INSTALL.md`.

![Three steps: download, install add-ons, install in Rhino](images/install/overview.svg)

## 1. Download

Download **nextra-axisvm-toolbox.zip** from the repository's [Releases](https://github.com/nextra-studio/nextra-toolbox-axisvm/releases/latest) page and extract it. It contains `AddOns\` (the DLLs), `Rhino\` (the Rhino plug-in files), `Install-AxisVM-X8.bat`, `Install-AxisVM-2027.bat`, `Install-Addons.bat`, `Install-Addons.ps1`, `tools.json` and `INSTALL.md`.

![Download nextra-axisvm-toolbox.zip from Releases](images/install/download-release.svg)

## 2. AxisVM add-ons

Close every AxisVM window first, then choose one of three ways, easiest first. All end with the same files in the same folder.

### A. Double-click (easiest)

Open the extracted folder and **double-click the file for your AxisVM version**, then wait for the list of installed DLLs. No PowerShell window or settings change needed.

| Your AxisVM | Double-click | Installs into |
|---|---|---|
| AxisVM X8 | `Install-AxisVM-X8.bat` | `C:\AXISVM X8\AddOns` |
| AxisVM 2027 | `Install-AxisVM-2027.bat` | `C:\AXISVM 27\AddOns` |

The same DLLs serve both versions. Have both installed? Run both files.

![Double-click Install-Addons.bat](images/install/double-click.svg)

- A blue **Windows protected your PC** box may appear for a downloaded file: click **More info**, then **Run anyway**.
- If AxisVM is not in that folder, the script asks for your AddOns folder. You can also drag that folder onto `Install-Addons.bat`.
- If Windows needs administrator rights for the AxisVM folder, the window offers **Try again as administrator**.

### B. PowerShell

In the extracted folder open PowerShell and run:

```powershell
.\Install-Addons.ps1                              # AxisVM X8
.\Install-Addons.ps1 -AddOnsDir 'C:\AXISVM 27\AddOns'   # AxisVM 2027
# Different AxisVM location:
.\Install-Addons.ps1 -AddOnsDir 'D:\AxisVM X8\AddOns'
```

![Install-Addons.ps1 output](images/install/run-script.svg)

It reads the tool list from `tools.json`, verifies that every DLL is present, backs up existing toolbox DLLs to `%LOCALAPPDATA%\NextraToolbox\backups\<timestamp>`, copies the new ones and compares SHA-256 hashes. It does not delete other files or install vendor assemblies. `-WhatIf` previews. If execution policy blocks the script: `powershell -ExecutionPolicy Bypass -File .\Install-Addons.ps1`.

### C. Fallback: copy the DLLs yourself

1. Open the ZIP's `AddOns` folder and the AxisVM `AddOns` folder (normally `C:\AXISVM X8\AddOns`, or `C:\AXISVM 27\AddOns` for AxisVM 2027) side by side.
2. Copy these DLLs into the AxisVM folder, replacing older versions (optionally keep the old ones first):

<!-- gen:dll-list -->
- `RhinoImportAddon.dll`
- `OneWayLoadPanelAddon.dll`
- `LoadPanelToolsAddon.dll`
- `EndPinAssignAddon.dll`
- `ReactionTransferAddon.dll`
- `SectionModifierAddon.dll`
- `ConnectionLoadExtractorAddon.dll`
- `TimberSlsAddon.dll`
- `ResultsAddon.dll`
- `JoistSectionAddon.dll`
- `PanelFastenerAddon.dll`
- `WallBraceAddon.dll`
- `JoistCheckAddon.dll`
- `ConnectionCheckAddon.dll`
- `FloorVibrationAddon.dll`
- `AssistantAddon.dll`
<!-- /gen:dll-list -->

![Copy the DLLs into the AxisVM AddOns folder](images/install/manual-copy.svg)

3. If the copy is denied, use an Explorer window run as administrator.
4. If a tool does not load, right-click the DLL, choose **Properties**, tick **Unblock**, and restart AxisVM.

![Unblock a downloaded file](images/install/unblock.svg)

### Check

Start AxisVM. Each tool appears in the add-ons menu with its own icon. Select objects in AxisVM before opening a tool; see the [illustrated guide](user-guide/README.md).

![The tools in the AxisVM add-ons menu](images/install/axisvm-tools.svg)

## 3. Rhino plug-in: Nextra-AxisRhinoImport

### A. Package Manager (recommended)

In Rhino run `PackageManager`, search **Nextra-AxisRhinoImport**, click Install, restart Rhino.

![Rhino Package Manager](images/install/rhino-package-manager.svg)

Command line: `yak install Nextra-AxisRhinoImport` (`yak.exe` is in `C:\Program Files\Rhino 8\System`).

### B. Fallback: install the file yourself

Keep `AxisBridge.rhp` and `Newtonsoft.Json.dll` (the ZIP's `Rhino` folder) together. Unblock them if needed, then in Rhino choose Tools > Options > Plug-ins > Install..., select `AxisBridge.rhp` and restart Rhino. Dragging the `.rhp` onto the Rhino window also works.

![Install AxisBridge.rhp manually](images/install/rhino-manual.svg)

Type `Ax` in the command line to see `AxPoint`, `AxLine`, `AxDomain`, `AxLibrary`, `AxVisualize`, `AxClear`, `AxUpdateGuid`, `AxLayerTidyUp` and `AxExport`. How to use them: [Rhino commands guide](user-guide/rhino-commands.md).

## 4. Grasshopper and assistants (optional)

- **Grasshopper:** the Package Manager installs the components (tab Nextra.AxisVM) with the plug-in. By hand: drag `NextraAxisVM.Grasshopper.gha` from the ZIP's `Rhino` folder onto the canvas. [Guide](user-guide/grasshopper.md)
- **Claude, ChatGPT and other assistants:** the installer of step 2 puts the server program in `%LOCALAPPDATA%\NextraToolbox\assistant`, and gives nextra.axisvm and nextra.rhinogh its scripts when you have those. Connect your assistant as in the [guide](user-guide/assistant.md).

## Update and roll back

- **Update:** repeat steps 2 and 3 with the newer ZIP. New functions and support for new AI models come only with a new version: the toolbox does not update itself. Look at the [tool page](https://nextra.studio/tools/axisvm-toolbox) for the latest version and its date.
- **Roll back AxisVM:** close AxisVM, copy the DLLs from the backup folder to `AddOns`, restart. A DLL loaded by a running process cannot be replaced reliably.
- **Roll back Rhino:** `PackageManager` > Installed > Uninstall, or `yak uninstall Nextra-AxisRhinoImport`.

## Build from source

Install the .NET 10 SDK (or a Visual Studio/MSBuild supporting `.slnx`) and the .NET Framework 4.8 targeting pack. The projects read the two AxisVM assemblies from your AxisVM folder.

```powershell
dotnet build 'AxisVM plugin\AxisVM plugin.slnx' -c Release -m:1
.\scripts\Install-Addons.ps1
# Different AxisVM installation:
dotnet build 'AxisVM plugin\AxisVM plugin.slnx' -c Release -m:1 '/p:AxisVMDir=D:\AxisVM X8'
.\scripts\Install-Addons.ps1 -AddOnsDir 'D:\AxisVM X8\AddOns'
```

Output: `AxisVM plugin\AxisVM plugin\bin\Release\`. To produce the download ZIP run `.\scripts\New-Release.ps1`; see [ADDING-A-TOOL.md](ADDING-A-TOOL.md).

## Troubleshooting

| Problem | Check |
|---|---|
| Build cannot find AxisVM references | Set `AxisVMDir` to the folder containing `Interop.AxisVM.FW4.dll` and `AxisVMDotNetAddonPluginInterface_v1.0.FW4.dll`. |
| Copy reports a locked DLL | Close every AxisVM process and retry. |
| Old dialog or icon remains | Confirm the DLL path, replace the DLL, restart AxisVM. |
| A tool is missing | Confirm its DLL is in `AddOns`, Unblock it, restart AxisVM. |
| A menu entry says (WIP) | Deliberate: the tool is new and not yet validated. |
| No `Ax` commands in Rhino | Restart Rhino; check Options > Plug-ins; Package Manager needs Rhino 8.6 or newer. |

[All tools](user-guide/README.md) | [Add a tool](ADDING-A-TOOL.md) | [Development details](HOW-TO-BUILD.md)
