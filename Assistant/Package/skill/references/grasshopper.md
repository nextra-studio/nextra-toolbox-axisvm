# Grasshopper components (tab Nextra.AxisVM)

Made from the components themselves; do not edit. In front of each input and output: its short name on the canvas.

## 0 Start

### Start Here

Puts a complete example on the canvas: a floor on four columns, from the geometry to the results of AxisVM.

In:


Out:
- `Help` Help (Text list): What to do next.

## 1 Elements

### From Rhino

Elements from Rhino objects that were tagged with AxPoint, AxLine or AxDomain.

In:
- `Obj` Objects (Guid list, optional): Rhino object ids. Leave empty for every tagged object in the file.
- `Read` Read (Boolean, optional): Change this to read again after you changed attributes in Rhino.

Out:
- `Elem` Elements (Generic Data list): Go into Model.

### Member

A beam, rib, truss, spring or link on a line, an arc or a polyline.

In:
- `Curve` Curve (Curve): The axis. Local x runs from its start to its end.
- `Type` Type (Text): Beam, Rib, Truss, Spring, RigidLink, NodeLink, EdgeHinge, Simple.
- `Mat` Material (Text, optional): Name in the AxisVM catalogue, for example S355, C30/37 or GL24h.
- `Sec` Section (Generic Data, optional): A profile name (IPE300), a rectangle in mm (300x500), or the output of Section.
- `Ends` Release (Text, optional): fix, pin, semi-pin, or the output of Release. Leave empty for rigid ends.
- `Load` Loads (Generic Data list, optional): Point Load and Distributed Load.
- `LZ` Local z (Vector, optional): Direction of local z. Leave empty for AxisVM's own.
- `Ecc` Eccentricity (Vector, optional): Offset of the axis, in the units of the model.
- `Supp` Support (Text, optional): A support along the line (per metre): fixed, pinned, roller-z, or the output of Support.
- `More` More (Text list, optional): Other attributes as Ax_Key=value, for example Ax_Stiffness=1000,1000,1000,0,0,0 for a spring.

Out:
- `Elem` Element (Generic Data): Goes into Model.

### Node

A node with a support, loads, or both.

In:
- `Pt` Point (Point): Where the node is.
- `Supp` Support (Text, optional): fixed, pinned, roller-z, or the output of Support. Leave empty for no support.
- `Load` Loads (Generic Data list, optional): Point Load.
- `More` More (Text list, optional): Other attributes as Ax_Key=value, for example Ax_Parts=Frame A.

Out:
- `Elem` Element (Generic Data): Goes into Model.

### Surface

A shell, plate or membrane, or a load panel, on a planar surface, a polysurface or a mesh.

In:
- `Srf` Surface (Geometry): A surface, polysurface or mesh. Each flat face becomes one domain.
- `Type` Type (Text): Shell, Plate, Membrane, LoadPanel, OneWayLoadPanel.
- `Mat` Material (Text, optional): Name in the AxisVM catalogue, for example C30/37. Not for load panels.
- `t` Thickness (Number, optional): In the units of the model. Not for load panels.
- `Load` Loads (Generic Data list, optional): Distributed Load (per area), or Point Load with a Point.
- `Found` Foundation (Text, optional): Elastic foundation in kN/m/m²: kz, or kx,ky,kz.
- `Span` Span (Text, optional): One-way load panel: auto (shorter span), autolong, x, y, z, or a direction as x,y,z.
- `To` Load targets (Generic Data list, optional): Two-way load panel: the elements that receive its load. Leave empty for all.
- `More` More (Text list, optional): Other attributes as Ax_Key=value.

Out:
- `Elem` Element (Generic Data): Goes into Model.

## 2 Attributes

### Edit Element

Shows what an element holds, and changes or adds attributes.

In:
- `Elem` Element (Generic Data): Any element.
- `Set` Set (Text list, optional): Ax_Key=value. An empty value removes the attribute. For example Ax_Section=IPE360.

