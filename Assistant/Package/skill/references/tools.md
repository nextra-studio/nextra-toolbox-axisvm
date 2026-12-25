# Toolbox tools

Made by `nextra-axisvm-toolbox reference` from the program itself; do not edit. Call each with `axt_run {"tool": ..., "args": {...}}`.

## 1. The open model

### find

List lines, nodes, domains, load panels or nodal supports with their numbers and properties, filtered. Can select them in AxisVM.

- `what`: What to list. Values: `lines`, `nodes`, `domains`, `panels`, `supports`. Default: `lines`.
- `ids`: Only these numbers of whatever "what" says. AxisVM lines: numbers [1,2,5], "1-4, 8", "all" or "selected". Default: `all`.
- `type`: Lines: beam, rib, truss, spring, line.
- `section`: A part of the section name, for example IPE300.
- `material`: A part of the material name.
- `direction`: Lines only. Values: `vertical`, `horizontal`, `sloped`.
- `min_length_m`: Lines only.
- `max_length_m`: Lines only.
- `z_m`: Everything that lies wholly at this height.
- `select`: Select what is found in AxisVM, so the person sees it. Default: `false`.
- `limit`: Rows shown. Default: `40`.

Numbers are those AxisVM shows now. After meshing, splitting, merging or a nonlinear analysis they can be others.

All beams with an IPE section:

```json
{"tool": "find", "args": {"section": "IPE"}}
```

Select the columns:

```json
{"tool": "find", "args": {"direction": "vertical", "select": true}}
```

The supports with their nodes:

```json
{"tool": "find", "args": {"what": "supports"}}
```

### status

What is open in AxisVM: file, size, load cases, selection and which results there are.

Look first:

```json
{"tool": "status", "args": {}}
```

## 2. Results

### connection_loads

The loads the members put on a connection: for each force and moment the governing combination, with all six values that act together.

- `lines`: The beams and ribs that meet. AxisVM lines: numbers [1,2,5], "1-4, 8", "all" or "selected". Default: `selected`.
- `nodes`: Only the ends at these nodes; without any, every end of the lines. AxisVM nodes: numbers [1,2,5], "1-4, 8", "all" or "selected". Default: `selected`.
- `combinations`: Only these combinations by name. Leave out for all.
- `axes`: global: X, Y, Z. local: each member's own axes. Values: `global`, `local`. Default: `global`.
- `turn_z_deg`: Global axes turned by this angle about Z (then axes is not used).
- `turn_x_deg`: Then about the new x.
- `analysis`: Which results. Values: `linear`, `nonlinear`. Default: `linear`.
- `show`: governing: per member end and component. overall: over all ends. all: every combination. Values: `governing`, `overall`, `all`. Default: `overall`.
- `limit`: Rows shown. Default: `60`.
- `csv`: Write every combination of every end to this new .csv file.

The values are what the member does to the node: for a beam hanging on a column Fz is negative.
It searches load combinations, not load cases; the model needs combinations and results.

What governs at node 12 for the lines that meet there:

```json
{"tool": "connection_loads", "args": {"lines": [3, 7, 9], "nodes": [12]}}
```

Every end, in the members' own axes:

```json
{"tool": "connection_loads", "args": {"lines": "3-5", "axes": "local", "show": "governing"}}
```

### results

Read results: displacements, member forces and stresses, reactions of supports, hinges, springs and links, surface forces, stresses and strains; largest and smallest values with where and which case, or the whole table.

- `kind`: The sort of result. Leave out to see the sorts, their components and the cases. Values: `displacements`, `line_displacements`, `line_forces`, `line_stresses`, `nodal_reactions`, `line_reactions`, `surface_reactions`, `edge_hinges`, `springs`, `gaps`, `links`, `surface_forces`, `surface_stresses`, `surface_strains`.
- `case`: Load case or combination by name; "envelope": all cases of that analysis, each value with the case it comes from. Default: `envelope`.
- `analysis`: Which analysis. Values: `linear`, `nonlinear`. Default: `linear, or nonlinear when that is all there is`.
- `component`: One component, for example My. Leave out for all.
- `ids`: Only these numbers: lines for members, domains for surfaces, nodes for displacements, supports by their node, or "selected". Default: `all`.
- `show`: extremes: largest and smallest of each component. table: every value. Values: `extremes`, `table`. Default: `extremes`.
- `limit`: Rows of the table. Default: `40`.
- `csv`: Write the whole table to this new .csv file.
- `file`: Read this .axresults.json (from results_to_rhino) and not AxisVM.

