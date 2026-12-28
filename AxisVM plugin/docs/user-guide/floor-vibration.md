# Floor vibration

![Floor vibration toolbar icon](../images/FloorVibration-icon.png) Answers one question: does the floor shake too much when somebody walks on it? AxisVM calculates the modes of the whole model; the tool turns them into velocity, acceleration and a floor performance level at every point, by EN 1995-1-1:2025 Annex E.3.

![Floor vibration window](../images/FloorVibrationForm.png)

## Who does what

| | |
|---|---|
| Your model | supports, end releases, edge hinges, columns, walls, beams. All of them count; the tool assumes none of its own |
| AxisVM | turns the load into masses, and calculates the frequencies and mode shapes |
| This tool | adds the walking person, and gives velocity, acceleration and level at every point |

After a change of the model, calculate the modes again. The analysis is linear: a support that works in compression only acts both ways.

## Steps

1. Put the load cases in permanent and variable load groups. The masses come from them, see below.
2. Select beams or domains to rate only these. Nothing selected: the whole floor. The modes are always those of the whole model.
3. Start **N. Floor Vibration (WIP)**, tick the loads that lie on the floor and press **Calculate the modes in AxisVM**. Modes that the model has already are used right away.
4. Choose the floor, the walking frequency, the damping and the level you want.
5. Look at the level, the velocity, the acceleration, or one mode shape on the 3D view. The worst point is marked.

## What you see

| Show | What it tells |
|---|---|
| Floor performance level | the answer. Green: hardly felt. Yellow: felt a little. Red: people will complain |
| Velocity | how much each point shakes after one step |
| Acceleration | how strongly it shakes when steps meet the frequency of the floor (resonance) |
| Mode 1, 2, ... | how the floor swings. Tick **Move it** and it moves |
| Deflection under 1 kN | how far each place goes down, in mm. Press the button for it first |

Under the picture are the numbers of the worst point, of the middle, or of a point that you click, each beside its limit. The diagram draws the shaking after one step, while walking, or for each walking speed. **The calculation, step by step** shows the formulas with their numbers instead.

### 1 kN on the floor

![1 kN on a load panel](../images/FloorPanels.png)

Tick where the load of 1 kN stands, and press **Deflection under 1 kN**:

| Place | |
|---|---|
| Middle of every surface | the middle of each level domain |
| Middle of every load panel | a panel has no stiffness, so its 1 kN goes to the two beams that face each other with the shortest way between them, each with its part by the lever rule. The value is how far the beams let the panel go down |
| Softest point of every beam and bay | found from the modes |

- Main beams, columns, hinges and supports of the model give way too: their movement is in the values.
- Click a row to see the load, its parts on the beams, how far each beam goes down, and what walking does at that place.
- The bending of the board between the beams is not in the value of a load panel. Add it.
- One analysis takes 40 points, the softest first. Select a part of the floor to see the others.
- The limit of 9.3.2 counts with the method *9.3.2, short*. Annex E.3 has no limit for 1 kN.

### What to do when the level is not reached

| Result | What helps |
|---|---|
| Lowest frequency too low | more stiffness (deeper joists, a shorter span), less mass |
| Velocity too large | more mass, more stiffness, more joists that move together |
| Acceleration too large | a frequency above the limit for resonance, more mass, more damping |
| 1 kN too large | more stiffness across the joists, stiffer beams under them |

## The masses

The table lists all load cases with a tick and a percent. Dead load counts 100 %. Live load on floors is ticked with 10 % (EN 1995-1-1:2025, 9.3.1.2). Live load on roofs, snow and wind do not count.

- Tick one or more live loads and type another percent where you need it.
- AxisVM does not tell which category a live load has. The first ticks follow from the load groups and names, so **look at them**.
- The tool makes the combination *Nextra floor mass* from the table. It stays in the model.
- A combination that you made yourself can be chosen instead.

## What works

| Model | |
|---|---|
| Domains | mesh them |
| Beams or ribs alone | divide them, or mesh them with 4 pieces or more: a beam with points at its ends only has no middle to look at |
| Beams with load panels | the panel brings mass, no stiffness |
| Beams with domains | both stiffnesses count |

Beams that nothing connects are rated one by one, each with its own frequency.

## This tool or Timber SLS?

| | [Timber SLS check](timber-sls.md) | Floor vibration |
|---|---|---|
| Frequency | formula for one joist or beam | modes of the whole model |
| Supports, main beams | taken as rigid | give way as in the model |
| Rule | EN 1995-1-1:2004 7.3 or 2025 9.3 | EN 1995-1-1:2025 Annex E.3 |
| Good for | plain joist floors | slabs, floors on beams that give way, unusual shapes |
| Boards on joists | raises EI | model them, for example with [Panel fasteners](panel-fasteners.md) |

## Good to know

- **Span of the floor**: the tool measures the longest beam between supports, or the widest gap between the supports of a slab. A beam that rests on another beam counts as going on. Look at the value; a longer span is on the safe side.
- Walker and receiver stand at the same point, which is on the safe side.
- In a building you need not look for the modes of a floor. Masses act up and down only, so sway hardly shows, and the tool takes the modes that move the chosen floor. When other storeys take too many modes, it calculates more by itself.
- For a large building, a model of one storey with its columns and walls is quicker.
- **Report...** writes the calculation with its formulas, numbers and clauses. See [Reports](reports.md).
- The own weight has to be in the mass once. The tool looks for self weight loads of AxisVM in the loads you ticked and tells you when the own weight is missing or counts twice. Weight that you typed as kN/m² it cannot recognise: then the hint "no self weight load" is only a question.

[All tools](README.md) | [Installation](../INSTALLATION.md)
