# End pin assign

![End pin assign toolbar icon](../images/EndPinAssign-icon.png) Apply rotational hinges or semi-rigid releases at the free ends of selected chains.

![Workflow schematic](../images/end-pins-workflow.svg)

## Steps

1. Select the beams or ribs, then open **End pins**. Lines that run on in one direction count as one member.
2. **How is the end connected?** Hinge, or Spring with a rotational stiffness in kNm/rad.
3. **Which ends?** Both ends, Start only or End only. The view at the right shows your own members, with a ring at every end that gets the release.
4. **Remove old releases first** (on by default): every selected member becomes fixed at both ends before the new release is set. Off: existing releases stay, only the chosen ends change.
5. Press the button and read the summary.

## Window

![End pins window with example data](../images/EndPinAssignForm.png)

The picture shows example data, not a result of an analysis.

## More options

- **Released bending:** both axes, local y only or local z only. Local y is the strong axis of an upright section: bending under vertical load. The other axis keeps the release it has, or becomes fixed when *Remove old releases first* is on.
- **Also release torsion:** at one end of each member; at both ends it would spin freely.
- **Point all lines of a member the same way** (on by default): turns the local x axis where needed, so start and end are clear.
- **Look at members that are not selected too:** an end that runs on straight into another member then gets no release.
- **Largest bend:** up to this bend, two lines are one member.

## Good to know

Releases of translations are never changed. Branched and closed runs do not always have a clear start and end; the summary says so. With *Remove old releases first*, the reset covers the whole selection: joints inside a run, the end that was not chosen, and ends that run on into another member. Lines that are not selected never change. The view is refreshed after the run, so the new release symbols show at once.

[Detailed implementation notes](../addons/EndPinAssignAddon.md) | [All tools](README.md) | [Installation](../INSTALLATION.md)