Units: kN, kNm, mm, mrad, N/mm². A reaction is the force on the support: under a load down Rz is negative.
Member forces are in the member's own axes, along local x. AxisVM's sign of My: a beam on two supports under a load down has a negative My in its middle, a cantilever a positive one at its support. Say which side is in tension, not only the sign.
The envelope is taken from the single cases listed, with permanent and variable cases side by side; for design use the combinations.
Strains are calculated from the stresses (linear, isotropic).

What is there:

```json
{"tool": "results", "args": {}}
```

Largest moments of all cases:

```json
{"tool": "results", "args": {"kind": "line_forces", "component": "My"}}
```

Reactions of one combination:

```json
{"tool": "results", "args": {"kind": "nodal_reactions", "case": "ULS 1", "show": "table"}}
```

Forces along line 3:

```json
{"tool": "results", "args": {"kind": "line_forces", "case": "ULS 1", "ids": [3], "show": "table"}}
```

### results_to_rhino (writes)

Write the results to a file that Rhino (command AxResults) and Grasshopper (component Results) read for their own objects.

- `path` (needed): The link file or Rhino file the model came from, or the .axresults.json itself. The file is written beside it.
- `kinds`: Only these kinds (see results). Leave out for all.
- `cases`: Only these cases and combinations. Leave out for all.

An older results file of the same model is replaced.

Everything, beside the link file:

```json
{"tool": "results_to_rhino", "args": {"path": "C:\\Projects\\Hall.axlink.json"}}
```

### timber_sls

Check timber beams in the serviceability state: deflection with creep against limits, and floor vibration, to Eurocode 5.

- `floor`: Beams of floors. AxisVM lines: numbers [1,2,5], "1-4, 8", "all" or "selected". Default: `selected`.
- `roof`: Beams of roofs; they have their own limits. Default: `none`.
- `floor_limits`: Limits for the floor beams; left out: as set in the window. Values: `NL NA / Harff, floor: w_eind ≤ l/250, w_bij ≤ 3/1000·l`, `NL NA / Harff, floor with brittle partitions: w_eind ≤ l/250, w_bij ≤ l/500`, `NL NA / Harff, roof used by people: w_eind ≤ l/250, w_bij ≤ 3/1000·l`, `NL NA / Harff, other roof: w_eind ≤ l/250, w_bij ≤ l/250`, `NL NA, beams supporting walls: w_bij ≤ 15 mm (+ floor rows)`, `NL NA, appearance: w_max ≤ l/250 (+ floor rows)`, `EC5 Table 7.2, lenient: w_inst l/300, w_net,fin l/250, w_fin l/150`, `EC5 Table 7.2, strict: w_inst l/500, w_net,fin l/350, w_fin l/300`, `AxisVM timber dialog style: u_fin l/250, u_bij l/333`.
- `roof_limits`: Limits for the roof beams; left out: as set in the window. Values: `NL NA / Harff, floor: w_eind ≤ l/250, w_bij ≤ 3/1000·l`, `NL NA / Harff, floor with brittle partitions: w_eind ≤ l/250, w_bij ≤ l/500`, `NL NA / Harff, roof used by people: w_eind ≤ l/250, w_bij ≤ 3/1000·l`, `NL NA / Harff, other roof: w_eind ≤ l/250, w_bij ≤ l/250`, `NL NA, beams supporting walls: w_bij ≤ 15 mm (+ floor rows)`, `NL NA, appearance: w_max ≤ l/250 (+ floor rows)`, `EC5 Table 7.2, lenient: w_inst l/300, w_net,fin l/250, w_fin l/150`, `EC5 Table 7.2, strict: w_inst l/500, w_net,fin l/350, w_fin l/300`, `AxisVM timber dialog style: u_fin l/250, u_bij l/333`.
- `kdef`: One value for all; left out: from the timber member or EN 1995-1-1 Table 3.2.
- `service_class`: Used when the member has none.
- `precamber_mm`: Of all floor and roof beams.
- `loads`: load_groups: combinations made from the load groups and the roles below. sls_combinations: the SLS combinations of the model. Left out: as set in the window. Values: `load_groups`, `sls_combinations`.
- `permanent`: Load cases that are permanent; needed for cases without a load group.
- `variable`: Load cases that are variable; needed for cases without a load group.
- `psi`: psi0, psi1, psi2 of the cases named in variable, such as [0.7, 0.5, 0.3]. Needed with variable: ask the person for the category, do not guess.
- `vibration`: Floor vibration. Values: `off`, `2004`, `2025`.
- `floor_width_m`: Vibration: width of the floor field.
- `spacing_m`: Vibration: distance between the beams.
- `permanent_kN_m2`: Vibration: permanent load of the floor.
- `limit`: Beams shown, the worst first. Default: `30`.

