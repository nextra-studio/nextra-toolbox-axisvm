# Grasshopper components

Tab **Nextra.AxisVM** in Grasshopper for Rhino 8. Build a model for AxisVM on the canvas, send it, and get the results back on the same canvas. What you make here is the same as what the [Rhino commands](rhino-commands.md) make, so both can go into one model.

It comes with the Rhino plug-in from the Package Manager. With the ZIP, drag `NextraAxisVM.Grasshopper.gha` from the `Rhino` folder onto the canvas; keep `Newtonsoft.Json.dll` beside it.

## Why this, when AxisVM has a Grasshopper plug-in of its own?

AxisVM's own Grasshopper plug-in is a good choice when you want to script AxisVM in detail. This toolbox started from another wish: **a direct link between Rhino and AxisVM, without building a script for every project.**

- **Rhino first.** Most models are drawn in Rhino. Here you select lines and surfaces, choose a section or a support, and send. No Grasshopper file is needed. A canvas that describes a whole building object by object soon becomes long.
- **Attributes, not objects.** The section, the support and the loads are written on the Rhino object itself, as readable text such as `Ax_Section = IPE300`. You see them in Properties, filter by them, and copy them along with the object. There is no chain of objects to open to find out what is inside.
- **The same words in Grasshopper.** The components came later, to stay easy to read: one component for members, one for surfaces, one for nodes, with lists to choose from. They write the same attributes, so a Rhino model and a Grasshopper model can go into one AxisVM model.
- **Both ways.** The link updates only what changed, brings changes from AxisVM back, and shows the results on the Rhino model.

| You want to | Use |
|---|---|
| Send a model that is drawn in Rhino | the [Rhino commands](rhino-commands.md) |
| Vary a design with sliders and see the forces | the components on this page |
| Control AxisVM itself in detail from Grasshopper | AxisVM's own Grasshopper plug-in |

They can be installed side by side.

## Start here

Place the component **Start Here** (tab Nextra.AxisVM, first group) and click **Place the example**. A complete model stands on the canvas: a floor on four columns. Change it, or set your own geometry.

## Choose, or wire

![The lists that open on Member and Node](../images/grasshopper-lists.png)

You need not remember any name. Click a white box on a component and choose: the type, the material, the section, the support.

- Materials and sections come from the catalogue of your AxisVM once you have used **N. Rhino Import > To Rhino > Export the lists**. Before that there is a short list of common ones.
- **Options** opens the inputs that you need less often, such as end releases, eccentricity and foundation.
- A wire always wins: the box of that input disappears while a wire is connected.
- **Type a value...** in a list takes any other name, such as `300x500`. **Put this list on the canvas** makes a value list that you can wire to many components.
- **Material**, **Profile** and **Load Case** are for one choice that many components share. **Support** has presets; there and in **Spring Stiffness** you can also give a stiffness of your own in each direction.
- A load given as a number acts downwards: 3 and -3 are the same. For another direction give a vector.

## The chain

```
Node, Member, Surface, From Rhino  >  Model  >  Send  >  AxisVM  >  Results
```

1. **Member** for curves, **Surface** for slabs, walls and load panels, **Node** for points. Choose on the component, or wire a name of AxisVM: `IPE300`, `300x500`, `S355`, `C30/37`.
2. **Support**, **Release** and **Section** go into those; **Point Load** and **Distributed Load** into their input `Load`.
3. **Model** checks everything. Read its report before you send.
4. **Send** writes the link file (`.axlink.json`). In AxisVM open **N. Rhino Import**, tab Live link, and load it.
5. Change something and send again: AxisVM rebuilds only what changed.
6. After the analysis choose **Send to Rhino** in **N. Results** (or ask an assistant for `results_to_rhino`). **Results** gives the values in one branch per element, in the order of your elements.

**Properties** reads what AxisVM has for every member: EA, EI and GA, the section (A, Iy, W, ...) and the material (E, G, strengths). Name a value at the input `Value`, or take them all; the output `Names` lists them. **Section Data** does the same for one section or material. Both read the file of **Results** and need no analysis, only **Send to Rhino** in AxisVM.

**From Rhino** takes objects that were tagged with AxPoint, AxLine or AxDomain into the model. **Bake** puts the model into Rhino with all its attributes.

## Example

![A floor on four columns: geometry, elements, loads, model and send, results](../images/grasshopper-example.png)

**Start Here** places it for you. The file [Toolbox-example.gh](../../../Rhino/AxisGrasshopper/Example/Toolbox-example.gh) is also in the `Rhino` folder of the ZIP: a floor of 6 × 5 m on four columns.

1. Use a Rhino file in millimetres, and save the Grasshopper file in a folder of your own.
2. Press the button **Send**. The link file is made beside the Grasshopper file.
3. In AxisVM: **Rhino Import**, choose that link file, load, mesh and analyse. Then **Results > Send to Rhino**.
4. Recompute the canvas. The moments of the four beams stand in the last panel. By hand: the live load is 3 kN/m² × 30 m² = 90 kN, so each column carries 22.5 kN of it.
5. Right-click Columns, Beams, Floor or Column feet to set your own geometry.

## Good to know

- Coordinates and thicknesses are in the units of the Rhino file, sections in mm, loads in kN and m. In a vector, down is a negative z.
- The identity of an element is its component and its place in the data tree. Keep the component and the order of the curves, and AxisVM updates; replace them, and it makes new elements.
- A wrong name gives an error on the component, with the right names.
- Do not send the same member from Grasshopper and from Rhino.

Every input and output: [reference](../../../Assistant/Package/skill/references/grasshopper.md).

[All tools](README.md) | [Installation](../INSTALLATION.md)
