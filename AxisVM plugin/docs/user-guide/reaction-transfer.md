# Reaction transfer

![Reaction transfer toolbar icon](../images/ReactionTransfer-icon.png) Transfer selected support reactions into a target model as nodal point loads.

![Workflow schematic](../images/reaction-transfer-workflow.svg)

## Steps

1. Run the analysis of the upper model. Select its supports, and the members you want to take along, then open **Reaction transfer**.
2. **Where should they go?** *A new model* is a copy with only what you selected. *An existing model* gets the loads added, with a backup first. Choose the file.
3. **Which results?** Linear, nonlinear, or an envelope of one component (largest or smallest).
4. The view at the right shows the reactions as arrows. Press the button and read the summary.

## Window

![Reaction transfer window with example data](../images/ReactionTransferForm.png)

The picture shows example data, not a result of an analysis.

## More options

- **Keep the supports in the new model:** untick to leave them out of the copy.
- **Same node within:** a node of the existing model this close is used; otherwise a new one is made.

## Good to know

AxisVM ends with the target model open. The first model is saved before it is left. Each load case stays its own; an envelope goes into the load case *Transferred Reactions (Env)*. AxisVM gives a reaction as the force on the support, so a load down in the upper model is a load down in the lower one. AxisVM allows no loads in a self-weight case: its reactions are left out, and the summary counts them.

[Detailed implementation notes](../addons/ReactionTransferAddon.md) | [All tools](README.md) | [Installation](../INSTALLATION.md)
