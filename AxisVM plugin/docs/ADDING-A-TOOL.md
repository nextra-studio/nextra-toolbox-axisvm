# Adding a tool

Everything that lists tools (installer, release ZIP, README, guide index, install pictures) reads [`tools.json`](../../tools.json). Adding a tool is one registry entry plus the code.

## 1. Write the add-on

Follow [HOW-TO-BUILD.md](HOW-TO-BUILD.md) section 3: new `Addons/<Id>Addon.cs`, `Functions/`, `UI/`, a `<Id>Addon.csproj`, and an entry in `AxisVM plugin.slnx`. Start the menu text as `N. <Name>   (WIP)` while the tool is unvalidated; remove `(WIP)` when it is released.

The add-on class needs `static MyToolAddon() { AxisVM_plugin.Core.AxisVMLibrary.UseTheRunningOne(); }` and its project the file `Core\AxisVMLibrary.cs`. Without it the tool works in X8 but fails in AxisVM 2027 as soon as it reads an array of records (forces, reactions, sections): the add-ons are built against the X8 library, and 2027 has its own version. Test in both.

## 2. Add the icon

Add the drawing to `Core/AddonIcons.cs` and the id to the `names` array in `Checks/UiPreview.cs` (`Icons()`), then run `.\scripts\Preview-UI.ps1`. It writes one transparent PNG per tool: `docs/images/<Id>-icon.png`, `docs/images/icons/<Id>.png` (16 px) and `docs/images/icons/<Id>@4x.png` (64 px). There is no combined icon sheet, so nothing else changes.

## 3. Register it

Add an entry to `tools.json`:

```json
{ "id": "MyTool", "menu": "N. My Tool   (WIP)", "title": "My tool", "dll": "MyToolAddon.dll",
  "guide": "my-tool.md", "status": "wip", "summary": "One sentence for the tables." }
```

`status` is `wip` or `released`. Then run:

```powershell
python scripts/Build-Docs.py
```

This rewrites the tool tables and DLL lists, regenerates the install pictures (the AxisVM menu picture gains the new icon), and creates a stub `docs/user-guide/my-tool.md` if it is missing. Fill the stub with steps and a dialog screenshot.

## 4. Give it to assistants

1. Add a class in `Assistant/Tools/` that derives from `Tool`: name, one line, search words, arguments, a tested example, notes, and `Run`. Call the function in `Functions/` that the dialog calls too; do not write the calculation a second time. It is found by itself: the server, its search and help, the skill reference and the add-on all read the class.
2. Add steps to `Assistant/Checks/live.py` (every tool must be called there; a change is compared before and after `undo`) and two or three questions to `searches.json`.
3. Run `.\scripts\Check-Assistant.ps1` (without AxisVM), then with `-Live` (starts its own AxisVM), then `python scripts/Build-Assistant.py`, which writes the reference and packs everything.
4. Let a model try it: add a question to `Assistant/Checks/trial.py` (AxisVM) or `trial_rhino.py` (Rhino and Grasshopper) and run it with `--model sonnet,gpt-6.1-terra`. Correct what goes wrong in this order: the tool (accept it, or answer better), a check, and only then a line in `Package/skill/references/lessons.md`. That file holds mistakes that were really made.

A **skill page** is a file in `Package/skill/references/` with a row in the table of `SKILL.md`. A **script** for nextra.rhinogh or nextra.axisvm goes in `Package/scripts/`, a **workflow** in `Package/workflows/`; each needs the line "installed by Nextra Toolbox for AxisVM", which tells the installer that it may replace it. A function of the **Rhino plug-in** goes in `Rhino/AxisBridge/Api/AxApi.cs`, a **Grasshopper component** in `Rhino/AxisGrasshopper/` (`Check-Grasshopper.ps1 -Only reference` writes its reference).

## 5. Release

```powershell
.\scripts\New-Release.ps1                       # builds dist\nextra-axisvm-toolbox.zip
gh release create v2027.1.15 dist\nextra-axisvm-toolbox.zip --latest --title "Nextra toolbox v2027.1.15" --notes "Adds My Tool"   # the date, as the releases before
```

Keep the asset name `nextra-axisvm-toolbox.zip`: the README links to `releases/latest/download/`. Users then download the ZIP and run `Install-Addons.ps1`, which installs every tool in the bundled `tools.json`.

## 6. Rhino plug-in

If the Rhino side changed, raise `version` in `Rhino/yak/manifest.yml`, run `.\scripts\Build-YakPackage.ps1`, then `yak login` and `yak push` the `.yak` from `Rhino\yak\out`.
