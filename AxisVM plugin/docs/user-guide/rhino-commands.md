# Rhino commands (Nextra-AxisRhinoImport)

The Rhino plug-in adds twelve commands that all start with `Ax`. You tag Rhino geometry with structural attributes, check the result, export a JSON file, and read it into AxisVM with [N. Rhino Import](rhino-import.md). Install the plug-in first: [Installation](../INSTALLATION.md#3-rhino-plug-in-nextra-axisrhinoimport).

![Rhino to AxisVM: classify, check, export, import](../images/rhino/workflow.svg)

AxisVM has a Grasshopper plug-in of its own as well. [When to use which](grasshopper.md#why-this-when-axisvm-has-a-grasshopper-plug-in-of-its-own).

## Using the commands

1. Click Rhino's command line and type `Ax`. Rhino lists all AxisBridge commands. Finish the name and press Enter or Space.
2. For the three attribute commands (`AxPoint`, `AxLine`, `AxDomain`) you can select objects first or after starting the command. Press Enter to open the dialog.
3. Set only what you need and press **Apply**. Fields you do not touch stay as they were.
4. With several objects selected, a field that differs between them shows **‹varies›**. Leave it alone to keep each object's own value; type a value to set it on all of them.

![Typing Ax in the Rhino command line lists the commands](../images/rhino/commandline.svg)

| Command | Select | What it does |
|---|---|---|
| `AxPoint` | points | Nodal support, nodal loads, parts. |
| `AxLine` | curves, or surface / mesh edges | Beam, rib, truss, spring, rigid link, node link, edge hinge or simple line, with material, section, releases and loads. |
| `AxDomain` | surfaces | Shell, plate or membrane domain, load panel or one-way load panel, with thickness and loads. |
| `AxLibrary` | nothing | Document library of materials, sections and load cases, stored in the .3dm file. |
| `AxLink` | nothing (whole file) | Keeps this file and an AxisVM model in step: sends only what changed, and loads changes made in AxisVM. |
| `AxPickup` | one tagged object | Copies its attributes to other objects. |
| `AxResults` | nothing | Shows the results AxisVM sent, linked to the Rhino objects. |
| `AxVisualize` | nothing | Opens the AxVisualize window and draws supports, releases, load arrows and element info in the viewports. Run again or close the window to turn it off. |
| `AxClear` | any objects | Removes all `Ax_*` attributes from the selected objects. |
| `AxUpdateGuid` | nothing (whole file) | Gives copied objects a fresh `Ax_Guid` so duplicates do not share an id. |
| `AxLayerTidyUp` | nothing (whole file) | Moves tagged objects into the layer tree `AxLayer :: Members / Domains / LoadPanels / Nodes :: type :: property`. |
| `AxExport` | optional | Writes the JSON file for AxisVM. |

## The picture beside the settings

AxPoint, AxLine and AxDomain show at the right what the settings mean: the section, the ends that can turn (a ring; amber for a spring), the supports, and the loads of the first load case. For six stiffness values it says which directions are held (green), sprung (amber) or free. It changes while you type, before anything is written. It is a sketch, not to scale.

## AxPoint: nodes

Select points and run `AxPoint`. The **Support** tab sets the nodal support (fixed, pinned and other support types) and part names. The **Loads** tab has one row per nodal load in global directions; add a row per load case. A point that lies on a member is connected to it automatically on import.

![AxPoint support tab](../images/rhino/AxPoint-support.png)

![AxPoint loads tab](../images/rhino/AxPoint-loads.png)

## AxLine: members

Select curves and run `AxLine`. You can also select surface, polysurface or mesh edges: each edge is copied to a new curve on `AxLayer::Members::EdgeHinge`, typed as an edge hinge (the slab itself is not changed). Cancelling the dialog removes those copies again. Choose the **Element type** in the strip under the header; the tabs below change with the type.

- **Member:** material and cross-section (pick from the library with **Library...**, type an AxisVM catalog name such as `S355`, `IPE300`, or a size such as `300x500`), end releases, local z reference and eccentricity.
- **Spring / link** and **Support** appear for the types that use them.
- **Loads:** point and distributed member loads, one row per load, with load case, axis system and position (ratio 0..1 or length).
- **Parts:** semicolon-separated part names.

![AxLine member tab](../images/rhino/AxLine-member.png)

![AxLine loads tab](../images/rhino/AxLine-loads.png)

## AxDomain: surfaces

Select surfaces and run `AxDomain`. Meshes work too: on export each flat region of the mesh becomes one domain (its outline and openings), and AxisVM meshes it again. A curved mesh gives many small domains, so use flat meshes. Choose the **Surface type** (shell, plate, membrane, load panel, one-way load panel). The **Domain** tab sets material, thickness, local x reference and eccentricity. Load panel types add a **Load panel** tab for the span direction and edge strips, with a preview in the viewport. **Loads** holds area loads and point loads.

![AxDomain domain tab](../images/rhino/AxDomain-domain.png)

![AxDomain loads tab](../images/rhino/AxDomain-loads.png)

![AxDomain one-way load panel](../images/rhino/AxDomain-panel.png)

## AxLibrary: materials, sections, load cases

`AxLibrary` opens the document library. Elements refer to these names, so set it up once per file. **Add preset** inserts common materials and sections; **Remove** deletes the selected rows. Names are looked up in the AxisVM catalog when the file is imported.

![AxLibrary sections tab](../images/rhino/AxLibrary-sections.png)

The **Materials** and **Load cases** tabs work the same way.

**From AxisVM catalog...** (Materials and Sections tabs) lists every Eurocode material and every AxisVM cross-section table, grouped as in AxisVM: code > type > kind for materials, shape > table for sections. Search ignores spaces and case (`hea300` finds `HEA 300`). Tick entries and press **Add to library**; only what you add appears in the AxLine / AxDomain dropdowns. Names are kept exactly as AxisVM spells them, and on import each section comes from the table it was picked from, even where another table has a profile with the same name.

The list comes from AxisVM. Once per computer (and again after an AxisVM update), open **Rhino Import** in AxisVM and click **Export the lists**. It writes `AxisVM-materials.csv` and `AxisVM-sections.csv` to `%APPDATA%\AxisBridge` (`C:\Users\<you>\AppData\Roaming\AxisBridge`). Both programs find that folder on their own, whatever the user name or install location.

### Edge hinges

1. Run `AxLine` and select the slab or wall edges (or existing curves). Press Enter.
2. Set **Element type** to edge hinge (already set for picked edges).
3. On the **Spring / link** tab, set **Stiffness**: six values per metre of edge in the edge's local system (x along the edge), `1e10` = rigid, `0` = free. **Presets...** offers a line hinge about the edge only, all rotations free, or a semi-rigid rotation about the edge (then edit the fourth value, in kNm/rad/m).
4. **Hinged domains**: leave blank to release every domain along the edge, or press **Pick...** and select the domains to release. A single face of a polysurface, or a flat region of a mesh, may be picked.

![AxLine edge hinge](../images/rhino/AxLine-hinge-spring-link.png)

## Check, clean up, export

- **`AxVisualize`** opens a small window and draws the model's attributes in the viewports: one label per element (type, section, material), support symbols (sphere = pinned, block = fixed, ball on a plate = roller, orange = custom stiffness), release markers near each member end (red = released, orange = semi-rigid), span arrows on one-way panels, and the load arrows of the load case you pick (one case at a time, arrow length scales with the value). Tick element types under **Elements** (Beam, Plate, Node, ...) to show only those, use the check boxes to choose what is shown and the sliders to size symbols and arrows. Symbols, arrows and text have a fixed size in the model, like real geometry: they get smaller when you zoom out and larger when you zoom in (text too small to read is hidden); line loads are drawn as closed load diagrams. It is display only: nothing is added to the model, nothing can be selected, and nothing is exported. Local loads use a simplified member frame (x along the member, z up). Close the window or run `AxVisualize` again to turn it off. Files with the old text-dot tags (`AxTag` layers) are cleaned up automatically.
- **`AxLayerTidyUp`** sorts tagged objects into tidy layers without changing their attributes: one layer per element type and, under it, one per defining property. Beams, ribs and trusses are split by section and material (`Members::Beam::IPE 300 · S 355`), domains by material and thickness (`Domains::Plate::C30-37 · t=200`), load panels into `LoadPanels::OneWay` / `TwoWay`, line supports (`Simple`) and nodes by support kind (`Nodes::Support · Pinned`, `NodalLoad`). Springs, links and hinges get one layer per type. `/` in names becomes `-`. Layers under `AxLayer` that end up empty (for example from older runs) are removed.
- **`AxUpdateGuid`** is for copied or pasted members. Run it before exporting a model that was built by copying.
- **`AxExport`** first shows two options in the command line: **Scope** (`All` or `OnlySelected`; selected objects are the default when something is selected) and **Untagged** (`Skip` or `Include`, which exports untagged geometry as plain geometry). Press Enter, choose where to save the JSON file, and read the summary: counts of points, members and surfaces, plus any warnings.

Then open **N. Rhino Import** in AxisVM and choose the file; see [Rhino import](rhino-import.md).

## AxLink: keep Rhino and AxisVM in step

![AxLink window](../images/rhino/AxLink.png)

1. Choose the link file. Both programs use the same file.
2. **Send to AxisVM** writes this model into it. In AxisVM, load it in **Rhino Import**.
3. **Load from AxisVM** applies what was changed and sent there. One Undo takes it back.

The drawing at the top shows where you are: a green arrow is done, an amber one says *waiting*, so a send has not been loaded on the other side yet.

Objects inside a block are not sent; AxLink and AxExport name such a block, and you can explode it. A SubD must first become a polysurface (ToNURBS) or a mesh with flat faces.

## Results from AxisVM

1. In AxisVM, open [N. Results](results.md) and press **Send to Rhino**.
2. In Rhino, run `AxResults`. It finds the file next to the link file or the Rhino file, or asks for it. `-AxResults` takes the path on the command line.
3. Tick **Colour the model in Rhino** to draw the moment diagrams, deformed members, slab colours or reactions over the Rhino model. This is display only: nothing is added to the file.
4. **Select in Rhino** selects the objects of the chosen rows; **Only what is selected in Rhino** keeps only the rows of the selected objects.

The link works for elements that came from Rhino. What was drawn in AxisVM is shown too, but has no Rhino object to select. The file holds the results of the moment you sent them: after a new analysis, send them again.

## Results and properties as attributes

`AxResultAttributes` (or **Write on objects** in the window of `AxResults`) writes values from AxisVM on the Rhino objects themselves. Every tool that reads attributes can use them: the Properties panel, Grasshopper, schedules, a CSV export.

| Key | Example | What |
|---|---|---|
| `AxRes_...` | `AxRes_Force_My_max_kNm = 45.2` | a result, with its unit in the name |
| `AxRes_..._from` | `AxRes_Force_My_max_from = ULS 3, x = 2.5 m` | the load case or combination it comes from, and where |
| `AxProp_...` | `AxProp_EIy_kNm2 = 17548` | section, material and stiffness AxisVM has for the member |

- Choose the results, the load cases and combinations, and **the largest and smallest** or **a value for each case**.
- With objects selected, only these get attributes. Undo takes it back; **Remove** in the window clears them.
- `-AxResultAttributes` writes the largest and smallest of everything, and the properties, without asking.
- They are a copy of one moment. Change the model or its results, send again and write again.

## Notes

- **Undo** (`Ctrl+Z`) takes back what AxPoint, AxLine, AxDomain, AxClear and AxUpdateGuid changed on the objects.
- The pictures are rendered offline from the real dialogs with example data (`scripts/Preview-RhinoUI.ps1`). They show no real model.
- Load values entered in these dialogs are in kN-based units (kN, kNm, kN/m).
- Attribute keys (`Ax_Type`, `Ax_Section`, ...) are plain Rhino user strings, so they also survive copy, paste and file exchange.
- Attributes that begin with `AxRes_` and `AxProp_` come from AxisVM. They are never sent back to it.

[All tools](README.md) | [Rhino import](rhino-import.md) | [Installation](../INSTALLATION.md)
