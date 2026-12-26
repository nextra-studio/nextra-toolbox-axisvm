# Panel fasteners

![Panel fasteners toolbar icon](../images/PanelFastener-icon.png) Puts the slip of screws and nails between sheets and joists or studs into the model, so that sheet and joist work together only as far as their fasteners allow.

![Panel fasteners window](../images/PanelFastenerForm.png)

## Steps

1. Select the sheets (domains), and the joists or studs if the model has them.
2. Start **N. Panel Fasteners (WIP)**.
3. Choose a nail or screw, or type your own K per fastener. Give the spacing **at the edges** and **inside** the sheet.
4. Choose what the stiffness is for: serviceability, serviceability with creep, or strength (2/3 K_ser).
5. No joists yet? Tick **make joists**: a rectangle or an I-joist, their spacing and direction.
6. Give the **sheet width** if one domain stands for several sheets: it is cut at the joints.

## What it makes

| Where | In AxisVM |
|---|---|
| Edges and joints of sheets | an edge hinge on each sheet |
| Joists or studs inside a sheet | a line-to-line link at the real distance between both axes |

A sheet is not cut at every joist. Cutting it there would make it far too soft in its own plane, and an edge hinge inside a sheet does nothing in AxisVM. The link carries the slip and the sheet stays whole.

K_ser follows EN 1995-1-1:2025, Table 11.12. For screws it is lower than in the edition of 2004. The list of fasteners can be extended with `fasteners.csv` in `%APPDATA%\NextraToolbox\data`. Values marked there as not checked say so in the window.

- **Report...** writes the calculation with its formulas, numbers and clauses. See [Reports](reports.md).

[All tools](README.md) | [Installation](../INSTALLATION.md)
