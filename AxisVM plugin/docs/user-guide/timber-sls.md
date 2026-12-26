# Timber SLS check

![Timber SLS check toolbar icon](../images/TimberSls-icon.png) Checks the deflection of timber beams and joists to EN 1995-1-1:2025 §9.2 (the same creep rules as in 2004, with the NL NA / Harff limits as default), and the vibration of timber floors to EN 1995-1-1:2025 §9.3. The vibration rules of 2004 (§7.3) can still be chosen. Floor and roof members are checked in one run, each with their own limits.

The formulas, defaults and sources are in the [EC5 SLS specification](../reference/ec5-sls-timber.md).

## Steps

1. Run a **linear static analysis** in AxisVM. For f1 from AxisVM, also run a vibration analysis.
2. Open **N. Timber SLS Check (WIP)**. The window is modeless, so you can keep selecting in AxisVM while it is open.
3. **1 Members**: select timber beams or ribs (lines or members) in AxisVM, then press **Add AxisVM selection** under *Floor* or *Roof*. To fix how a member is measured, select it in the list and press **Type: Auto / Span / Cantilever** (see below).
4. **2 Loads**: check the role (permanent / variable / ignore), group and ψ factors of each load case. They are read from the AxisVM load groups, and you can type over them. Choose the combination source:
   - *Auto* builds every SLS combination from the load groups.
   - *Existing AxisVM combinations* uses the combinations you tick.
   - *Manual* uses the roles and ψ factors in the table.
5. **3 Deflection**: per group, choose the creep model and the kdef source, and set the cantilever factor and precamber. Then pick a limit preset (NL NA / Harff, EC5 Table 7.2, AxisVM style) or type your own rows. Each row takes a relative limit (l/x), an absolute limit (mm) or both.
6. **4 Vibration (Floor)**: the 2nd generation, EN 1995-1-1:2025 §9.3, is chosen already. Fill in the floor field: width, joist spacing, transverse stiffness and loads for the mass. Every value has a dropdown of standard values and also accepts any typed value.
7. Press **Run check**. The Results tab opens and the AxisVM model is coloured by utilisation on a temporary drawing layer. The layer is removed when the window closes, or with **Clear colours**.

![Members tab](../images/TimberSlsForm-members.png)

## How a member is measured

- **Span mode**:
  - *Whole beam* (default): collinear selected lines form one beam, split into spans at supports, at columns and (option) at non-parallel connecting members.
  - *Each line*: every AxisVM line is checked on its own.
- **Type**:
  - *Auto* (default) checks every span three ways: relative to both ends (middle), relative to the left end and relative to the right end (cantilever, l_rep = factor × L). The critical one is used, and the Results tab shows which one (*Checked as*) together with all three utilisations (*Details*).
  - *Span* forces the middle check.
  - *Cantilever* forces a cantilever check, with the root found from the deflection: the end that moves least.
- **AxisVM stiffness**: AxisVM analyses timber with E_mean/(1+kdef). The add-on divides the displacements by (1 + kdef of the line) to get the instantaneous deflection, then applies creep per load case. You can switch this off on the Members tab.

## Load cases and limits

![Loads tab](../images/TimberSlsForm-loads.png)

![Deflection tab](../images/TimberSlsForm-deflection.png)

## Vibration

![Vibration tab](../images/TimberSlsForm-vibration.png)

The mass of the floor comes from the load cases: dead load 100 %, live load on floors 10 %, roof load, snow and wind 0 %. Tick other live loads in the column **Mass** on the Loads tab, and type another percent beside it. AxisVM does not tell the category of a live load, so look at the ticks once.

For slabs, floors on beams that give way and unusual shapes, use [Floor vibration](floor-vibration.md): it takes the modes of the whole model.

## Boards on the joists

![Boards on the joists](../images/BoardsOnJoists.png)

Boards that are screwed, nailed or glued to the joists make them stiffer. Press **Boards on the joists...** on the Deflection or Vibration tab, and choose a board above, below or both, with its fasteners.

- The gain in EI follows EN 1995-1-1 Annex B, with the slip of the fasteners and the width of board that works.
- Deflections go down in the ratio of EI. Vibration takes the higher EI.
- When f1 comes from AxisVM, only the share of the joists in it goes up, not that of the supports.
- Boards and fasteners creep more than joists. Tick **Deflection with the smaller gain after creep** to be on the safe side.
- Use it only when the model has the joists **without** boards, and when the joints between the boards pass on their force (glued, or on battens).

## Results

![Results tab](../images/TimberSlsForm-results.png)

- **Table**: one row per span, showing what was checked, the governing check, the combination, w, the limit, the deflection and vibration utilisations, and the status. Click a row, or a member in the view.
- **View**: members coloured by local utilisation along their length. Wheel zooms, drag pans, double-click fits.
- **Deflection build-up**: w_inst,G + w_inst,Q + w_creep,G + w_creep,Q (EC5 fig. 7.1), the precamber, the checked quantity and its limit.
- **Details**: every intermediate value, including the full vibration chain.
- **Combination**: *Governing*, or any single combination.
- **Report...**: the calculation with formulas, numbers and clauses, as PDF, LaTeX or web page: for the worst member, or for every member. See [Reports](reports.md).
- **Export CSV**: one row per span and limit row, with what was checked, kdef and its source, w, x, limit, UC, the governing row, the vibration method, f1, stiffness and response values, the achieved level, the overall UC and the status. **Copy table** copies the same table for Excel.
- **Colour AxisVM model** and **Select in AxisVM**.

The pictures show example data, not a result of an analysis.

[Detailed implementation notes](../addons/TimberSlsAddon.md) | [All tools](README.md) | [Installation](../INSTALLATION.md)
