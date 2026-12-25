# Load panel tools

![Load panel tools toolbar icon](../images/LoadPanelTools-icon.png) Convert panels and domains, split panels, or merge adjacent panels.

![Workflow schematic](../images/panel-tools-workflow.svg)

## Steps

1. Select the load panels, slabs and lines, then open **Load panel tools**. Each choice says what your selection allows.
2. Choose:
   - **Panel to domain:** a load panel becomes a slab.
   - **Domain to panel:** a slab becomes a load panel.
   - **Split:** cuts panels along lines. Select the panels and the cutting lines.
   - **Merge:** joins neighbouring panels.
3. For the two conversions, choose whether the original is deleted.
4. The view at the right shows your selection. Press the button and read the summary; it names every panel that was skipped and why.

## Window

![Load panel tools window with example data](../images/LoadPanelToolsForm.png)

The picture shows example data, not a result of an analysis.

## Good to know

A new slab gets the thickness and material that the window names; change them afterwards. Cutting lines must run from edge to edge. Merging needs panels in one plane that share an edge, with the same settings and the same loads. The shared edge then no longer receives load; its line stays. Loads move along with a conversion, a split or a merge.

[Detailed implementation notes](../addons/LoadPanelToolsAddon.md) | [All tools](README.md) | [Installation](../INSTALLATION.md)
