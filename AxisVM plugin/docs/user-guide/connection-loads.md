# Connection load extractor

![Connection load extractor toolbar icon](../images/ConnectionLoadExtractor-icon.png) Find critical member-end loads and keep the full concurrent force/moment vector.

![Workflow schematic](../images/connection-loads-workflow.svg)

## Steps

1. Run the analysis. Select the beams and ribs, and the nodes when you need only the ends at a joint. Without nodes, both ends are read. Then open **Connection loads**.
2. **Which load combinations?** Tick them, and choose linear or nonlinear results.
3. **In which directions?** Member axes or global axes. You can change this later without reading again. The view at the right shows your selection and the axes.
4. Press the button. The result window has a summary, a table for each force and moment, all values, and the checks. Every governing row has its combination and all six values that act together.
5. Export to CSV, copy a table, or show a row in AxisVM. The window stays open while you work in AxisVM.

## Window

![Connection loads window with example data](../images/ConnectionLoadExtractorForm.png)

![Result window with example data](../images/ConnectionLoadResultForm.png)

The picture shows example data, not a result of an analysis.

## Good to know

The loads are the forces each member puts on its end node. The largest and smallest value is searched for each force and moment on its own; the other five in the row come from the same combination, so never put maxima of different rows together. Nothing in the model changes, only the selection when you show a row. A slab or another member at the node may load the joint too: see the checks.

[Detailed implementation notes](../addons/ConnectionLoadExtractorAddon.md) | [All tools](README.md) | [Installation](../INSTALLATION.md)
