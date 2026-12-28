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

### properties

Read the values AxisVM has for sections and materials (A, Iy, E, G, strengths) and the stiffness of members (EA, EI, GA, GIt).

- `lines`: AxisVM lines: numbers [1,2,5], "1-4, 8", "all" or "selected". Default: `selected`.
- `names`: Sections or materials by name, instead of lines. "all": every one of the model.
- `values`: Only these, for example EIy, A, fmk. Leave out for all.
- `file`: Read this .axresults.json (from results_to_rhino) and not AxisVM; then give names, or lines.

Stiffness is without creep; for timber AxisVM divides by 1 + kdef for displacements, and kdef is in the list.
Units stand with every value. It needs no analysis.

Bending stiffness of beams 1 to 4:

```json
{"tool": "properties", "args": {"lines": "1-4", "values": ["EIy", "EIz"]}}
```

Everything about one section:

```json
{"tool": "properties", "args": {"names": ["IPE 300"]}}
```

### status

What is open in AxisVM: file, size, load cases, selection and which results there are.

Look first:

```json
{"tool": "status", "args": {}}
```

## 2. Results

### connection_check

Design check of a timber joint by Eurocode 5, second generation or 2004: screws, bolts, nails, steel plates, hangers, tenons, notches, bearing, splices and hold-downs, with forces of the model or own values.