Out:
- `Elem` Element (Generic Data): With the changes.
- `Geo` Geometry (Geometry): Its geometry.
- `Keys` Keys (Text list): Attributes.
- `Val` Values (Text list): Their values.
- `Id` Id (Text): The id AxisVM and the results know it by.

### Material

Choose a material once and wire it to many members and surfaces.

In:
- `Name` Name (Text): Name in AxisVM, for example S 355, C30/37 or GL 24h. Or choose it on the component.

Out:
- `Mat` Material (Text): For Member and Surface.

### Profile

Choose a profile of the AxisVM catalogue once and wire it to many members. For your own dimensions use Section.

In:
- `Name` Name (Text): Name in AxisVM (IPE 300), or a rectangle in mm (300x500). Or choose it on the component.

Out:
- `Sec` Section (Generic Data): For Member.

### Release

End releases of a member, different at both ends if you like.

In:
- `Start` Start (Text): The start of the curve: fix, pin (free to bend about y and z), semi-pin (1 kNm/rad), or six values x,y,z,xx,yy,zz as fix, free or a stiffness.
- `End` End (Text): The end of the curve: fix, pin (free to bend about y and z), semi-pin (1 kNm/rad), or six values x,y,z,xx,yy,zz as fix, free or a stiffness.

Out:
- `Ends` Release (Text): For Member.

### Section

A cross-section by its dimensions. For a profile of the catalogue use Profile, or choose it on Member.

In:
- `Shape` Shape (Text): Rectangle, Circle, Pipe or RectHollow.
- `H` Height (Number): Height, or the diameter of a circle or pipe [mm].
- `B` Width (Number, optional): Width of a rectangle [mm].
- `T` Wall (Number, optional): Wall thickness of a hollow section [mm].
- `Name` Name (Text, optional): Leave empty to name it by its size.

Out:
- `Sec` Section (Generic Data): For Member.

### Spring Stiffness

The stiffness of a member of the type Spring, in each direction.

In:
- `X` X (Text): Along X in kN/m: a number, fix or free.
- `Y` Y (Text): Along Y in kN/m: a number, fix or free.
- `Z` Z (Text): Along Z in kN/m: a number, fix or free.
- `XX` XX (Text): About X in kNm/rad: a number, fix or free.
- `YY` YY (Text): About Y in kNm/rad: a number, fix or free.
- `ZZ` ZZ (Text): About Z in kNm/rad: a number, fix or free.

Out:
- `K` Stiffness (Text): For the input More of a Member of the type Spring.

### Support

A support by direction: fix, free, or a stiffness.

In:
- `X` X (Text): Movement along X: fix, free, or a stiffness in kN/m (per metre when the support is on a line).
- `Y` Y (Text): Movement along Y: fix, free, or a stiffness in kN/m (per metre when the support is on a line).
- `Z` Z (Text): Movement along Z: fix, free, or a stiffness in kN/m (per metre when the support is on a line).
- `XX` XX (Text): Rotation about X: fix, free, or a stiffness in kNm/rad (per metre when the support is on a line).
- `YY` YY (Text): Rotation about Y: fix, free, or a stiffness in kNm/rad (per metre when the support is on a line).
- `ZZ` ZZ (Text): Rotation about Z: fix, free, or a stiffness in kNm/rad (per metre when the support is on a line).

Out:
- `Supp` Support (Text): For Node, or for Member (a line support).

## 3 Loads

### Combination

A load combination.

In:
- `Name` Name (Text): Name in AxisVM.
- `Type` Type (Text): ULS, SLSChar, SLSFreq, SLSQuasi or Other.
- `Cases` Cases (Text list): Load cases.
- `Fact` Factors (Number list): One factor per case.

Out:
- `Comb` Combination (Generic Data): For Model.

### Distributed Load

A load per metre on a member, or per square metre on a surface.

