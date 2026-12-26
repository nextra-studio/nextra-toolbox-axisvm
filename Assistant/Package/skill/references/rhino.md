# Tag and send Rhino objects

AxisVM is not needed for this. Everything goes through one script of nextra.rhinogh:

`run {lib: "axisvm_rhino", args: {call: "...", ...}}`

It does the same as the windows of the commands AxPoint, AxLine, AxDomain, AxLibrary, AxLink and AxResults, without opening them. The person can open the result in those windows afterwards. (Without nextra.rhinogh the person uses the windows.)

## Copy the line that fits, change the values

| The person says | args |
|---|---|
| the lines on layer Beams are IPE300 beams in S355 | `{"call": "tag", "select": "Beams", "set": {"Type": "Beam", "Section": "IPE300", "Material": "S355"}}` |
| ... hinged at both ends | add to `set`: `"Release": "pin"` |
| ... carry 5 kN/m live load | add: `"loads": [{"case": "Live", "q": [0, 0, -5]}]` |
| timber beams 200 x 400 in GL24h | `"set": {"Type": "Beam", "Section": "200x400", "Material": "GL24h"}` |
| the columns are HEA200 | same as a beam: `"Type": "Beam"`; there is no type Column |
| the points on layer Feet are hinged / fixed supports | `{"call": "tag", "select": "Feet", "set": {"Support": "pinned"}}` / `"fixed"` |
| the surface on layer Floor is a 200 mm slab C30/37, 1.5 dead and 3 kN/m2 live | `{"call": "tag", "select": "Floor", "set": {"Type": "Shell", "Material": "C30/37", "Thickness": 200}, "loads": [{"case": "Dead", "q": [0, 0, -1.5]}, {"case": "Live", "q": [0, 0, -3]}]}` |
| a roof that only spreads its load one way | `"set": {"Type": "OneWayLoadPanel"}`, with `loads`; no material or thickness |
| the combination 1.35 dead + 1.5 live | `{"call": "library", "combinations": [{"name": "ULS 1", "type": "ULS", "terms": {"Dead": 1.35, "Live": 1.5}}]}` |
| is it all right? | `{"call": "check"}` |
| send it to AxisVM | `{"call": "check"}`, then `{"call": "send", "file": "C:\\Projects\\Hall.axlink.json"}` |

Order for a whole model: tag members → tag supports → tag surfaces → `library` for combinations → `check` → `send` (only when asked). Read the notes in each answer.

`select` takes a layer, `"selected"`, `"tagged"` or a type (`"Beam"`). `ids` takes Rhino object ids or the handles `r12` of nextra.rhinogh. `{"call": "help", "about": "Beam"}` lists what a type can have, with an example of each value. Do not write `Ax_...` user strings yourself: `tag` checks each value, and one Undo takes it back.

`send` writes the file. Then in AxisVM: `rhino_load {"file": "C:\\Projects\\Hall.axlink.json"}`, or the person opens it with N. Rhino Import.

## Rules

- **Support goes on points, Release on members.** A Support on a curve holds the curve over its whole length, as a wall does. "Hinged at both ends" of a beam is `Release: "pin"`, not a Support.
- Length: coordinates, `Thickness`, `Eccentricity`, `EdgeSpacing` are in the units of the Rhino file (`status`). Sections are in mm. Loads are kN, kNm, kN/m, kN/m2. Down is negative z.
- `300x500` is width x height.
- `loads` replaces the loads the object has. To keep them: `"add_loads": true`.
- A curve becomes a member from its start to its end: the start is x = 0 for releases and partial loads.
- Members connect where their ends or lines meet within the merge distance (1 mm). Ends that only nearly meet stay loose: check the geometry first.
- A single beam with nothing else at its ends, on two `pinned` points, spins about its own axis and the analysis fails; `check` says so. Give one end `"Support": "1E10,1E10,1E10,1E10,0,0"` (beam along X: also holds the turn about X).
- Two members in line pinned to each other, or a member pinned to a pinned support, make a mechanism.
- The self weight is not a load here: add it in AxisVM.
- A load panel (`LoadPanel`, `OneWayLoadPanel`) has no material or thickness; it only spreads its load to the members under it.
- After the person copied objects, run the command `AxUpdateGuid`: a copy keeps the id text of the original.

## Results

After the analysis: `results_to_rhino {"path": "C:\\Projects\\Hall.axlink.json"}` in AxisVM, then

```json
{"call": "results"}
{"call": "results", "kind": "line_forces", "value": "My", "select": "Beam"}
{"call": "results", "kind": "displacements", "value": "eZ", "case": "Live", "show": true}
```

The first says which kinds and cases the file has. Each row names the Rhino object it belongs to. The file does not follow AxisVM: after a new analysis write it again.

To write results and properties on the objects as attributes (`AxRes_...`, `AxProp_...`):

```json
{"call": "result_attributes", "select": "Beam", "kinds": ["line_forces"]}
```

Left out: `kinds` and `cases` take all; the largest and smallest are written with the case they come from; `"each_case": true` writes a value for each case. `"properties": false` leaves out section, material and stiffness.