- `kind` (needed): inclined_screws: beam hung on another one. end_grain: nails or screws straight into the end. hanger, angles, plate_inside: steel. on_top: resting, bearing and notch. tenon. step: strut in a notch, with screws or a bolt that hold it. side_by_side: crossing members. bolts: 2 to 4 members or more of a node on through bolts. plates: members of a node at any angle on flat steel plates, with moment: beam to post, knee, gusset, truss node. butt: two members of a node end to end at an angle (ridge, knee, mitre), pressure in the cut and screws through it. along: two members joined along their length. splice, splice_plates, splice_boards: in line. hold_down: strap on a stud. base: a post on a steel foot. Values: `inclined_screws`, `end_grain`, `hanger`, `angles`, `plate_inside`, `on_top`, `tenon`, `step`, `side_by_side`, `bolts`, `plates`, `butt`, `along`, `splice`, `splice_plates`, `splice_boards`, `hold_down`, `base`.
- `node`: Node of the joint: sizes, materials, angles and forces come from the model. Left out: give sizes and forces yourself.
- `line1`: The member that brings the load, if the choice of the tool is wrong.
- `line2`: The member that receives it.
- `member1`: Without a node: what brings the load. Values: `beam`, `post`. Default: `beam`.
- `member2`: Without a node: what receives it. Values: `beam`, `post`. Default: `beam`.
- `V_kN`: Own shear force, above 0: the first member presses down on the other.
- `N_kN`: Own axial force, above 0: tension.
- `side_kN`: Own force sideways, out of the upright plane through the first member; along: per metre.
- `edition`: Of EN 1995-1-1. 2025 is the second generation. Values: `2025`, `2004`. Default: `2025`.
- `duration`: Of own forces. Values: `permanent`, `long_term`, `medium_term`, `short_term`, `instantaneous`.
- `width1_mm`: First member.
- `depth1_mm`: First member.
- `material1`: Such as GL24h.
- `width2_mm`: Receiving member: its thickness along the axis of the first one; step, along: its width.
- `depth2_mm`: Receiving member: depth of a beam, width of a post.
- `material2`: Such as C24.
- `end2_mm`: Receiving member: from the joint to its end, if nearer than its depth.
- `next_joint_mm`: Receiving member: to the next joint of the same kind, such as the spacing of joists. Lowers its splitting strength.
- `joints_in_row`: With next_joint_mm: how many such joints. 2 if left out.
- `slope_deg`: The first member rises away from the joint.
- `skew_deg`: Turned in plan; 0: square.
- `slope2_deg`: Slope of the receiving member.
- `service_class`: 4 only in edition 2025: there it is the wettest, as 3 was in 2004.
- `gamma_M`: Of connections. As in the window: 1.3.
- `fastener`: From the list, such as "Screw 8x240", "Bolt M16 8.8", "Dowel 12 S355", "Nail 4x60 ring".
- `rows`: 
- `columns`: 
- `a1_mm`: Distance along the grain. Left out: the smallest allowed.
- `a2_mm`: Distance across.
- `a3_mm`: Distance to the end.
- `angle_deg`: Angle of the screws to the member.
- `crossed`: Crossed pairs of screws.
- `compression_kN`: F_Rk of one screw in compression by its approval.
- `layout`: along, butt: how the screws stand; butt: left out, by the angle of the cut. Values: `straight`, `inclined`, `crossed`.
- `upright_cut`: butt: an upright cut instead of one that halves the angle.
- `other_way`: butt, layout inclined: the screws run away from the inner corner.
- `off_middle_mm`: butt: all screws moved towards the inner corner.
- `end_factor`: inclined_screws, butt: end distance in d by the approval. 10 if left out.
- `reach_mm`: along: length over which the screws act together.
- `side_by_side`: along: members beside each other instead of on top.
- `predrilled`: 
- `both_sides`: side_by_side: the other member on both sides.
- `steel_mm`: Steel thickness.
- `plates`: kind plates: one plate in the middle, two in slots, or one on each side (bolts only). Values: `middle`, `two_middle`, `outside`.
- `plate_steel`: kind plates. Values: `S235`, `S275`, `S355`.
- `outer_wood_mm`: plates two_middle: wood from the outside to a slot.
- `plate_e1_mm`: kind plates: hole to the edge of the plate, along the member.
- `plate_e2_mm`: The same across the member.
- `gap_mm`: Gap between the members.
- `declared_kN`: Design load of hanger, bracket or anchor by its approval.
- `declared_side_kN`: Steel parts: design load sideways by the approval; base: level force of foot and anchors.
- `stands_on_plate`: base: the post stands on the base plate. true if left out; false: a gap, and the fasteners take the pressure.
- `plates_outside`: base: plates on both sides instead of one in a slot (bolts only).
- `base_width_mm`: base: plate under the post. All of the post if left out.
- `base_depth_mm`: base: the same along the depth.
- `declared_pressure_kN`: base with a gap: pressure the steel foot takes.
- `square_to_lower`: step: the screws or bolts stand square to the lower member, not to the strut.
- `fastener2`: Steel parts: fastener in the receiving member.
- `rows2`: 
- `columns2`: 
- `up2_mm`: Rows apart.
- `side2_mm`: Columns apart.
- `predrilled2`: 
- `bearing_mm`: on_top: length it rests on.
- `behind_mm`: on_top: how far it goes on behind the support.
- `notch_mm`: on_top: depth of a notch at the lower side.
- `notch_to_mm`: on_top: reaction to the corner of the notch.
- `tenon_width_mm`: 
- `tenon_height_mm`: 
- `tenon_length_mm`: 15 to 60.
- `below_mm`: Cut away below the tenon.
- `step_at`: step: where the notch is. Values: `front`, `heel`, `both`.
- `step_angle_deg`: step: strut to member.
- `step_depth_mm`: 
- `step_front_mm`: Length in front of the notch.
- `heel_depth_mm`: 
- `heel_front_mm`: 
- `screw_d_mm`: Own screw, values of its approval: diameter.
- `screw_length_mm`: 
- `screw_thread_mm`: 
- `screw_core_mm`: Core diameter.
- `screw_head_mm`: 
- `screw_fax_N_mm2`: Withdrawal f_ax,k.
- `screw_fhead_N_mm2`: Head f_head,k.
- `screw_ftens_kN`: Tension f_tens,k.
- `screw_My_Nm`: M_y,Rk.
- `report`: Also write the calculation with its formulas, numbers and clauses to this new file, for an appendix: .pdf, .tex (LaTeX, with its pictures beside it) or .html.

