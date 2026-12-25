# Section modifier

![Section modifier toolbar icon](../images/SectionModifier-icon.png) Set the width and/or depth of rectangular member sections.

![Workflow schematic](../images/section-modifier-workflow.svg)

## Steps

1. Select rectangular beams, ribs or trusses, or their members, then open **Section size**.
2. Enter the new width, the new depth or both, in millimetres. Leave a field empty to keep what each member has.
3. The view at the right shows your own members with the new size. Press the button and read the summary.

## Window

![Section size window with example data](../images/SectionModifierForm.png)

The picture shows example data, not a result of an analysis.

## Good to know

Only rectangular sections are changed; a line with another shape is left alone and named in the notes. The size is read from the section itself, not from its name. Material, eccentricity, end releases and loads stay. A tapered member gets the new size at both ends. The new size makes old results wrong: analyse again.

[Detailed implementation notes](../addons/SectionModifierAddon.md) | [All tools](README.md) | [Installation](../INSTALLATION.md)
