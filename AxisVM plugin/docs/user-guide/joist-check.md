# I-joist check

![I-joist check toolbar icon](../images/JoistCheck-icon.png) Checks I-joists for every combination of the model: bending, shear, bearing, lateral buckling of the flange, and deflection.

![I-joist check window](../images/JoistCheckForm.png)

## Steps

1. Give the members a joist with [I-joist section](joist-section.md). Put the load cases in **permanent and variable load groups**, and run the linear analysis.
2. Select the joists and start **N. I-Joist Check (WIP)**.
3. Choose the method:
   - **Approval**: the resistances of the ETA in the joist table.
   - **Eurocode 5, 2nd generation**: from flange and web, by EN 1995-1-1:2025.
4. Give the distance of the points that hold the flange sideways, the support lengths, and web stiffeners.
5. Choose a span to see each check, and where along the joist it is used most.

## Good to know

- **Report...** writes the calculation with its formulas, numbers and clauses. See [Reports](reports.md).
- With no ULS combinations in the model, they are made by EN 1990 (6.10).
- The deflection is calculated from the moments and shear forces of the model, because bending and shear creep differently in an I-joist.
- AxisVM gives a mean shear force per mesh piece of a rib. The tool brings back the value at the support; for that, a rib needs **4 pieces or more**.
- A check that says **open** misses a value in the table.
- Not checked: web holes, notches, fire, and loads hung from the lower flange.

[All tools](README.md) | [Installation](../INSTALLATION.md)
