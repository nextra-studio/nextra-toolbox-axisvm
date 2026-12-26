# Connection check

![Connection check toolbar icon](../images/ConnectionCheck-icon.png) Designs a timber joint by Eurocode 5, with the forces of the model or your own, and shows it in 3D with every fastener.

![Connection check window](../images/ConnectionCheckForm.png)

## Steps

1. Select the node of the joint, or the members that meet there, and start **N. Connection Check (WIP)**. Nothing selected: enter sizes and forces yourself.
2. Choose the **kind** of joint and the edition of **Eurocode 5**. The second generation (EN 1995-1-1:2025) is set at the start; 2004 with A1 and A2 stays available. Start values that fit the sizes are filled in.
3. Check which member **brings the load** and which **receives it**.
4. Change fasteners, numbers, angles and distances. **Smallest allowed distances** fills in the least the code allows, pre-drilled or not.
5. Read the checks and the distances. The colour of a fastener shows how far it is used.

## Kinds of joint

| Joint | Kinds |
|---|---|
| Beam to beam or post | screws at an angle, screws or nails straight into the end, joist hanger, steel angles, steel plate in a slot, mortise and tenon |
| Resting | bearing of both members, notch at the support, screws against uplift |
| Strut or rafter | one or two notches (step joint), with screws or a bolt that hold the strut; sloped and turned members, valley and hip rafters |
| Several members | crossing side by side; two, three, four or more members on through bolts at any angle |
| Along each other | screws straight, at an angle or crossed |
| In line | splice with a plate inside, plates outside, or timber on both sides |
| Foot of a stud | hold-down |

## Forces in two directions

Every combination is checked with its shear V, axial force N and the force **sideways** at the same time.

| Kind | What takes the force sideways |
|---|---|
| Screws at an angle, screws along each other | all screws in shear, together with the force along them |
| Crossing side by side | the bolts, screws or nails are pulled, together with their shear |
| Resting, screws into the end | the same fasteners; the directions are added as they act |
| Strut in a notch | only the holding screws or bolts. They also take a pull and a force across the strut; pressure in the notch is not counted in their favour |
| Hanger, angles, plate, hold-down | the steel part, by the value **sideways** of its approval, with the sum of squares. Without the value the check stays open |
| Tenon, splices, several members on bolts | not designed for it: the check stays open, or the window says so |

A small force sideways, up to about 5 % of the others, is left out for steel parts and tenons.

## The two editions

- Both editions give different results. The window, the report and the assistant name the one that was used.
- The second generation has service classes 1 to 4. Class 4 has the values of the old class 3, so class 3 of a model is taken as 4, and the window says so.
- A single bolt or screw counts half in the second generation. Use two where you can.
- A member that several fasteners pull towards its end is also checked for the wood around the whole group: row, block and plug shear by 11.5 of the second generation, and what is left of its section. The 2004 edition has block and plug shear for steel plates only, Annex A. The number of fasteners that counts in a row, n_ef, comes on top in both.
- Splitting across the grain is strict near the end of a member. The gain for several rows above each other, k_con of (11.59), is left out, which is on the safe side. Fasteners that reach 0.7 of the depth from the loaded edge need no such check; the window gives the distance.
- Where the list has no core diameter or steel strength of a screw, the second generation has general values. The window names what was assumed.
- Splitting of the receiving member counts for one joint alone. Joists that hang on it close to each other, or a joint near its end, lower it: enter **To the next joint**, **Joints in the row** and **To its end**.
- Some formulas could not be read with certainty in our copy of the second generation. Compare them with yours: mode c of (11.14) and the notch factor (8.79) are taken in their form of 2004, k_z (11.109) as the smaller of the printed form and that of DIN EN 1995-1-1/NA:2013, n_ef of nails (Table 11.10) as the smaller of two readings, compression at an angle by (8.19) for solid timber and glulam and by (8.20) for LVL. The report names them too.
- National choices of the second generation are not in the tool: it uses the recommended values.

## Good to know

- **Report...** writes the calculation with its formulas, numbers and clauses. See [Reports](reports.md).
- **Open** means that a value is missing, mostly one from the approval of the product: withdrawal, head and tension strength of a screw, or the load of a hanger. Type it in; the tool never guesses it.
- Load cases outside permanent and variable load groups are left out, and the window names them.
- Other members at the same node are not added to what the receiving member carries. The window says when there are some.
- Not checked: steel plates and welds themselves, moments, torsion, tension in a tenon, and rolling shear around more than two pulled fasteners in a row along the grain (11.6.1(7)).

[All tools](README.md) | [Installation](../INSTALLATION.md)