It starts from what the person set in the Timber SLS window for this model and does not change those settings; the answer says what was used.
It reads the linear results per load case and adds creep itself.

Floor beams 3 to 8:

```json
{"tool": "timber_sls", "args": {"floor": "3-8"}}
```

With vibration for joists 0.6 m apart:

```json
{"tool": "timber_sls", "args": {"floor": "3-8", "vibration": "2004", "floor_width_m": 5, "spacing_m": 0.6, "permanent_kN_m2": 1.2}}
```

## 3. Change the model

### end_pins (writes)

Give beams and ribs hinges or rotational springs at their ends; lines in one direction count as one beam, so only its real ends are released.

- `lines`: AxisVM lines: numbers [1,2,5], "1-4, 8", "all" or "selected". Default: `selected`.
- `at`: Which ends of each chain of lines. Values: `both`, `start`, `end`. Default: `both`.
- `stiffness_kNm_rad`: Rotational spring. 0: a full hinge. Default: `1`.
- `about`: Which bending is released. y: only about local y, the strong axis of an upright section (vertical load, "hinged about the horizontal axis"). z: only about local z. Values: `both`, `y`, `z`. Default: `both`.
- `torsion`: Release torsion as well, at one end only so that the beam cannot spin. Default: `false`.
- `keep_others`: true: leave releases elsewhere in these lines. false: make them rigid first. Default: `false`.
- `turn_lines`: Let all lines of a chain point the same way. Default: `true`.
- `continue_into_unselected`: true: an end that goes on straight into a line that was not given is no end. Default: `false`.
- `angle_deg`: Lines that bend less than this are one beam. Default: `15`.
- `dry_run`: true: only say what would happen; the model stays as it is. Default: `false`.

The default is a small spring of 1 kNm/rad, which behaves as a hinge and keeps the analysis stable.

Full hinges at both ends of beams 1 to 4:

```json
{"tool": "end_pins", "args": {"lines": "1-4", "stiffness_kNm_rad": 0}}
```

Which ends would be released:

```json
{"tool": "end_pins", "args": {"lines": "selected", "dry_run": true}}
```

### load_panels (writes)

Turn load panels into domains (slabs) or domains into load panels, split load panels along lines, or merge panels that touch. Loads move along.

- `operation` (needed): What to do. Values: `panels_to_domains`, `domains_to_panels`, `split`, `merge`.
- `panels`: For all but domains_to_panels. AxisVM panels: numbers [1,2,5], "1-4, 8", "all" or "selected". Default: `selected`.
- `domains`: For domains_to_panels. AxisVM domains: numbers [1,2,5], "1-4, 8", "all" or "selected". Default: `selected`.
- `lines`: For split: the lines that cut from edge to edge. Default: `selected`.
- `keep_original`: For the two conversions. Default: `false`.
- `dry_run`: true: only check what would be used. Default: `false`.

A new domain is a shell of 200 mm in the first concrete of the model (else the first material); set the real thickness afterwards.
Panel and domain numbers change. Ask for them again with find.

A slab from load panel 3:

```json
{"tool": "load_panels", "args": {"operation": "panels_to_domains", "panels": [3]}}
```

Cut panel 1 along lines 12 and 13:

```json
{"tool": "load_panels", "args": {"operation": "split", "panels": [1], "lines": [12, 13]}}
```

One panel out of 1, 2 and 3:

```json
{"tool": "load_panels", "args": {"operation": "merge", "panels": "1-3"}}
```

### one_way_panels (writes)

Make load panels that span one way: from load panels that exist (their loads move along), or in bays between beams.

- `panels`: Load panels to convert: numbers, "all" or "selected".
- `lines`: Or: the lines around the bays; lines that touch are one bay.
- `span`: Direction. direction_1 follows the first side, direction_2 the other. Values: `short`, `long`, `direction_1`, `direction_2`. Default: `short`.
- `edge_strip_mm`: Also give the beams along the span this strip of load. 0: none. Default: `0`.
- `angle_deg`: Sides that bend less than this are one side. Default: `5`.
- `dry_run`: true: only say what would happen; the model stays as it is. Default: `false`.

Give panels or lines, not both; with neither it takes what is selected in AxisVM.
Panel numbers change: the old panels are gone. Ask for them again with find.

Convert the load panels 1 and 2, across the short span:

```json
{"tool": "one_way_panels", "args": {"panels": [1, 2]}}
```

Fill the bay between four beams:

