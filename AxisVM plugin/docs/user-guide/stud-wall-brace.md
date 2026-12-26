# Stud wall brace

![Stud wall brace toolbar icon](../images/WallBrace-icon.png) Replaces a sheathed stud wall by diagonals with the same sway stiffness. The stiffness comes from the sheet, its screws or nails, and the hold-downs.

![Stud wall brace window](../images/WallBraceForm.png)

## Steps

1. Select upright rectangular domains (each is one wall), or the studs and rails of one wall.
2. Start **N. Stud Wall Brace (WIP)**.
3. Choose the sheet, one or both sides, the fastener and its spacing, and the studs.
4. Choose the hold-down: none, a stiffness of your own, or one made of a strap with fasteners and an anchor rod.
5. Look at the bar: it shows how much of the sway comes from fasteners, sheet and hold-downs.
6. Choose the diagonals and press OK.

| Diagonals | Use |
|---|---|
| Two crossing, half the stiffness each | linear analysis; the wall force is the sum of both |
| One | linear analysis |
| Two, tension only | nonlinear analysis only |

## Good to know

- A wall with an opening counts only beside it. Draw each full-height piece as a wall of its own.
- The diagonals stand for sway in the plane of the wall only. Vertical load is carried by the studs in the model.
- Delete the sheet, or tick **remove the sheet**: it is stiff too, and the wall would count twice.
- Put the hold-downs in the diagonals or under the end studs as springs, not both.
- **Report...** writes the calculation with its formulas, numbers and clauses. See [Reports](reports.md).

[All tools](README.md) | [Installation](../INSTALLATION.md)
