# Panel fasteners

![Panel fasteners toolbar icon](../images/PanelFastener-icon.png) Puts the slip of screws and nails between sheets and joists or studs into the model, so that sheet and joist work together only as far as their fasteners allow.

![Panel fasteners window](../images/PanelFastenerForm.png)

## When to use it

Boards that are screwed on joists help to carry: together they are stiffer than the joists alone. But the screws slip a little, so they are never as stiff as one glued piece. AxisVM knows only two cases by itself: fully connected, or not at all. This tool gives the case between them.

Use it for floors and roofs with boards that work together with the joists, and for sheathed walls that you want to see as real sheets with studs. For a wall as a simple brace take [Stud wall brace](stud-wall-brace.md).

## Steps

1. Select the sheets (domains), and the joists or studs if the model has them.
2. Start **N. Panel Fasteners (WIP)**.
3. Choose a nail or screw, or type your own K per fastener. Give the spacing **at the edges** and **inside** the sheet.
4. Choose what the stiffness is for: serviceability, serviceability with creep, or strength (2/3 K_ser).
5. No joists yet? Tick **make joists**: a rectangle or an I-joist, their spacing and direction.
6. Give the **sheet width** if one domain stands for several sheets: it is cut at the joints.

## From one screw to a line

One fastener has the slip stiffness K_ser. It follows from its diameter and from the mean densities of sheet and joist. Along a line, the fasteners stand at a spacing s, in one or more rows:

> stiffness per metre = rows × K / s

An example: K = 395 N/mm. At the edges with s = 150 mm that is 2634 kN/m per metre. Inside the sheet with s = 300 mm it is half of it, 1317.

So closer fasteners make the floor stiffer, in direct proportion for the line, but less and less for the whole floor.

### Which stiffness?

| Choice | Value | Use it for |
|---|---|---|
| Serviceability, at once | K_ser | deflection at once, vibration |
| Serviceability, with creep | K_ser / (1 + 2 √(kdef of the sheet × kdef of the joist)) | deflection at the end of the life |
| Strength | 2/3 K_ser | forces for strength checks |

One model has one stiffness. For deflection and for strength, keep two copies of the model.

## The fields

| Field | What it does |
|---|---|
| Mean density | sets K_ser. For an I-joist it is the density of the flange |
| Sheet width | cuts one large domain at the real joints. Without it, one domain counts as one sheet that is far larger, and stiffer, than in reality |
| Direction, side | joists along the shorter or the longer side, below or above the sheet |
| Members along all edges | the rim of a floor, or the plates of a wall. The joists between them get hinged ends |
| Service class | decides how much it creeps |

## What it makes

| Where | In AxisVM |
|---|---|
| Edges and joints of sheets | an edge hinge on each sheet |
| Joists or studs inside a sheet | a line-to-line link at the real distance between both axes |

A sheet is not cut at every joist. Cutting it there would make it far too soft in its own plane, and an edge hinge inside a sheet does nothing in AxisVM. The link carries the slip and the sheet stays whole.

Out of the plane of the sheet the connection is rigid: the sheet lies on the joist and cannot lift off.

After **Connect** a window tells how many hinges and links were made, and what to look at. Check the supports: they have to hold the joists, not only the edge of the sheet. Mesh again, then calculate. **Undo** in AxisVM takes everything back.

K_ser follows EN 1995-1-1:2025, Table 11.12. For screws it is lower than in the edition of 2004. The list of fasteners can be extended with `fasteners.csv` in `%APPDATA%\NextraToolbox\data`. Values marked there as not checked say so in the window.

- **Report...** writes the calculation with its formulas, numbers and clauses. See [Reports](reports.md).

[All tools](README.md) | [Installation](../INSTALLATION.md)