The answer says by which edition; both give a different result, so name it.
What is left out gets the start value of the window; the answer lists the joint that was checked.
"open" means a value is missing, mostly one from the approval of the product. Ask the person for it, never fill it in from memory.
Kind plates checks the steel plates and moments in their plane. Every other kind leaves the plate, moments and torsion open; butt takes a moment only while the cut stays pressed; welds are never checked.
With bolts and plates all members of the node in one plane are taken.

Joist hanger at node 12, forces of the model:

```json
{"tool": "connection_check", "args": {"kind": "hanger", "node": 12}}
```

Beam 100 x 240 on a beam with inclined screws, 12 kN:

```json
{"tool": "connection_check", "args": {"kind": "inclined_screws", "width1_mm": 100, "depth1_mm": 240, "material1": "GL24h", "width2_mm": 140, "depth2_mm": 320, "material2": "GL24h", "V_kN": 12, "duration": "medium_term"}}
```

Strut in a notch, 40 kN pressure and 1.5 kN sideways:

```json
{"tool": "connection_check", "args": {"kind": "step", "width1_mm": 120, "depth1_mm": 140, "width2_mm": 240, "depth2_mm": 120, "N_kN": -40, "side_kN": 1.5, "step_depth_mm": 45, "step_front_mm": 250}}
```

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

### floor_vibration

Vibration of a floor from walking, from the modes of the whole model: velocity, acceleration and floor performance level by EN 1995-1-1:2025.

- `mass_from`: "load_cases": run the vibration analysis with the shares of mass_loads (it makes the combination "Nextra floor mass"). Or the name of a load case or combination that has the masses already. Left out, without mass_loads: the vibration results in the model are used.
- `mass_loads`: Vibration: the load cases that lie on the floor, as "name" or "name: percent", such as ["G", "Q homes: 10"]. Without a percent: dead load 100, every other load 10 (EN 1995-1-1:2025, 9.3.1.2). No roof load, snow or wind. Left out: as ticked in the window, else dead load 100 and live load on floors 10; the answer says which.
- `lines`: Rate only these beams. Lines and domains left out: the whole floor. The modes are always those of the whole model. Default: `none`.
- `domains`: Rate only these domains. Default: `none`.
- `modes`: Modes to start with; more are calculated when this floor needs them. Default: `20`.
- `own_weight`: true: add the mass of the elements; not when self weight is in the load case. Default: `false`.
- `height_m`: Height z of the floor. Left out: the largest floor.
- `span_m`: Span, for how far resonance builds up. Left out: from the floor.
- `walking_Hz`: 1.5: homes, rooms up to 5 m. 2.0: other uses, 5 to 10 m. 2.5: more than 10 m. Values: `1.5`, `2.0`, `2.5`. Default: `1.5`.
- `damping_percent`: 2: joists. 2.5: slabs, ribs, concrete. 3 and 4: the same with a floating floor. Default: `2`.
- `several_homes`: true: a building with several homes; 8 Hz is then the least frequency without resonance. Default: `false`.
- `method`: annex_e3: steps with four harmonics, Annex E.3. short: the short method of 9.3.2 on the modes (a sine at f1 and one impulse); it also limits the deflection under 1 kN. Values: `annex_e3`, `short`. Default: `annex_e3`.
- `all_floors`: true: rate all storeys together. Default: `false`.
- `under_1kN`: true: also the deflection under 1 kN (mm/kN) in the middle of every surface and at the softest point of every beam or bay. Without creep. Runs one more analysis, with a load case that is taken away again. Default: `false`.
- `panels_1kN`: true, with under_1kN: also in the middle of every load panel. Its load goes to the two beams beside it, and they move.
- `points`: Worst points shown. Default: `5`.
- `wanted_level`: The report checks this floor performance level; I is the best. Values: `I`, `II`, `III`, `IV`, `V`, `VI`, `VII`, `VIII`. Default: `V`.
- `report`: Also write the calculation with its formulas, numbers and clauses to this new file, for an appendix: .pdf, .tex (LaTeX, with its pictures beside it) or .html.

Running the analysis writes vibration results into the model; it changes no member.
Walker and receiver stand at the same point.
The floor needs a mesh, or points along its joists.

Which loads and floors are there, and the results so far:

