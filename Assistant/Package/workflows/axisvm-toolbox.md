---
when: the person wants to send a Rhino or Grasshopper model to AxisVM or bring results back, or asks for connection loads, timber deflection or floor vibration, one-way load panels, load panels from or to slabs, end hinges, section sizes, or reactions as loads on another AxisVM model
---
# Nextra Toolbox for AxisVM
<!-- installed by Nextra Toolbox for AxisVM: a newer version replaces this file. -->

1. `run {lib:"axisvm_toolbox", args:{call:"status"}}`: the open AxisVM model, load cases, results. Several open: ask which one, give `axisvm` with every call.
2. Find the tool: `{call:"search", words:"..."}`; its arguments: `{call:"help", tool:"..."}`. Do not guess them. A wrong call is answered with "Corrected call: ...": copy that.
3. Run: `{call:"run", tool:"...", args:{...}}`. Tools that change something: `dry_run: true` first; `{call:"run", tool:"undo"}` takes the last change back.
4. In Rhino (nextra.rhinogh): `run {lib:"axisvm_rhino", args:{call:"help"}}`: tag, check, send, load, results. Rhino to AxisVM: tag -> check -> send -> tool `rhino_load` -> mesh and analyse -> tool `results_to_rhino` -> `{call:"results"}`.
5. Drawing, meshing, analysis and steel design are not in the toolbox: nextra.axisvm does those (`edit {analyze:"linear"}`), or the person.
6. Numbers of lines, nodes and panels change after meshing, splitting, merging and undo: ask again with the tool `find`.
7. A calculation for an appendix: the timber tools take `report: "C:\\Projects\\x.pdf"` (.tex, .html). Loads that vibrate: `mass_loads: ["G", "Q homes: 10"]`; ask which live loads lie on the floor.
8. Report numbers with unit, combination and place, the notes of the tool, and one check by hand.

Down is negative z. Reactions: a load down gives a negative Rz. More: the skill `nextra-axisvm-toolbox`.
