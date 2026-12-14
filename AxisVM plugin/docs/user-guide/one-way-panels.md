# One-way load panels

![One-way load panels toolbar icon](../images/OneWayLoadPanel-icon.png) Choose how a panel spans and which beams receive its load.

![Workflow schematic](../images/one-way-panels-workflow.svg)

## Steps

1. Select existing load panels to convert, or select closed boundary lines to create new panels. Open N. One-Way Load Panel.
2. Choose Auto - shorter span, Auto - longer span, the panel's local x or y, an angle from local x, or Up slope / wall. Auto follows the bay edges, including rotated, sloped and vertical bays.
3. Choose whether to split edge strips (off by default) and enter the joist spacing in millimetres; each strip is half that wide. Check the diagram: blue supports receive the centre load; orange edge beams receive the strips.
4. Set the angle tolerance for receiving members. Press Create or Convert and read the report.

## Dialog

![One-way load panels dialog with example data](../images/OneWayLoadPanelForm-create.png)

The screenshot is an offline preview with synthetic inputs. It is not a model-analysis result.

## Existing behavior to know

The direction is the span direction. Receiving beams run at 90 degrees plus/minus the tolerance to it, including eligible interior beams. Edge strips require a suitable four-sided bay; unsupported shapes are reported or fall back according to the existing builder.

Panels may be horizontal, sloped or vertical, but must be flat. Local x follows global X in plan (horizontal along a wall); local y is at right angles to it. Use Up slope / wall to span uphill whichever way the roof faces. New panels carry no load; add loads in AxisVM. Converted panels keep their loads.

[Detailed implementation notes](../addons/OneWayLoadPanelAddon.md) ? [All tools](README.md) ? [Installation](../INSTALLATION.md)
