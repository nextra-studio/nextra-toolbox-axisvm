---
name: nextra-axisvm-toolbox
description: Use the Nextra Toolbox for AxisVM - structural functions on the model that is open in AxisVM, and the link between Rhino, Grasshopper and AxisVM. Use it whenever the person wants to tag Rhino geometry for AxisVM (AxPoint, AxLine, AxDomain, AxLink), build an AxisVM model in Grasshopper (tab Nextra.AxisVM), load or update a Rhino model in AxisVM or send changes back, see AxisVM results in Rhino or Grasshopper, get design loads of a connection, check timber deflection and floor vibration (Eurocode 5 SLS), make one-way load panels, turn load panels into slabs or merge and split them, set end hinges, change timber or concrete rectangle sizes, or put support reactions as loads on a foundation model.
---

# Nextra Toolbox for AxisVM
<!-- installed by Nextra Toolbox for AxisVM: a newer version replaces this skill. -->

The analysis is AxisVM's; these tools prepare the model, move it between programs and read the results.

## 1. Where is the work? Decide this first

| The person talks about | It is in | Use | Do NOT |
|---|---|---|---|
| lines, points, surfaces, layers, "prepare / tag / send for AxisVM" | **Rhino** | `run {lib: "axisvm_rhino", args: {call: "tag", ...}}`; read `references/rhino.md` | look for AxisVM: it need not be open or installed |
| Grasshopper, components, sliders, a parametric model | **Grasshopper** | `gh_edit` with the components of the tab Nextra.AxisVM; read `references/grasshopper-how.md` | write a script instead |
| the open AxisVM model, results, loads of a joint, deflection, hinges, panels, reactions | **AxisVM** | the tools below, `status` first | |

`run`, `gh_edit` and `query` are tools of nextra.rhinogh. A file name ending in `.axlink.json` is the file that Rhino or Grasshopper WRITES when it sends. It need not exist before: do not search for it.

Do only what was asked. "Prepare" or "get ready" is not "send": then say what the next step is.

## 2. Calls for the AxisVM model

| You have | Call it like this |
|---|---|
| `axt_status`, `axt_search`, `axt_help`, `axt_run` | `axt_run {tool: "results", args: {...}}` |
| nextra.axisvm or nextra.rhinogh (`run`) | `run {lib: "axisvm_toolbox", args: {call: "run", tool: "results", args: {...}}}` |
| only a terminal | `nextra-axisvm-toolbox run results '{"kind": "line_forces"}'` (in `%LOCALAPPDATA%\NextraToolbox\assistant`) |

The names of tools and arguments are the same everywhere. Below only `tool {args}` is written.

Other work in AxisVM (drawing members, supports, loads, meshing, analysis, steel design) belongs to nextra.axisvm; these tools do not repeat it. Without nextra.axisvm, ask the person to do that step in AxisVM.

1. `status` first: which file is open, which load cases, are there results. More than one AxisVM open: the answer lists them; ask the person which one, then give `axisvm` with every call. Never pick one yourself.
2. You do not know the arguments by heart. `axt_help {tool}` (or `call: "help"`) gives them with a tested example. Search when you do not know the tool: `axt_search {words: "loads for a joint"}`.
3. A tool that changes the model: first `dry_run: true` when it has that argument (its help says so), say what it would do, then run it. `undo` takes back the last change.
4. Ask for numbers again with `find` after meshing, splitting, merging, undo or a new load from Rhino: AxisVM renumbers.
5. Results are read, never made up. "No results" means: the analysis must run first (nextra.axisvm `edit {analyze: "linear"}`, or the person). A change of the model makes the old results wrong: analyse again before you report.
6. Report every number with its unit, load case or combination and place, and say the notes a tool gives. Do one check by hand (qL²/8, sum of reactions = total load).

## What to read

| Task | Read |
|---|---|
| Any tool of the toolbox: arguments, notes, examples | `references/tools.md` (only the section you need) |
| Tag Rhino objects, send, read results in Rhino | `references/rhino.md` |
| Build the model with Grasshopper components | `references/grasshopper-how.md`, then the component in `references/grasshopper.md` |
| Signs, axes, units, what a value means | `references/reading-results.md` |
| Before you give the answer to the person | `references/lessons.md` (mistakes assistants made) |

## Common chains

- **Rhino → AxisVM:** `axisvm_rhino` tag → check → send; then `rhino_load {file, dry_run: true}` → `rhino_load {file}` → mesh and analyse.
- **Change in Rhino:** tag or move, send, `rhino_load {file}` again: only what changed is rebuilt. Changes made in AxisVM on the same objects: `rhino_send {file}` first, then `axisvm_rhino` load.
- **Results in Rhino or Grasshopper:** analyse → `results_to_rhino {path: the link file}` → `axisvm_rhino` results, command AxResults, or the component Results.
- **A connection:** `find` the members at the node → `connection_loads {lines, nodes}`: the governing combination for each component, with all six values that act together. Never combine maxima of different combinations.
- **A roof or floor without a slab:** load panels (nextra.axisvm or Rhino) → `one_way_panels {panels, dry_run: true}`.
- **Building to foundation:** `reaction_transfer`: each load case stays its own, the direction is turned for you.
- **Timber floor:** analyse → `timber_sls {floor}`. Cases without a load group need `permanent`, `variable`, `psi`: ask the person for the category.