```json
{"tool": "floor_vibration", "args": {}}
```

Run the vibration analysis and rate the floor:

```json
{"tool": "floor_vibration", "args": {"mass_loads": ["G", "Q: 10"], "walking_Hz": "1.5", "damping_percent": 2}}
```

### joist_check

Design check of timber I-joists for all combinations: bending, shear, bearing, lateral buckling and deflection, by their approval (ETA) or EN 1995-1-1:2025.

- `lines`: The joists. AxisVM lines: numbers [1,2,5], "1-4, 8", "all" or "selected". Default: `selected`.
- `method`: approval: the resistances of the ETA. eurocode: from flange and web by EN 1995-1-1:2025. Values: `approval`, `eurocode`. Default: `eurocode`.
- `joist`: The joist to check with, by name, for all lines. Left out: found from the name of each section, or its size and stiffness.
- `restraint_mm`: Distance of the points that hold the compression flange sideways. Default: `300`.
- `end_bearing_mm`: Support length at an end. Default: `45`.
- `inner_bearing_mm`: Support length at an inner support. Default: `89`.
- `stiffeners`: true: web stiffeners at the supports. Default: `false`.
- `gamma_M`: Partial factor. Default: `1.2`.
- `instant_limit`: Span / this at once. Default: `300`.
- `final_limit`: Span / this in the end. Default: `250`.
- `detail`: true: every check of every span; else the governing one. Default: `false`.
- `limit`: Rows shown. Default: `60`.
- `report`: Also write the calculation with its formulas, numbers and clauses to this new file, for an appendix: .pdf, .tex (LaTeX, with its pictures beside it) or .html.
- `report_all`: true: every span in full in the report; else the worst one, with all of them in the summary. Default: `false`.

Needs linear results. Names such as FJI58x300_LVL_OSB or I58x300-39-10_KertoS_OSB3 (width x depth - flange - web _ materials) are read; for a section that is not known give joist, after asking the person which joist it is.
Not checked: web holes, notches, fire, vibration, loads hung from the lower flange.

Check joists 3 to 8:

```json
{"tool": "joist_check", "args": {"lines": "3-8"}}
```

With the resistances of the approval, all checks:

