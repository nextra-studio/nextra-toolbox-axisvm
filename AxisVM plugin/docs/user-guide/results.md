# Results

![Results toolbar icon](../images/Results-icon.png) Shows every static result of the open model in one window: on the 3D model and in a table. Sends the results to Rhino, where they are linked to the objects the model was made from.

## Steps

1. Run a **linear** or **nonlinear** analysis in AxisVM.
2. Open **N. Results (WIP)**. The window stays open while you work in AxisVM.
3. Choose the **Result**, the **Load case** and the **Value**. The value is coloured on the model and marked in the table.
4. Click a member or a row to find it in both. Click a column title to sort. Type a number, a type, a section or a material in **Find** to keep only those rows.

![Results window](../images/ResultsForm.png)

## What it shows

| Result | Values | Axes |
|---|---|---|
| Displacements of nodes, along members | eX, eY, eZ, rotations, eR | global |
| Member forces | Nx, Vy, Vz, Tx, My, Mz | local axes of the member |
| Member stresses | smallest and largest normal stress, largest shear, von Mises | local axes of the member |
| Reactions of nodal and line supports | Rx, Ry, Rz, Rxx, Ryy, Rzz | axes of the support |
| Reactions of surface supports | Rx, Ry, Rz | local axes of the domain |
| Edge hinges, springs, gaps, link elements | the forces and moments they pass on | their own axes |
| Surface forces | nx, ny, nxy, mx, my, mxy, vxz, vyz | local axes of the domain |
| Surface stresses, at the top, middle and bottom | Sxx, Syy, Sxy, Sxz, Syz, von Mises, S1, S2 | local axes of the domain |
| Surface strains, at the top, middle and bottom | εxx, εyy, γxy, ε1, ε2 | local axes of the domain |

**Timber:** AxisVM calculates timber with E/(1 + kdef), so its linear displacements include creep in every load case (with kdef 0.8: 1.8 times the instantaneous value). The window says so under the table. For the Eurocode 5 limits use [Timber SLS](timber-sls.md).

- **Largest / Smallest of ...** (in the load case list) gives the envelope of all load cases, all combinations, ULS or SLS, with the load case that governs each row.
- **Moment diagrams** are drawn on the side of the member that is in tension.
- **Reactions** have the sign AxisVM uses: the force on the support, so a load down gives a negative Rz.
- **Nonlinear results** are those of the last load level. The window says so when that level is not the full load, or did not converge. AxisVM may divide members into shorter lines for a nonlinear analysis; the table then has more lines than you drew.
- **Strains are calculated** from the linear stresses with E and ν of the material. They are not read from AxisVM, are left out for timber and other materials that are not the same in every direction, and do not include free temperature or shrinkage strain.
- Surface values are those at the centre of each finite element. The peak at a corner or a support can be higher.

## Taking the results along

- **Copy table** and **Save as CSV** take all rows, or only the rows you selected.
- **Select in AxisVM** selects the elements of the chosen rows.
- **Send to Rhino** asks which results and load cases to write, and saves a file that ends in `.axresults.json`. In Rhino, run [`AxResults`](rhino-commands.md#results-from-axisvm). There the values, and the section and material data of every member, can also be [written on the objects as attributes](rhino-commands.md#results-and-properties-as-attributes).

[All tools](README.md) | [Installation](../INSTALLATION.md)
