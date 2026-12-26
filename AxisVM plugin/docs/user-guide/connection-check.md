# Connection check

![Connection check toolbar icon](../images/ConnectionCheck-icon.png) Designs a timber joint by Eurocode 5, with the forces of the model or your own, and shows it in 3D with every fastener.

![Connection check window](../images/ConnectionCheckForm.png)

## Steps

1. Select the node of the joint, or the members that meet there, and start **N. Connection Check (WIP)**. Nothing selected: enter sizes and forces yourself.
2. Choose the **kind** of joint and the edition of **Eurocode 5**. The second generation (EN 1995-1-1:2025) is set at the start; 2004 with A1 and A2 stays available. Start values that fit the sizes are filled in.
3. Check which member **brings the load** and which **receives it**.
4. Change fasteners, numbers, angles and distances. **Smallest allowed distances** fills in the least the code allows, pre-drilled or not.
5. Read the checks and the distances. The colour of a fastener shows how far it is used.

## What the fields mean

| Field | What it does |
|---|---|
| Brings the load, receives it | the first member hangs on, rests on or pushes against the second. The second is loaded across its grain and can split |
| Slope, turned in plan | the angles of a rafter or a hip. The picture shows them |
| Service class, load duration | wood is weaker when it is wet and under long loads. The duration comes from the load case; with your own forces you choose it |
| Fastener | one of the list, or your own with the values of its approval |
| Side by side, rows | how many. More in a row along the grain count less than their number (n_ef) |
| Angle to level | screws at 45° are pulled instead of bent: much stiffer and stronger |
| Pre-drilled | allows smaller distances |

### Reading the result

| Use | Meaning |
|---|---|
| below 90 %, green | strong enough |
| 90 to 100 %, orange | just enough |
| above 100 %, red | too weak: more or larger fasteners, or another kind |
| open | a value is missing. This is not a pass |

A joint is done when all checks **and** all distances are fine. If only splitting is too high, more fasteners do not help: put them further from the loaded edge, or use a kind that lies on top.

## Kinds of joint

| Joint | Kinds |
|---|---|
| Beam to beam or post | screws at an angle, screws or nails straight into the end, joist hanger, steel angles, steel plate in a slot, mortise and tenon |
| Resting | bearing of both members, notch at the support, screws against uplift |
| Strut or rafter | one or two notches (step joint), with screws or a bolt that hold the strut; sloped and turned members, valley and hip rafters |
| Several members | crossing side by side; two, three, four or more members on through bolts at any angle |
| Angled butt joint | two members end to end at any angle: ridge, slanting splice, knee, with screws across the cut |
| Steel plates, any angle | beam to post with moment, knee, gusset, splice, truss node: one plate in the middle, two in slots, or one on each side |
| Along each other | screws straight, at an angle or crossed |
| In line | splice with a plate inside, plates outside, or timber on both sides |
| Foot of a stud | hold-down |
| Foot of a post | post base: a plate in a slot or plates on both sides |

Without a model, **Start with** fills in a whole joint for steel plates and butt joints: a beam or two beams on a post, a brace, a truss node, a ridge, a knee. Then change sizes and forces.

## Steel plates, any angle

Members that lie in one plane, at any angle, on flat steel plates, with N, V and moment.

1. Select the node and choose **Steel plates, any angle**. Sizes, angles and forces come from the model. Without a node, enter the members yourself. The columns N, V and M are there for **Own values**; with the forces of the model, the arrows show those of the governing combination.
2. Choose the **plates**: one in the middle, two in slots, or one on each side. Outside plates need bolts and members of the same width.
3. **At the joint** says how each member meets the others: it ends before the joint, ends behind it, or runs through. At most one can go past the joint; it takes what all others bring. When all end before it, as in a truss node, their forces have to be in balance.
4. **Group** gives one member its own fasteners, such as 3 x 2. Empty: those of the joint.

N, V and M act at the point where the axes meet. The tool moves them to the middle of each group. The moment there is different, because the shear force adds to it.

| Part | Checks |
|---|---|
| Fasteners | the most loaded one at its own angle to the grain, each row with the number that counts, all distances |
| Wood | splitting, shear between the columns of fasteners, row, block and plug shear, the section that the holes and slots leave |
| Plate | bearing, block tearing, every straight cut each 10° and along every member, the cut through the holes, the strip at the last fasteners, buckling, distances of the holes |