```json
{"tool": "joist_check", "args": {"lines": "3-8", "method": "approval", "detail": true}}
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
- `floor_limits`: Limits for the floor beams; left out: as set in the window. Values: `EN 1990:2023, floor: w2 + w3 ≤ l/350 (reinforced walls, small tiles, plaster ceiling), comfort l/300, appearance l/250`, `EN 1990:2023, floor with brittle partitions or fixed tiles: w2 + w3 ≤ l/500, comfort l/300, appearance l/250`, `EN 1990:2023, floor with resilient flooring, removable walls: w2 + w3 ≤ l/250, comfort l/300, appearance l/250`, `EN 1990:2023, roof, not accessible: w2 + w3 ≤ l/250 (rigid roofing), comfort l/300, appearance l/250`, `NL NA / Harff, floor: w_eind ≤ l/250, w_bij ≤ 3/1000·l`, `NL NA / Harff, floor with brittle partitions: w_eind ≤ l/250, w_bij ≤ l/500`, `NL NA / Harff, roof used by people: w_eind ≤ l/250, w_bij ≤ 3/1000·l`, `NL NA / Harff, other roof: w_eind ≤ l/250, w_bij ≤ l/250`, `NL NA, beams supporting walls: w_bij ≤ 15 mm (+ floor rows)`, `NL NA, appearance: w_max ≤ l/250 (+ floor rows)`, `EC5:2004 Table 7.2, lenient: w_inst l/300, w_net,fin l/250, w_fin l/150`, `EC5:2004 Table 7.2, strict: w_inst l/500, w_net,fin l/350, w_fin l/300`, `AxisVM timber dialog style: u_fin l/250, u_bij l/333`.
- `roof_limits`: Limits for the roof beams; left out: as set in the window. Values: `EN 1990:2023, floor: w2 + w3 ≤ l/350 (reinforced walls, small tiles, plaster ceiling), comfort l/300, appearance l/250`, `EN 1990:2023, floor with brittle partitions or fixed tiles: w2 + w3 ≤ l/500, comfort l/300, appearance l/250`, `EN 1990:2023, floor with resilient flooring, removable walls: w2 + w3 ≤ l/250, comfort l/300, appearance l/250`, `EN 1990:2023, roof, not accessible: w2 + w3 ≤ l/250 (rigid roofing), comfort l/300, appearance l/250`, `NL NA / Harff, floor: w_eind ≤ l/250, w_bij ≤ 3/1000·l`, `NL NA / Harff, floor with brittle partitions: w_eind ≤ l/250, w_bij ≤ l/500`, `NL NA / Harff, roof used by people: w_eind ≤ l/250, w_bij ≤ 3/1000·l`, `NL NA / Harff, other roof: w_eind ≤ l/250, w_bij ≤ l/250`, `NL NA, beams supporting walls: w_bij ≤ 15 mm (+ floor rows)`, `NL NA, appearance: w_max ≤ l/250 (+ floor rows)`, `EC5:2004 Table 7.2, lenient: w_inst l/300, w_net,fin l/250, w_fin l/150`, `EC5:2004 Table 7.2, strict: w_inst l/500, w_net,fin l/350, w_fin l/300`, `AxisVM timber dialog style: u_fin l/250, u_bij l/333`.
- `kdef`: One value for all; left out: from the timber member or EN 1995-1-1:2025 Table 5.5.
- `service_class`: Used when the member has none.
- `precamber_mm`: Of all floor and roof beams.
- `loads`: load_groups: combinations made from the load groups and the roles below. sls_combinations: the SLS combinations of the model. Left out: as set in the window. Values: `load_groups`, `sls_combinations`.
- `permanent`: Load cases that are permanent; needed for cases without a load group.
- `variable`: Load cases that are variable; needed for cases without a load group.
- `psi`: psi0, psi1, psi2 of the cases named in variable, such as [0.7, 0.5, 0.3]. Needed with variable: ask the person for the category, do not guess.
- `vibration`: Floor vibration by the edition of EN 1995-1-1. Left out: as set in the window, 2025 at the start. Values: `off`, `2004`, `2025`.
- `floor_width_m`: Vibration: width of floor, for all floor beams. Left out: found in the model for each beam, from the distance to the parallel beams beside it.
- `spacing_m`: Vibration: all floor beams are joists at this distance. Left out: joists and their distance are found in the model.
- `joists`: Vibration: these floor beams are joists. Left out: found in the model. Default: `none`.
- `beams`: Vibration: these floor beams carry the floor without joists. Left out: found in the model. Default: `none`.
- `permanent_kN_m2`: Vibration: type the permanent load of the floor instead of taking the masses from the load cases.
- `boards`: Boards fixed to the joists raise their EI: deflection goes down in that ratio and the vibration uses the higher EI. on: as given here, or as set in the window. off: joists alone. Only when the model has the joists without boards. Values: `off`, `on`.
- `board_above`: Material of the board above, such as OSB3-18 or a plywood of the list.
- `board_above_mm`: Its thickness.
- `board_below`: Material of the board below, if there is one.
- `board_below_mm`: Its thickness.
- `board_fastener`: Screw or nail of the boards, such as "Screw 4.5x60", or "glued".
- `board_spacing_mm`: Distance of the fasteners along the joist.
- `boards_after_creep`: true: deflection with the smaller gain after creep.
- `limit`: Beams shown, the worst first. Default: `30`.
- `mass_loads`: Vibration: the load cases that lie on the floor, as "name" or "name: percent", such as ["G", "Q homes: 10"]. Without a percent: dead load 100, every other load 10 (EN 1995-1-1:2025, 9.3.1.2). No roof load, snow or wind. Left out: as ticked in the window, else dead load 100 and live load on floors 10; the answer says which.
- `report`: Also write the calculation with its formulas, numbers and clauses to this new file, for an appendix: .pdf, .tex (LaTeX, with its pictures beside it) or .html.
- `report_all`: true: every span in full in the report; else the worst one, with all of them in the summary. Default: `false`.

It starts from what the person set in the Timber SLS window for this model and does not change those settings; the answer says what was used.
It reads the linear results per load case and adds creep itself.
The vibration check takes the supports as rigid: a floor on main beams that give way moves more than it says. For that use floor_vibration.

Floor beams 3 to 8:

```json
{"tool": "timber_sls", "args": {"floor": "3-8"}}
```

With vibration; joists and floor width come from the model:

```json
{"tool": "timber_sls", "args": {"floor": "3-8", "vibration": "2025", "mass_loads": ["G", "Q: 10"]}}
```

The same as a PDF for the appendix:

```json
{"tool": "timber_sls", "args": {"floor": "3-8", "vibration": "2025", "report": "C:\\Projects\\floor.pdf"}}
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

