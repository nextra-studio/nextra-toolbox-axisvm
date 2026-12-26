# I-joist check

![I-joist check toolbar icon](../images/JoistCheck-icon.png) Checks I-joists for every combination of the model: bending, shear, bearing, lateral buckling of the flange, and deflection.

![I-joist check window](../images/JoistCheckForm.png)

## Steps

1. Give the members a joist with [I-joist section](joist-section.md). Put the load cases in **permanent and variable load groups**, and run the linear analysis.
2. Select the joists and start **N. I-Joist Check (WIP)**.
3. Look at **Which joist?** Each section of the members has the joist that the tool found, and how it was found. Choose another one in the list if it is wrong.
4. Choose the method:
   - **Eurocode 5, 2nd generation** (first choice): from flange and web, by EN 1995-1-1:2025. Works for every joist, also your own.
   - **Approval**: the resistances of the ETA in the joist table. Only for joists of the table.
5. Give the distance of the points that hold the flange sideways, the support lengths, and web stiffeners.
6. Choose a span to see each check, and where along the joist it is used most.

## How the tool finds the joist

The section in AxisVM is a rectangle with fitted values, so the check needs to know the real joist: flange, web and materials. It looks in this order and stops at the first that fits:

1. Your own choice for this section, made earlier in this model.
2. The **name**: `FJI58x300_LVL_OSB` is a joist of the table. The older names of the toolbox work too.
3. The **sizes and materials in the name**: `I58x300-39-10_KertoS_OSB3` is enough to build the joist again, also on another PC. Sizes alone are enough if only one joist of the table has them.
4. The **size and the stiffness**: only one joist of the table has this width, depth and EI.

Nothing fits? Then the line says **not known**, and the members with it are not checked until you:

- choose a joist in the list. Those of the same size come first, or
- take **Choose or build...**: the list of all joists, or your own with a material for the flange and one for the web, or
- take **Leave out** for members that are no I-joists.

![Choose or build the joist](../images/JoistChooseForm.png)

OSB/3 and OSB/4 are built in, with the values of EN 12369-1. Plywood or another board: add it to `materials.csv` in `%APPDATA%\NextraToolbox\data`.

The tool keeps your choice on this PC, for this model. If EI in the model and EI of the chosen joist differ by more than 2 %, it says so: the forces come from the model, the resistance from the joist.

## What is checked by Eurocode 5

| Check | How |
|---|---|
| Bending | the tension and the compression flange, and the edge of the web. The moment is shared by EI, with the values at once and at the end of the life |
| Shear | the web, and the glue line between web and flange |
| Bearing | the reaction against the value of the approval for this support length. Eurocode 5 has no rule for the web over a support, so a joist you built yourself shows **open** here: ask its maker for the value. |
| Lateral buckling | the compression flange as a column between the points that hold it |
| Deflection | bending and shear, at once and at the end, each part with its own creep factor |

## Good to know

- **Report...** writes the calculation with its formulas, numbers and clauses. See [Reports](reports.md).
- With no ULS combinations in the model, they are made by EN 1990 (6.10).
- The deflection is calculated from the moments and shear forces of the model, because bending and shear creep differently in an I-joist.
- AxisVM gives a mean shear force per mesh piece of a rib. The tool brings back the value at the support; for that, a rib needs **4 pieces or more**.
- A check that says **open** misses a value in the table.
- Not checked: web holes, notches, fire, and loads hung from the lower flange.

[All tools](README.md) | [Installation](../INSTALLATION.md)
