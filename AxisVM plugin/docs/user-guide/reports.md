# Reports

Every timber tool can write its calculation as a document for the appendix of your own report: the input, each formula with symbols and with numbers, the clause, the result, and pictures of the model.

## Steps

1. Run the check and look at the result.
2. Press **Report...** at the foot of the window (in Timber SLS on the tab Results).
3. Choose the worst member, or **every member in full**. The summary lists all of them in both cases.
4. Choose the file:

| File | Use it for |
|---|---|
| PDF | an appendix that is ready |
| LaTeX (`.tex`, pictures beside it) | Overleaf or your own template. Needs the packages amsmath, array, booktabs, longtable and graphicx |
| Web page (`.html`) | reading and copying |

## Which tools

| Tool | What the report holds |
|---|---|
| [Timber SLS check](timber-sls.md) | deflection with creep, limits, vibration, boards on the joists |
| [Floor vibration](floor-vibration.md) | masses, modes, velocity and acceleration at the worst point, level |
| [I-joist check](joist-check.md) | bending, shear, bearing, buckling of the flange, deflection |
| [Connection check](connection-check.md) | each fastener and check of the joint, distances, the joint in 3D |
| [I-joist section](joist-section.md) | stiffness of the joist, and the section and strengths that AxisVM gets |
| [Panel fasteners](panel-fasteners.md) | slip of one fastener, stiffness per metre |
| [Stud wall brace](stud-wall-brace.md) | sheets, fasteners, hold-downs, stiffness of the diagonals |

## Good to know

- The printed formulas are calculated again while the report is made. When one does not give the number of the tool, no report is written.
- Values that still have to be compared with the approval of a product are marked.
- The PDF is made with Microsoft Edge or Chrome of your PC. Without them you get the web page; print it from your browser.
- An assistant can ask for the same report: argument `report` of the timber tools.

[All tools](README.md) | [Installation](../INSTALLATION.md)
