# I-joist section

![I-joist section toolbar icon](../images/JoistSection-icon.png) Gives beams and ribs the stiffness of a timber I-joist. Flange and web have different materials, so no real rectangle has the right axial, bending, shear and torsional stiffness at once. The tool makes a rectangle of the outline and sets A, Iy, Iz, It and the shear areas one by one.

![I-joist section window](../images/JoistSectionForm.png)

## Steps

1. Select the beams or ribs in AxisVM and start **N. I-Joist Section (WIP)**.
2. Choose a joist from the list, or **build your own**: sizes, and one material each for flange and web.
3. Read EI, GA and EA on the right. Each value says whether the approval declares it or the tool calculated it.
4. Tick **with shear deformation** to turn beams into ribs. AxisVM counts shear deformation only in ribs, and in I-joists it matters.
5. Press OK. **Undo** in AxisVM takes it back.

## Good to know

- **Report...** writes the calculation with its formulas, numbers and clauses. See [Reports](reports.md).
- The toolbox brings the Finnjoist and Finnstud sizes with the values of ETA-02/0026. Check them against the approval that is valid for your project. A `joists.csv` in `%APPDATA%\NextraToolbox\data` takes the place of this list; your own joists are kept in `joists-own.csv` beside it.
- AxisVM's own timber design works with these sections for **bending** and **shear**: the tool sets the strengths so that both agree with the joist. Do not use its **lateral buckling** check (it takes a solid rectangle), and it has no bearing check. Use [I-joist check](joist-check.md).
- AxisVM has one creep factor per member. It uses that of bending; shear creeps more, so short deep joists sag a little more than AxisVM says. [I-joist check](joist-check.md) takes both.

[All tools](README.md) | [Installation](../INSTALLATION.md)
