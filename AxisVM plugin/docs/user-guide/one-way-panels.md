# One-way load panels

![One-way load panels toolbar icon](../images/OneWayLoadPanel-icon.png) Choose how a panel spans and which beams receive its load.

![Workflow schematic](../images/one-way-panels-workflow.svg)

## Steps

1. Select load panels to convert, or closed boundary lines to make new panels, then open **One-way panels**.
2. **Which way does the floor span?** Shorter span, longer span, the panel's own x or y, an angle, or up the slope. The members at both ends of the arrow carry the load. The view at the right shows your own bays with the arrow of each panel.
3. **Edge beams:** tick *Let the edge beams carry a strip too* to add a narrow panel along each beam that runs with the span. Enter the joist spacing; each strip is half as wide.
4. Press the button and read the summary.

## Window

![One-way panels window with example data](../images/OneWayLoadPanelForm-create.png)

The picture shows example data, not a result of an analysis.

## Good to know

A member receives load when it runs square to the span, give or take the *Allowed skew* under *more options*; members inside the panel count too. Edge strips need a bay with four sides; other shapes are named in the summary.

Panels may be horizontal, sloped or vertical, but must be flat. The panel's own x follows global X in plan (horizontal along a wall), its y is at right angles to it. Use *up the slope* to span uphill whichever way the roof faces. New panels carry no load: add it in AxisVM. Converted panels keep their loads.

[Detailed implementation notes](../addons/OneWayLoadPanelAddon.md) | [All tools](README.md) | [Installation](../INSTALLATION.md)