```json
{"tool": "one_way_panels", "args": {"lines": [3, 4, 8, 9], "span": "long", "dry_run": true}}
```

### section_size (writes)

Give rectangular beams, ribs and trusses another width or depth; releases, eccentricity and timber data stay.

- `lines`: AxisVM lines: numbers [1,2,5], "1-4, 8", "all" or "selected". Default: `selected`.
- `width_mm`: New width; leave out to keep it.
- `depth_mm`: New depth; leave out to keep it.
- `dry_run`: true: only say what would happen; the model stays as it is. Default: `false`.

Only rectangular sections; a rolled section (IPE, HEA) is left as it is and named in the notes.

Make beams 1 to 4 300 mm deep:

```json
{"tool": "section_size", "args": {"lines": "1-4", "depth_mm": 300}}
```

What would happen to the selected beams:

```json
{"tool": "section_size", "args": {"width_mm": 120, "depth_mm": 360, "dry_run": true}}
```

### undo (writes)

Take back the last change in AxisVM, the same as Ctrl+Z there.

One call is one step, also when the last step was made by the person. Files that were written stay.

Take the last change back:

```json
{"tool": "undo", "args": {}}
```

## 4. Between models

### reaction_transfer (writes)

Take the reactions of nodal supports to another model as point loads, for example from a building to its foundation; each load case stays its own.

- `target` (needed): The other model, a whole path ending in .axs.
- `supports`: AxisVM supports: numbers [1,2,5], "1-4, 8", "all" or "selected". Default: `selected`.
- `mode`: new: a copy of this model with only what is selected, and the loads. existing: add the loads to a model that is there, at the same coordinates. Values: `new`, `existing`. Default: `new`.
- `results`: Which results. Values: `linear`, `nonlinear`. Default: `linear`.
- `keep_supports`: new only: take the supports along as well. Default: `false`.
- `tolerance_mm`: existing only: a node this near is the same place. Default: `10`.
- `replace_file`: new only: replace a file that exists. Default: `false`.
- `dry_run`: true: only list the reactions. Default: `false`.

This model is saved first, and AxisVM has the OTHER model open afterwards. undo does not bring this one back: open its file again.
mode existing writes a backup with the date in its name next to the target.
supports as numbers changes the selection in AxisVM to these supports.

See the reactions first:

```json
{"tool": "reaction_transfer", "args": {"target": "C:\\Projects\\Foundation.axs", "supports": "all", "dry_run": true}}
```

Add them to a model that exists:

```json
{"tool": "reaction_transfer", "args": {"target": "C:\\Projects\\Foundation.axs", "supports": "all", "mode": "existing"}}
```

### rhino_catalog (writes)

Write AxisVM's catalogue of materials and sections to files, so Rhino can offer them by name.

- `folder`: Where; left out: the folder Rhino looks in.

Where Rhino finds it:

```json
{"tool": "rhino_catalog", "args": {}}
```

### rhino_load (writes)

Load a model from Rhino or Grasshopper (a .axlink.json or an AxExport .json) into AxisVM, or update what an earlier load of it built.

- `file` (needed): The file Rhino (AxLink, AxExport) or Grasshopper (Send) wrote.
- `how`: changes: rebuild only what changed since the last load. replace: rebuild all that came from this file. add: a second copy beside it. Values: `changes`, `replace`, `add`. Default: `changes`.
- `units`: Length unit of the file; left out: what the file says. Values: `mm`, `m`, `cm`, `in`, `ft`.
- `merge_mm`: Points nearer than this are one node. Default: `1`.
- `dry_run`: true: only say what would happen; the model stays as it is. Default: `false`.

What was drawn in AxisVM itself stays. One undo takes the whole load back.
Changes made in AxisVM to objects from Rhino are lost for those that Rhino changed too: use rhino_send first.
Run the mesh and the analysis again afterwards.

What would change:

```json
{"tool": "rhino_load", "args": {"file": "C:\\Projects\\Hall.axlink.json", "dry_run": true}}
```

Load or update:

```json
{"tool": "rhino_load", "args": {"file": "C:\\Projects\\Hall.axlink.json"}}
```

### rhino_send (writes)

Write what was changed in AxisVM into the link file, so Rhino can take it over (AxLink, Load from AxisVM). For results use results_to_rhino.

- `file` (needed): The .axlink.json this model was loaded from; a new name starts a new link.
- `although_rhino_is_newer`: Send even when Rhino has sent a model that was not loaded here yet. Default: `false`.

Send the changes:

```json
{"tool": "rhino_send", "args": {"file": "C:\\Projects\\Hall.axlink.json"}}
```