In:
- `Case` Case (Text): Load case. It is made in AxisVM when it does not exist.
- `q` Load (Generic Data): kN/m on a member, kN/m² on a surface. A number is so much downwards, 3 and -3 alike; a vector x,y,z is any direction.
- `q2` Load at the end (Generic Data, optional): On a member, a number or a vector as q: leave empty for the same load everywhere.
- `x1` From (Number): On a member: 0 is the start, 1 the end.
- `x2` To (Number): On a member.
- `Dir` System (Text): Global, Local, or Projected (surfaces only: per m² of the plan, such as snow).

Out:
- `Load` Load (Generic Data): For Member or Surface.

### Load Case

The name of a load case, to wire to many loads at once.

In:
- `Name` Name (Text): Any name. AxisVM makes the case when it does not exist.

Out:
- `Case` Case (Text): For Point Load, Distributed Load and Combination.

### Point Load

A force and a moment at one place. On a node, on a member (Position), or on a surface (Point).

In:
- `Case` Case (Text): Load case. It is made in AxisVM when it does not exist.
- `F` Force (Generic Data, optional): kN. A number is so much downwards, 3 and -3 alike; a vector x,y,z is any direction.
- `M` Moment (Vector, optional): kNm.
- `x` Position (Number): On a member: 0 is the start, 1 the end.
- `P` Point (Point, optional): On a surface: where it stands.
- `Dir` System (Text): Global or Local (members only).

Out:
- `Load` Load (Generic Data): For Node, Member or Surface.

## 4 Model

### Bake

Puts the model into Rhino with its attributes, as if it was tagged with AxPoint, AxLine and AxDomain. Baking again replaces the same objects.

In:
- `Model` Model (Generic Data): From Model.
- `Layer` Layer (Text): Parent layer.
- `Bake` Bake (Boolean): Connect a button.

Out:
- `Obj` Objects (Generic Data list): The Rhino object ids.

### Model

Puts all elements together. Materials, sections and load cases are collected from them.

In:
- `Elem` Elements (Generic Data tree): Node, Member, Surface and From Rhino. Any tree; it is read as one list.
- `Cases` Load cases (Text list, optional): Only to set their order, or to add a case without loads.
- `Comb` Combinations (Generic Data list, optional): Load combinations.

Out:
- `Model` Model (Generic Data): For Send and Bake.
- `Report` Report (Text list): What the model holds, and what needs attention.

### Send

Writes the model to the link file that N. Rhino Import reads in AxisVM. The second time, AxisVM changes only what is different.

In:
- `Model` Model (Generic Data): From Model.
- `File` File (Text, optional): The link file; the name ends in .axlink.json. Leave empty to put it next to the Grasshopper file.
- `Send` Send (Boolean): Connect a button to send once, or a toggle to send every change.

Out:
- `File` File (Text): The link file. Open it once in AxisVM with N. Rhino Import.
- `Report` Report (Text): What was sent.

## 5 Results

### Results

Reads the results AxisVM sent (N. Results, Send to Rhino). One branch per element.

In:
- `File` File (Text): The file ending in .axresults.json, or the link file it belongs to (the output of Send).
- `Result` Result (Text): displacements, line_displacements, line_forces, line_stresses, nodal_reactions, line_reactions, surface_reactions, edge_hinges, springs, gaps, links, surface_forces, surface_stresses, surface_strains.
- `Case` Case (Text, optional): Load case or combination. max or min: the largest or smallest of all. Leave empty for the first.
- `Value` Value (Text, optional): For example My, Rz, eZ or mx. Leave empty for the first.
- `Elem` Elements (Generic Data list, optional): Only these elements, one branch each in the same order. Leave empty for all.
- `Place` Place (Text, optional): Only this place, for surface stresses: top, middle or bottom.
- `Read` Read (Boolean, optional): Change this to read the file again.

Out:
- `Val` Values (Number tree): One branch per element.
- `Pt` Points (Point tree): Where each value is.
- `Place` Places (Text tree): On the element: x = 1.2 m, top, centre.
- `Name` Names (Text tree): AxisVM element of each branch, with type, section and material.
- `Gov` Governing (Text tree): For max and min: the load case each value comes from.
- `Range` Range (Domain): Smallest and largest value.
- `Info` About (Text list): What is shown, its unit and axes, and warnings.