### joist_section (writes)

Give beams or ribs the section and material of a timber I-joist (such as Finnjoist FJI), with its own EI, GA and EA; or list the joists on this PC.

- `joist`: Name in the table of this PC. Left out: the joists are listed and nothing changes.
- `lines`: AxisVM lines: numbers [1,2,5], "1-4, 8", "all" or "selected". Default: `selected`.
- `service_class`: 1 or 2; I-joists are not for 3. Default: `1`.
- `shear_deformation`: true: beams become ribs, so AxisVM counts shear deformation. Recommended for I-joists. Default: `true`.
- `dry_run`: true: only say what would happen; the model stays as it is. Default: `false`.
- `report`: Also write the calculation with its formulas, numbers and clauses to this new file, for an appendix: .pdf, .tex (LaTeX, with its pictures beside it) or .html.

Only joists of the table on this PC and own joists the person built in the window. Never invent one.
Then run the analysis in AxisVM and use joist_check for the design.

Which joists are there:

```json
{"tool": "joist_section", "args": {}}
```

Give beams 3 to 8 a joist from that list:

```json
{"tool": "joist_section", "args": {"joist": "<name from the list>", "lines": "3-8"}}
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

### panel_fasteners (writes)

Put the slip of nails or screws between sheets (domains) and joists or studs into the model, as edge hinges and links; can also make the joists.

- `domains`: The sheets. AxisVM domains: numbers [1,2,5], "1-4, 8", "all" or "selected". Default: `selected`.
- `lines`: Joists or studs that are in the model already. Left out: give joist_spacing_mm and they are made. Default: `none`.
- `fastener`: Nail or screw as in the list, such as "Nail 2.8x65" or "Screw 4.5x60". Give this or kser_N_mm.
- `kser_N_mm`: Own slip modulus K_ser of one fastener, N/mm.
- `rows`: Rows of fasteners. Default: `1`.
- `edge_spacing_mm`: Distance of the fasteners at the edges and joints of the sheets. Default: `150`.
- `inside_spacing_mm`: Distance of the fasteners inside the sheet. Default: `300`.
- `stiffness_for`: serviceability: K_ser. with_creep: K_ser less creep. strength: 2/3 K_ser, for ULS. Values: `serviceability`, `with_creep`, `strength`. Default: `serviceability`.
- `service_class`: 1 or 2 indoors. Default: `1`.
- `sheet_width_mm`: Width of one sheet: the domains are cut at the joints. Left out: every domain is one sheet.
- `joist_spacing_mm`: Make joists at this distance under the sheets.
- `joist`: New joists: an I-joist by name.
- `width_mm`: New joists: width.
- `depth_mm`: New joists: depth.
- `material`: Material of the joists or studs, such as C24. Default: `C24`.
- `joists_along`: New joists: along the shorter or the longer side of a sheet. Values: `shorter`, `longer`. Default: `shorter`.
- `above`: New joists: on the other side of the sheet. Default: `false`.
- `dry_run`: true: only say the stiffness; the model stays as it is. Default: `false`.
- `report`: Also write the calculation with its formulas, numbers and clauses to this new file, for an appendix: .pdf, .tex (LaTeX, with its pictures beside it) or .html.

Ask for the fastener and its spacing; do not guess them.
Use one value of stiffness_for at a time: serviceability for deflection, strength for ULS forces.

Sheet 1 on joists 3 to 9, nailed:

```json
{"tool": "panel_fasteners", "args": {"domains": "1", "lines": "3-9", "fastener": "Nail 2.8x65", "edge_spacing_mm": 150, "inside_spacing_mm": 300}}
```

Make joists 45 x 220 at 600 mm under the selected sheets:

```json
{"tool": "panel_fasteners", "args": {"fastener": "Screw 4.5x60", "joist_spacing_mm": 600, "width_mm": 45, "depth_mm": 220, "material": "C24"}}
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

