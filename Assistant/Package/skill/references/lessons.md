# Mistakes assistants made

Each line comes from a real try. Read it before you answer.

- **"All beams" without the ribs.** A beam on the edge of a slab is a rib in AxisVM. `find {type: "beam"}` names the ribs that also fit: take them along when the person means every beam.
- **One line taken for one beam.** After meshing, a beam on a slab is many short lines with one member number. Count members, not lines.
- **The sign of My.** In AxisVM My is negative in the middle of a beam on two supports with a load down. Say "33.75 kNm, tension below", not only the number.
- **Rows of a connection expected to add up to zero.** The table holds only the lines you gave. Read its notes about other lines and slabs at the node first.
- **`dry_run` given to a tool that has none** (`results_to_rhino` changes nothing in the model). The help shows which tools have it.
- **Wrong argument names for the front tools.** It is `axt_search {words}`, `axt_help {tool}`, `axt_run {tool, args}`.
- **`undo` of nextra.axisvm without arguments.** It only lists the steps and changes nothing. Every `run` is a step there, also one that only read, so go back to the step of the change: `undo {checkpoint: "c5"}`. For a change by the toolbox use the toolbox's own `undo`.
- **A timber displacement reported as instantaneous.** 28.3 mm from `results` was 15.7 mm with creep (kdef 0.8) in it. Read the note under the table.
- **Two beams on one line hinged as one.** `end_pins` releases only the ends of a straight chain. For separate beams with a column between them call it once for each; its note names them.
- **"Fails" said without the choice behind it.** EC5 gives a range of deflection limits. Say which one was used, and that a load case without loads (an empty Dead) is not a check of the real load.
- **A hinge on a hinge in Rhino or Grasshopper.** `Release: "pin"` at a point that is `pinned` leaves nothing that holds the node.
