# Stud wall brace

![Stud wall brace toolbar icon](../images/WallBrace-icon.png) Replaces a sheathed stud wall by diagonals with the same sway stiffness. The stiffness comes from the sheet, its screws or nails, and the hold-downs.

![Stud wall brace window](../images/WallBraceForm.png)

## Why

The stiffness of a stud wall comes mostly from its nails, not from the board. Diagonals with a guessed size make a building too stiff or too soft, and the wind then goes to the wrong walls. This tool calculates how far the real wall moves, and gives diagonals that move just as far.

## Steps

1. Select upright rectangular domains (each is one wall), or the studs and rails of one wall.
2. Start **N. Stud Wall Brace (WIP)**.
3. Choose the sheet, one or both sides, the fastener and its spacing, and the studs.
4. Choose the hold-down: none, a stiffness of your own, or one made of a strap with fasteners and an anchor rod.
5. Look at the bar: it shows how much of the sway comes from fasteners, sheet and hold-downs.
6. Choose the diagonals and press **Make the brace**.

| Diagonals | Use |
|---|---|
| Two crossing, half the stiffness each | linear analysis; the wall force is the sum of both |
| One | linear analysis |
| Two, tension only | nonlinear analysis only |

## What makes the top move

Three parts lie one behind the other, like three springs. Their movements are added:

| Part | What counts | How to make it stiffer |
|---|---|---|
| Screws or nails | each sheet turns a little on its own fasteners: K of one fastener, their number and place, the width of the sheet | closer fasteners at the edges, wider sheets, both sides |
| Sheet | shear of the board: G, thickness, width, height | a thicker sheet, both sides |
| Hold-downs | one end of the wall lifts, the other presses on the rail | more fasteners in the strap, a thicker or shorter rod, a longer wall |

The coloured bar shows the share of each part. Work on the largest one.

An example: a wall of 3.6 x 2.7 m, OSB of 12 mm on one side, nails 2.8x65, hold-downs of 15 kN/mm.

| Nails at the edges | Sway under 10 kN | Fasteners | Sheet | Hold-downs |
|---|---|---|---|---|
| each 150 mm | 3.4 mm | 72 % | 17 % | 11 % |
| each 75 mm | 2.2 mm | 56 % | 27 % | 17 % |

### The hold-down

- **From its fasteners**: the nails or screws of the strap into the stud, and the free length of the anchor rod. Behind a steel plate a fastener counts with twice its K_ser.
- **Type a stiffness**: the value of the maker.
- **Stiff, or not wanted**: nothing lifts, for example when the load from above is large enough.

Bolts have play in their holes, about 1 mm, before they carry. That is not in the stiffness, and the window says so.

### The diagonal

The tool turns the stiffness k of the wall (length B, height H) into the axial stiffness of a diagonal of length L:

> EA = k × L³ / B²

With two crossing diagonals each gets half of it.

## Good to know

- Many walls at once: select all of them. Each gets diagonals for its own length and height.
- The tool gives the stiffness. The strength of the nails, the studs and the hold-downs has to be checked with the forces you find.

- A wall with an opening counts only beside it. Draw each full-height piece as a wall of its own.
- The diagonals stand for sway in the plane of the wall only. Vertical load is carried by the studs in the model.
- Tick **Take the sheet out of the model**: it is stiff too, and the wall would count twice.
- Put the hold-downs in the diagonals or under the end studs as springs, not both.
- **Report...** writes the calculation with its formulas, numbers and clauses. See [Reports](reports.md).

[All tools](README.md) | [Installation](../INSTALLATION.md)