### wall_brace (writes)

Replace a sheathed stud wall by diagonals with the same sway stiffness: sheet, nails or screws and hold-downs.

- `domains`: Upright rectangular domains, each one wall. Default: `none`.
- `lines`: Or the studs and rails of one wall. Default: `none`.
- `sheet`: Material of the sheets. Left out: that of the domain.
- `thickness_mm`: Left out: that of the domain.
- `fastener`: Nail or screw as in the list, such as "Nail 2.8x65" or "Screw 4.5x60". Give this or kser_N_mm.
- `kser_N_mm`: Own slip modulus K_ser of one fastener, N/mm.
- `rows`: Rows of fasteners. Default: `1`.
- `edge_spacing_mm`: Distance of the fasteners at the edges and joints of the sheets. Default: `150`.
- `inside_spacing_mm`: Distance of the fasteners inside the sheet. Default: `300`.
- `stiffness_for`: serviceability: K_ser. with_creep: K_ser less creep. strength: 2/3 K_ser, for ULS. Values: `serviceability`, `with_creep`, `strength`. Default: `serviceability`.
- `service_class`: 1 or 2 indoors. Default: `1`.
- `sheathed`: Sheets on one side or both. Values: `one_side`, `both_sides`. Default: `one_side`.
- `sheet_width_mm`: Width of one sheet. Default: `1200`.
- `stud_spacing_mm`: Distance of the studs. Default: `600`.
- `studs`: Material of the studs. Default: `C24`.
- `holddown_kN_mm`: Stiffness of one hold-down in tension. Or give the three below.
- `holddown_fastener`: Fastener of the hold-down strap in the stud.
- `holddown_number`: How many of them.
- `rod_mm`: Anchor rod diameter, if it counts.
- `rod_length_mm`: Free length of the rod.
- `diagonals`: crossed: two with half the stiffness each, for a linear analysis. one: a single one. tension_only: two for a nonlinear analysis. Values: `crossed`, `one`, `tension_only`. Default: `crossed`.
- `holddown_in`: Where the hold-down goes: in the diagonals, or as springs under the end studs. Values: `brace`, `springs`. Default: `brace`.
- `make_studs`: true: make studs and rails around the sheet. Default: `false`.
- `stud_width_mm`: New studs. Default: `45`.
- `stud_depth_mm`: New studs. Default: `145`.
- `remove_sheet`: true: delete the domain, so the wall does not count twice. Default: `false`.
- `dry_run`: true: only say the stiffness; the model stays as it is. Default: `false`.
- `report`: Also write the calculation with its formulas, numbers and clauses to this new file, for an appendix: .pdf, .tex (LaTeX, with its pictures beside it) or .html.
- `report_all`: true: every wall in full in the report; else the worst one, with all of them in the summary. Default: `false`.

A wall with an opening counts only beside it: every full-height piece is a wall of its own.
Without a hold-down the wall is taken as held down stiffly; ask the person for it.

Stiffness of wall domain 2, no change:

```json
{"tool": "wall_brace", "args": {"domains": "2", "fastener": "Nail 2.8x65", "holddown_kN_mm": 10, "dry_run": true}}
```

Replace it, with new studs:

```json
{"tool": "wall_brace", "args": {"domains": "2", "fastener": "Nail 2.8x65", "holddown_fastener": "Nail 4x60 ring", "holddown_number": 12, "make_studs": true, "remove_sheet": true}}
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
