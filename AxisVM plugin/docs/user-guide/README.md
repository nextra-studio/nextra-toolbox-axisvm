# Nextra AxisVM toolbox: user guide

Choose a tool by the task you want to perform. Select objects in AxisVM before opening its dialog.

The tools are an aid without warranty. The engineer in charge checks the input, the method and the results, and is responsible for them: [Terms of use](../../../TERMS.md). The first window that you open asks you to accept them.

[Install the toolbox](../INSTALLATION.md) | [Rhino commands](rhino-commands.md) | [Grasshopper](grasshopper.md) | [Add a tool](../ADDING-A-TOOL.md) | [Build from source](../HOW-TO-BUILD.md)

<!-- gen:tools-guide -->
| | Tool | Use it for |
|---|---|---|
| ![Rhino import](../images/icons/RhinoImport@4x.png) | [Rhino import](rhino-import.md) | Import AxisBridge JSON geometry and structural attributes. |
| ![One-way load panels](../images/icons/OneWayLoadPanel@4x.png) | [One-way load panels](one-way-panels.md) | Convert panels or create them from lines; choose span and edge strips. |
| ![Load panel tools](../images/icons/LoadPanelTools@4x.png) | [Load panel tools](panel-tools.md) | Convert panel/domain, split, and merge panels. |
| ![End pin assign](../images/icons/EndPinAssign@4x.png) | [End pin assign](end-pins.md) | Apply hinges and semi-rigid end releases. |
| ![Reaction transfer](../images/icons/ReactionTransfer@4x.png) | [Reaction transfer](reaction-transfer.md) | Turn support reactions into point loads in a target model. |
| ![Section modifier](../images/icons/SectionModifier@4x.png) | [Section modifier](section-modifier.md) | Set rectangular section width and depth. |
| ![Connection loads](../images/icons/ConnectionLoadExtractor@4x.png) | [Connection loads](connection-loads.md) | Extract concurrent forces and moments for governing combinations. |
| ![Timber SLS check](../images/icons/TimberSls@4x.png) | [Timber SLS check (WIP)](timber-sls.md) | Timber deflection (EC5, NL NA / Harff) and floor vibration (EC5:2004 or 2025) for floor and roof members. |
| ![Results](../images/icons/Results@4x.png) | [Results (WIP)](results.md) | Every result in one table and on the 3D model: displacements, forces, stresses, reactions, hinges; send them back to Rhino. |
| ![I-joist section](../images/icons/JoistSection@4x.png) | [I-joist section (WIP)](joist-section.md) | Sections with the real stiffness of FJI and other I-joists: EA, EI, GA and torsion set one by one. |
| ![Panel fasteners](../images/icons/PanelFastener@4x.png) | [Panel fasteners (WIP)](panel-fasteners.md) | The slip of screws and nails between sheets and joists or studs, as edge hinges and links; makes the joists too. |
| ![Stud wall brace](../images/icons/WallBrace@4x.png) | [Stud wall brace (WIP)](stud-wall-brace.md) | A sheathed stud wall as diagonals with the same sway stiffness, from its sheet, screws or nails, and hold-downs. |
| ![I-joist check](../images/icons/JoistCheck@4x.png) | [I-joist check (WIP)](joist-check.md) | Checks I-joists in bending, shear, bearing and deflection, by their approval or by the 2026 Eurocode 5. |
| ![Connection check](../images/icons/ConnectionCheck@4x.png) | [Connection check (WIP)](connection-check.md) | Designs 18 kinds of timber joint with the forces of the model: screws, bolts, nails, steel plates, hangers, tenons, notches, splices, butt joints, post bases and hold-downs, with a 3D view. |
| ![Floor vibration](../images/icons/FloorVibration@4x.png) | [Floor vibration (WIP)](floor-vibration.md) | Shows what people feel when somebody walks on a floor, from the model's own modes, by the 2026 Eurocode 5, with the level at every point in 3D. |
| ![Assistant link](../images/icons/Assistant@4x.png) | [Assistant link (WIP)](assistant.md) | Let Claude, ChatGPT and other assistants use the toolbox on the open model, also together with nextra.axisvm and nextra.rhinogh. |
<!-- /gen:tools-guide -->

The seven timber tools also write their calculation as a PDF, web page or LaTeX file: [Calculation reports](reports.md).

A menu entry marked **(WIP)** is a tool still in development. Released tools carry no label.
