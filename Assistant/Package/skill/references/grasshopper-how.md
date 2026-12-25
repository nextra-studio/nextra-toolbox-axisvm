# Build the model in Grasshopper

Tab **Nextra.AxisVM**. Every input and output: `grasshopper.md` (made from the components). The chain:

```
Node, Member, Surface, From Rhino ──► Model ──► Send ──► (AxisVM: rhino_load, analyse, results_to_rhino) ──► Results
Support, Release, Section ──► into Node and Member      Point Load, Distributed Load ──► their Load input
```

With nextra.rhinogh (`gh_edit`), one beam of 6 m with 5 kN/m, checked as written:

```
## Input #DBABFF
file = Panel {text="C:/Projects/Beam.axlink.json"}
go = Boolean Toggle {v=false} "Send"
## Model #ABDBFF
ln = Line @Curve (A={0,0,3000}, B={6000,0,3000})
q = Distributed Load @Nextra.AxisVM (Case="Live", q={0,0,-5})
m = Member @Nextra.AxisVM (Curve=ln, Type="Beam", Mat="S355", Sec="IPE300", Load=q)
sl = Support @Nextra.AxisVM (X="free", Y="fix", Z="fix", XX="fix", YY="free", ZZ="fix")
n1 = Node @Nextra.AxisVM (Pt={0,0,3000}, Supp="pinned")
n2 = Node @Nextra.AxisVM (Pt={6000,0,3000}, Supp=sl)
mo = Model @Nextra.AxisVM (Elem=m+n1+n2)
s = Send @Nextra.AxisVM (Model=mo, File=file, Send=go)
## Results #B2FAB4
r = Results @Nextra.AxisVM (File=s.File, Result="line_forces", Case="Live", Value="My", Elem=m)
```

A row of beams from sliders (number, spacing, span):

```
## Input #DBABFF
span = Number Slider {v=6000, r=1000..12000, int} "Span"
gap = Number Slider {v=1500, r=300..6000, int} "Spacing"
count = Number Slider {v=5, r=1..20, int} "Number"
## Geometry #FFD6AB
ys = Series (S=0, N=gap, C=count)
pa = Construct Point (X=0, Y=ys, Z=0)
pb = Construct Point (X=span, Y=ys, Z=0)
ln = Line @Curve (A=pa, B=pb)
## Model #ABDBFF
q = Distributed Load @Nextra.AxisVM (Case="Live", q={0,0,-2})
m = Member @Nextra.AxisVM (Curve=ln, Type="Beam", Mat="GL24h", Sec="200x400", Load=q)
hold = Support @Nextra.AxisVM (X="fix", Y="fix", Z="fix", XX="fix", YY="free", ZZ="free")
na = Node @Nextra.AxisVM (Pt=pa, Supp=hold)
nb = Node @Nextra.AxisVM (Pt=pb, Supp="pinned")
mo = Model @Nextra.AxisVM (Elem=m+na+nb)
```

A frame is the same with one `Member` for each section: columns `Type="Beam", Sec="HEA200"`, the beam `Sec="IPE300"`, and `Node` with `Supp="fixed"` at the feet. Members that meet at a point are rigidly joined; `Ends="pin"` on a Member makes hinges.

After `gh_edit`: `query {scope: "gh", filter: "g12", level: "data"}` with the id of Model shows its `Report` (no Panel needed), and `query {scope: "gh", filter: "errors"}` the messages of all components.

- Coordinates and thickness are in the units of the Rhino file; sections mm; loads kN and m.
- Write paths with / in the shorthand: a \\ is read as the start of a special character.
- For you: names as text, no value lists needed. A person can also click the white boxes on a component and choose; a wire wins from that choice. Inputs that few people need stand under the bar Options on the component; they are wired by name like the others.
- A load given as a number acts downwards (3 and -3 alike); a vector is any direction. A wrong name gives an error on the component that lists the right ones.
- Simply supported on its own: one end holds X, Y, Z and XX (as `hold` above), the other is `pinned`. Two `pinned` ends let the beam spin about its axis; Model warns about it.
- `Support` and `Release` take `fix`, `free` or a stiffness for each direction. Order: X, Y, Z, XX, YY, ZZ.
- Read the `Report` output of Model before you send: it says what is missing. Set the toggle only when it is clean.
- Keep the Member component: the id of an element comes from its component and its place in the data tree. A new component, or another order of the curves, is a new element for AxisVM.
- `Results` gives one branch per element, in the order of `Elem`. Empty until `results_to_rhino` wrote the file; toggle `Read` to read again.
- A person who is new to it: the component `Start Here` places a complete example.
- `From Rhino` takes objects tagged in Rhino into the same model. `Bake` puts the model into Rhino with its attributes. Do not send the same members both ways.