- The rows go as far apart as the members allow at the start. That carries a moment best and keeps the wood from splitting.
- With two plates in slots every fastener has four shear planes. The lowest mode of the outer planes and of the inner ones are added, which is on the safe side.
- The stiffness of each group for turning, K_φ, is under the picture. Use it for a spring at the end of the beam.
- A member that runs through needs the forces beside the joint for the check of its section at the holes. They come from the model; with own values the window says that it is left out.
- Not checked: welds, bent plates, forces out of the plane of the plates, pressure where members touch, slip of the bolts in their holes.

## Angled butt joint

![Two rafters end to end at a ridge](../images/ConnectionCheckButtRidge.png)

Two members that end on each other, with long screws across the cut. The tool takes the cut halfway between the two directions; tick **Upright cut** for a plumb cut.

| Screws | Good for |
|---|---|
| Straight across | steep joints, where the screws stand at 30° or more to the grain of both members |
| At an angle | a force along the cut that always acts the same way. **Screws the other way** turns them around |
| Crossed pairs | a force that changes its direction, and shallow joints |

- Pressure goes from wood to wood. The tool checks it at its angle to the grain, without friction.
- A moment is taken only while the cut stays pressed, or while all rows of screws are pulled. Otherwise the check stays open: take steel plates.
- Screws at less than 30° to the grain are refused. In a very shallow joint the end distances often cannot be kept; the window shows which one is too small.

## Post base

![Post on a steel foot](../images/ConnectionCheckBase.png)

A post on a steel plate in a slot (dowels or bolts) or between two plates (bolts).

| Force | What takes it |
|---|---|
| Pressure, **Stands on the base plate** ticked | the end grain on the base plate. Enter the size of the plate if it is smaller than the post |
| Pressure, not ticked | the fasteners, and the plates below the post. They can buckle, so enter the **pressure** the foot takes |
| Pull | the fasteners, and the foot with its anchors: enter the **pull** it takes |
| Level force | the fasteners with their lever to the underside of the post, and the foot with its anchors: enter the **level force** it takes |

Without the values of the foot these checks stay open. Pull and level force on the foot are added up. The foot counts as a hinge: when the model holds the post against turning there, the moment is shown as an open check. The steel, welds, anchors and the concrete are not checked.

## Sloped and turned members

![Rafter with screws at an angle, sloped and turned in plan](../images/ConnectionCheckSlant.png)

Screws at an angle through a rafter or a hip are checked at their real points: length in both members, distance to the slanting end and to the sides of a post, and how deep they reach against splitting. When single screws press a turned end against the other member, it wants to slide along the face; that force is checked too. Crossed pairs avoid it.

## Forces in two directions

Every combination is checked with its shear V, axial force N and the force **sideways** at the same time.

| Kind | What takes the force sideways |
|---|---|
| Screws at an angle, screws along each other | all screws in shear, together with the force along them |
| Crossing side by side | the bolts, screws or nails are pulled, together with their shear |
| Resting, screws into the end | the same fasteners; the directions are added as they act |
| Strut in a notch | only the holding screws or bolts. They also take a pull and a force across the strut; pressure in the notch is not counted in their favour |
| Angled butt joint | the screws, together with the force along them |
| Post base | not the fasteners: the check stays open. Turn the foot or hold the post in another way |
| Hanger, angles, plate, hold-down | the steel part, by the value **sideways** of its approval, with the sum of squares. Without the value the check stays open |
| Tenon, splices, several members on bolts, steel plates at any angle | not designed for it: the check stays open, or the window says so |

A small force sideways, up to about 5 % of the others, is left out for steel parts and tenons. The pressure on a post base is not counted among the others.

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
- Not checked: welds, torsion, moments (only **Steel plates, any angle** has them, and **Angled butt joint** while the cut stays pressed), and tension in a tenon.
- Rolling shear around more than two pulled fasteners in a row along the grain, 11.6.1(7) of the second generation: the code gives no formula. The window names the area, so that you can compare it with the value of your wood.

[All tools](README.md) | [Installation](../INSTALLATION.md)
