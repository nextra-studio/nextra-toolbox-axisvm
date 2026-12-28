---
name: nextra-axisvm-toolbox
description: Use the Nextra Toolbox for AxisVM - structural functions on the model that is open in AxisVM, and the link between Rhino, Grasshopper and AxisVM. Use it whenever the person wants to tag Rhino geometry for AxisVM (AxPoint, AxLine, AxDomain, AxLink), build an AxisVM model in Grasshopper (tab Nextra.AxisVM), load or update a Rhino model in AxisVM or send changes back, see AxisVM results in Rhino or Grasshopper, get design loads of a connection, check timber deflection and floor vibration (Eurocode 5), design timber connections and I-joists, model screwed or nailed sheets and stud walls, make one-way load panels, turn load panels into slabs or merge and split them, set end hinges, change timber or concrete rectangle sizes, or put support reactions as loads on a foundation model.
---

# Nextra Toolbox for AxisVM
<!-- installed by Nextra Toolbox for AxisVM: a newer version replaces this skill. -->

AxisVM does the analysis. These tools prepare the model, move it between programs, read the results and check timber.

## 1. Where is the work?

| The person talks about | Use | Read |
|---|---|---|
| **Rhino:** lines, points, surfaces, layers, "prepare / tag / send for AxisVM" | `run {lib: "axisvm_rhino", args: {call: "tag", ...}}`. AxisVM need not be open | `references/rhino.md` |
| **Grasshopper:** components, sliders, a parametric model | `gh_edit` with the components of the tab Nextra.AxisVM, not a script | `references/grasshopper-how.md` |
| **AxisVM:** the open model, results, joints, deflection, hinges, panels | the tools below, `status` first | `references/tools.md`, only the section you need |

`run`, `gh_edit` and `query` are tools of nextra.rhinogh. A file `.axlink.json` is WRITTEN by Rhino or Grasshopper when it sends: do not search for it before.
Do only what was asked. "Prepare" is not "send": say what the next step is.

## 2. One way to call

Every tool has the same name and arguments everywhere. Below only `tool {args}` is written.

| You have | Write |
|---|---|
| `axt_run` | `axt_run {tool: "results", args: {kind: "line_forces"}}` |
| nextra.axisvm or nextra.rhinogh | `run {lib: "axisvm_toolbox", args: {call: "run", tool: "results", args: {kind: "line_forces"}}}` |
| a terminal | `nextra-axisvm-toolbox run results kind=line_forces` (in `%LOCALAPPDATA%\NextraToolbox\assistant`) |

- `tool` also takes the whole call as one line: `"joist_check lines=3-8 method=eurocode"`.
- **A wrong call is answered with "Corrected call: ...". Copy that call**, and put a value where `< >` stands. Do not try other names.
- Arguments of a tool: `axt_help {tool}` (`call: "help"`). Which tool: `axt_search {words: "loads for a joint"}`.

## 3. Order of work

1. `status`: file, load cases, results. More than one AxisVM open: ask the person which one and give `axisvm` with every call.
2. A tool that changes the model: `dry_run: true` first if it has it, say what it would do, then run it. `undo` takes back the last change.
3. After meshing, splitting, merging, undo or a load from Rhino, AxisVM renumbers: ask for numbers again with `find`.
4. "No results": the analysis must run first (nextra.axisvm `edit {analyze: "linear"}`, or the person). A changed model makes old results wrong.
5. Report each number with unit, load case or combination and place, and pass on the notes of the tool. "open" is not "ok". Check one number by hand (qL²/8, sum of reactions = load). Then read `references/lessons.md`.

Drawing members, supports, loads, meshing, analysis and steel design are done by nextra.axisvm or the person, not by these tools.
The checks are an aid: the engineer in charge is responsible for input, method and result. Say so once when a result is used for design. Never accept the terms of use for the person.
Never invent a load category, a hold-down, a product or its strength: ask.

## 4. Which tool

| Task | Calls |
|---|---|
| Rhino → AxisVM, also after a change | `axisvm_rhino` tag → check → send; `rhino_load {file, dry_run: true}` → `rhino_load {file}`. Changed in AxisVM: `rhino_send {file}` first |
| Results in Rhino or Grasshopper | analyse → `results_to_rhino {path}` → `axisvm_rhino` results or result_attributes, or the component Results |
| Forces, reactions, stresses | `results {kind}`; signs and axes: `references/reading-results.md` |
| EA, EI, GA, strengths of members | `properties {lines}` |
| Loads of a joint | `find` the members at the node → `connection_loads {lines, nodes}`: six values that act together. Never mix maxima of different combinations |
| Design a timber joint | `connection_check {kind, node}`. By the second generation of Eurocode 5; `edition: "2004"` for the older one. Say which one was used. A joint that has to carry moment, a gusset or a truss node: `kind: "plates"`; the only kind that checks steel plates. Two members end to end at an angle with screws (ridge, knee, mitre): `"butt"`; it takes a moment only while the cut stays pressed. Foot of a post on steel: `"base"`; ask for the values of the foot and its anchors. An open check is not a pass |
| Joists and floor beams: deflection and vibration by formula | `timber_sls {floor}`; joists, their distance and the floor width are found in the model, so do not ask for them; the column "floor" shows what was found. Wrong: `joists`, `beams`, `floor_width_m`, `spacing_m`. Supports count as rigid: when the floor rests on main beams, say so and offer `floor_vibration`. Boards screwed on: `board_above`, `board_below` |
| Floor vibration with the modes of the whole model (slabs, joists on beams that give way) | `floor_vibration {mass_loads}`; deflection under 1 kN in the middle of every surface and beam: `under_1kN: true`; in the middle of load panels as well, on their beams: `panels_1kN: true` |
| I-joists | `joist_section {}` lists them → `joist_section {joist, lines}` → analyse → `joist_check {lines}`. Not in the list: ask for the table |
| Slip of nails or screws between sheets and joists or studs | `panel_fasteners` |
| Stud wall as diagonals | `wall_brace {dry_run: true}` first |
| Roof or floor without a slab | load panels → `one_way_panels {panels, dry_run: true}` |
| Building → foundation model | `reaction_transfer` |
| End hinges; rectangle sizes; load panels to slabs, split, merge | `end_pins`; `section_size`; `load_panels` |

**Which loads vibrate (`mass_loads`).** `status` gives the load cases. Dead load counts in full, live load on floors 10 %, roof, snow and wind not at all. Ask which live loads lie on the floor, then: `floor_vibration {"mass_loads": ["G", "Q homes: 10", "Q office: 10"]}`. The same argument in `timber_sls`.

**Limits (`floor_limits`, `roof_limits`).** Leave them out unless the person names a limit: then the limits of the window count, the same for everybody. In the answer always say which limit was used, for example "82 % of l/300".

**A report for an appendix (`report`).** All timber tools write the calculation with formulas, numbers and clauses: add `"report": "C:\\Projects\\joists.pdf"` (or `.tex` for LaTeX, `.html`) to the same call. It is a new file in a folder that exists. `"report_all": true` writes every member in full, else the worst one. Do not write such a report yourself.
