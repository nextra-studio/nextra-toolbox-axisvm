# I-joist section

![I-joist section toolbar icon](../images/JoistSection-icon.png) Gives beams and ribs the stiffness of a timber I-joist. Flange and web have different materials, so no real rectangle has the right axial, bending, shear and torsional stiffness at once. The tool makes a rectangle of the outline and sets A, Iy, Iz, It and the shear areas one by one.

![I-joist section window](../images/JoistSectionForm.png)

## Steps

1. Select the beams or ribs in AxisVM and start **N. I-Joist Section (WIP)**.
2. Choose a joist from the list, or **build your own**: width and thickness of the flange, depth, web thickness, and **one material for the flange and another for the web**. The lists hold the timber, LVL and boards that AxisVM and the toolbox know. Its name is made from what you choose; you can type another.
3. Read EI, GA and EA on the right. Each value says whether the approval declares it or the tool calculated it.
4. Tick **with shear deformation** to turn beams into ribs. AxisVM counts shear deformation only in ribs, and in I-joists it matters.
5. Press OK. **Undo** in AxisVM takes it back.

## How one section can stand for two materials

An AxisVM member has one material and one section. An I-joist has two materials. So the tool fixes one value and fits the others to it:

1. **One base: E of the flange.** The material gets it as E. G is 600 N/mm² in every case.
2. **The section is fitted.** Each value of the section is the real stiffness of the joist, divided by that E or G. AxisVM multiplies them again and gets the real stiffness back.

| The joist has | AxisVM gets | FJI 58x300, E = 13 800 N/mm² |
|---|---|---|
| EI, strong axis | Iy = EI / E | 1057 kNm² → 7659 cm⁴ |
| EI, weak axis | Iz = EI / E | 17.5 kNm² → 127 cm⁴ |
| EA | A = EA / E | 58 912 kN → 42.7 cm² |
| GA of the web | shear area = GA / G | 4860 kN → 81 cm² |
| GIt | It = GIt / G | 0.717 kNm² → 119 cm⁴ |

So the **stiffness is right, but the single values are not those of the real joist**. The shear area is larger than the web, because the web of OSB has a higher G than the 600 N/mm² of the material. Do not calculate a stress from A or Iy by hand: use [I-joist check](joist-check.md).

EI of a joist you build is E x I of both flanges plus E x I of the web. The weight comes from both densities. The density of the material is set so that density x A is the real mass per metre.

## The name

The section and its material get a name that tells what is in it:

| Name | Read it as |
|---|---|
| `FJI58x300_LVL_OSB` | joist of the table, 58 mm wide, 300 mm deep, flange LVL, web OSB |
| `I58x300-39-10_KertoS_OSB3` | your own: 58 x 300 mm, flange 39 mm, web 10 mm, flange Kerto-S, web OSB/3 |

[I-joist check](joist-check.md) reads this name, so keep it.

## Good to know

- **Report...** writes the calculation with its formulas, numbers and clauses. See [Reports](reports.md).
- The toolbox brings the Finnjoist and Finnstud sizes with the values of ETA-02/0026. Check them against the approval that is valid for your project. A `joists.csv` in `%APPDATA%\NextraToolbox\data` takes the place of this list; your own joists are kept in `joists-own.csv` beside it.
- AxisVM's own timber design works with these sections for **bending** and **shear**: the tool sets the strengths so that both agree with the joist. Do not use its **lateral buckling** check (it takes a solid rectangle), and it has no bearing check. Use [I-joist check](joist-check.md).
- AxisVM has one creep factor per member. It uses that of bending; shear creeps more, so short deep joists sag a little more than AxisVM says. [I-joist check](joist-check.md) takes both.

[All tools](README.md) | [Installation](../INSTALLATION.md)
