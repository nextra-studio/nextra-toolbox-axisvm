# Checks of the scripts for assistants inside a Rhino of their own (scripts/Check-RhinoApi.ps1). Runs in Rhino's Python 3 and in
# IronPython. Phase "send" tags a small hall and sends it; phase "results" reads what AxisVM calculated for it, by Rhino object.
import io
import json
import os

import Rhino
import System
from Rhino.Geometry import Line, LineCurve, Mesh, PlaneSurface, Plane, Point, Point3d, Interval, Vector3d

log, passed, failed = None, 0, 0


def say(ok, name, more=""):
    global passed, failed
    if ok: passed += 1
    else: failed += 1
    log.write(u"%s  %s%s\n" % ("PASS" if ok else "FAIL", name, "" if ok else u"\n      " + more)); log.flush()


def call(script, **a):
    printed = []
    with io.open(script, encoding="utf-8") as f: code = f.read()
    every = "System.AppDomain.CurrentDomain.GetAssemblies()"; assert every in code   # the build under test, not the plug-in installed in this Rhino
    code = code.replace(every, "[x for x in %s if x.GetName().Name == 'AxisBridgeChecks']" % every)
    exec(compile(code.replace("print(out)", "printed.append(out)"), "axisvm_rhino", "exec"), {"args": a, "printed": printed, "__name__": "lib"})
    return printed[0]


def dialogs(doc, out, objects):
    """The three dialogs in this Rhino (.NET, not .NET Framework): they open with the object's own values and are saved as pictures."""
    from System.Drawing import Bitmap, Rectangle, Point as At
    from System.Windows.Forms import FormStartPosition
    # by reflection from the build under test: "import AxisBridge" gives the plug-in that is installed in this Rhino
    own = [x for x in System.AppDomain.CurrentDomain.GetAssemblies() if x.GetName().Name == "AxisBridgeChecks"][0]
    static = lambda name, method, *a: own.GetType(name).GetMethod(method).Invoke(None, System.Array[System.Object](a))
    for name, o in zip(("PointAttrForm", "LineAttrForm", "DomainAttrForm"), objects):
        f = None
        try:
            kind = own.GetType("AxisBridge.UI." + name); keys = [kind.GetField(k).GetValue(None) for k in ("ScalarKeys", "FamilyKeys")]
            state = static("AxisBridge.Attributes.SelectionState", "From", System.Array[Rhino.DocObjects.RhinoObject]([o]), *keys)
            f = System.Activator.CreateInstance(kind, System.Array[System.Object]([state, static("AxisBridge.Library.AxLibrary", "Load", doc), doc]))
            f.StartPosition = FormStartPosition.Manual; f.Location = At(-20000, -20000); f.Show(); f.Refresh()
            b = Bitmap(f.Width, f.Height); f.DrawToBitmap(b, Rectangle(0, 0, f.Width, f.Height)); b.Save(os.path.join(out, name + ".png"))
            says = [k.AccessibleDescription for k in f.Controls if k.GetType().Name == "AttrPicture"]; say(len(says) == 1 and bool(says[0]), "dialog " + name + " with its picture", str(says))
        except Exception as e: say(False, "dialog " + name, repr(e))
        finally:
            if f is not None: f.Dispose()


def main(script, out, phase):
    """A generator: Rhino carries out an Undo only when the step that asked for it is over, so the caller goes on at the next idle."""
    global log
    log = io.open(os.path.join(out, "api-" + phase + ".log"), "w", encoding="utf-8"); link = os.path.join(out, "Hall.axlink.json"); three = os.path.join(out, "Hall.3dm")
    doc = Rhino.RhinoDoc.ActiveDoc

    def c(**a): return call(script, **a)

    def good(name, *want, **a):
        r = c(**a); say(not r.startswith("ERROR") and all(w in r for w in want), name, r); return r

    def bad(name, *want, **a):
        r = c(**a); say(r.startswith("ERROR") and all(w in r for w in want), "refused: " + name, r)
    try:
        if phase == "send":
            if os.path.exists(link): os.remove(link)
            doc.AdjustModelUnitSystem(Rhino.UnitSystem.Millimeters, False)
            bad("send with nothing tagged", "Nothing is tagged", call="send", file=link); say(not os.path.exists(link), "and no file is made")
            P = lambda x, y, z: Point3d(x, y, z)
            add = lambda g: str(doc.Objects.Add(g))
            beam = add(LineCurve(P(0, 0, 3000), P(6000, 0, 3000))); beam2 = add(LineCurve(P(0, 4000, 3000), P(6000, 4000, 3000)))
            ends = [add(Point(P(x, y, 3000))) for x in (0, 6000) for y in (0, 4000)]; sketch = add(LineCurve(P(0, 9000, 0), P(100, 9000, 0)))
            slab = add(PlaneSurface(Plane(P(0, 10000, 3000), Vector3d.ZAxis), Interval(0, 4000), Interval(0, 3000)))
            dot = str(doc.Objects.AddTextDot("x", P(0, 0, 0))); note = add(Rhino.Geometry.PointCloud([P(0, 0, 0)]))
            good("status of a new file", "Millimeters", "nothing yet", call="status"); good("help", "tag", "results", call="help"); good("help of a type", "Release", "Example", call="help", about="Beam"); good("help of an attribute", "semi-pin", call="help", about="Ax_Release")
            h = c(call="help", about="LoadPanel"); say("Thickness" not in h, "a load panel has no thickness in the help", h)
            bad("unknown call", "tag", call="assign"); bad("unknown argument", "ids", call="tag", objects=[beam], set={}); bad("no objects", "Say which", call="tag", set={"Type": "Beam"}); bad("a wrong id", "no object", call="tag", ids=["12"], set={"Type": "Beam"})
            bad("a type that is not there", "EdgeHinge", call="tag", ids=[beam], set={"Type": "Column"}); bad("a wrong attribute", "Section", call="tag", ids=[beam], set={"Profile": "IPE300"})
            bad("an attribute of another type", "does not belong on Beam", call="tag", ids=[beam], set={"Type": "Beam", "Thickness": 200}); bad("no type", "no Type yet", call="tag", ids=[beam], set={"Section": "IPE300"})
            bad("a load without a case", "load case", call="tag", ids=[beam], set={"Type": "Beam"}, loads=[{"q": [0, 0, -5]}]); bad("a load as one number", "[x,y,z]", call="tag", ids=[beam], set={"Type": "Beam"}, loads=[{"case": "Live", "q": -5}])
            bad("a wrong release", "Release", call="tag", ids=[beam], set={"Type": "Beam", "Release": "hinged-ish"}); bad("loads in set", "Give loads with loads", call="tag", ids=[beam], set={"Type": "Beam", "DistLoad": "5"})
            bad("a point cloud", "cannot be an element", call="tag", ids=[note], set={"Type": "Beam"}); bad("a load on a truss", "cannot carry", call="tag", ids=[beam], set={"Type": "Truss"}, loads=[{"case": "Live", "q": [0, 0, -5]}])
            say("no attributes" in c(call="read", ids=[beam]), "nothing was written by the refused calls")
            good("dry run", "nothing changed", call="tag", ids=[beam], set={"Type": "Beam", "Section": "IPE300", "Material": "S355"}, dry_run=True); say("no attributes" in c(call="read", ids=[beam]), "the dry run wrote nothing")
            cat = c(call="catalog", words="hea300"); has = not cat.startswith("ERROR")
            if has: say("HEA 300" in cat, "catalogue: spaces do not matter", cat); bad("a section that is not in the catalogue", "Near it", call="tag", ids=[beam], set={"Type": "Beam", "Section": "HEA305"})
            good("two beams with a line load", "2 Beam", "Section=IPE300", "Ax_" if False else "DistLoad=LC=Live", call="tag", ids=[beam, beam2], set={"Type": "beam", "Section": "IPE300", "Material": "S355"}, loads=[{"case": "Live", "q": [0, 0, -5]}])
            good("add a point load, keep the line load", "PointLoad", "DistLoad", call="tag", ids=[beam2], loads=[{"case": "Snow", "force": [0, 0, -10], "at": 0.5}], add_loads=True)
            good("only the section of one", "IPE330", "S355", call="tag", ids=[beam2], set={"Section": "IPE330"}); say("IPE300" in c(call="read", ids=[beam]), "the other beam kept its section")
            Rhino.RhinoApp.RunScript("_Undo", False); yield; yield
            say("IPE330" not in c(call="read", ids=[beam2]), "one Undo takes it back", c(call="read", ids=[beam2]))
            good("supports", "4 Point", call="tag", ids=ends[:2], set={"Support": "0,1E10,1E10,1E10,0,1E10"}) if False else good("supports", "2 Point", call="tag", ids=ends[:2], set={"Support": "pinned"}); good("supports that slide", "2 Point", call="tag", ids=ends[2:], set={"Support": [0, 1e10, 1e10, 1e10, 0, 0]})
            good("a slab with an area load", "Shell", call="tag", ids=[slab], set={"Type": "Shell", "Material": "C30/37", "Thickness": 200, "SurfaceSupport": "20000"}, loads=[{"case": "Live", "q": [0, 0, -3]}])
            good("a combination", "1.5 Live", call="library", combinations=[{"name": "ULS 1", "type": "ULS", "terms": {"Dead": 1.35, "Live": 1.5}}]); bad("a combination of a case that is not there", "Load cases:", call="library", combinations=[{"name": "ULS 2", "terms": {"Wnd": 1.5}}])
            r = good("check", "4 points, 2 curves, 1 surface", call="check"); good("select by type", "2 objects", call="read", select="Beam"); good("status counts", "2 Beam", "1 Shell", call="status")
            # a tagged line inside a block, and a SubD: said, not passed over
            inside = Rhino.DocObjects.ObjectAttributes(); inside.SetUserString("Ax_Type", "Beam")
            defs = doc.InstanceDefinitions.Add("Truss A", "", Point3d.Origin, [LineCurve(P(0, 0, 0), P(1000, 0, 0))], [inside]); block = doc.Objects.AddInstanceObject(defs, Rhino.Geometry.Transform.Translation(0, 20000, 0))
            subd = doc.Objects.AddSubD(Rhino.Geometry.SubD.CreateFromMesh(Mesh.CreateFromPlane(Plane.WorldXY, Interval(0, 1000), Interval(30000, 31000), 2, 2))); so = doc.Objects.FindId(subd); so.Attributes.SetUserString("Ax_FEType", "Shell"); so.CommitChanges()
            r = c(call="check"); say("Truss A" in r and "ExplodeBlock" in r, "a block with tagged objects is named", r); say("SubD" in r and "ToNURBS" in r, "a SubD is named, with what to do", r)
            doc.Objects.Delete(block, True); doc.Objects.Delete(subd, True)
            dialogs(doc, out, [doc.Objects.FindId(System.Guid(i)) for i in (ends[0], beam2, slab)])
            good("send", "Sent 4 points", "rhino_load", call="send", file=link)
            with io.open(link, encoding="utf-8-sig") as f: d = json.load(f)
            line = [x for x in d["rhino"]["lines"] if x["guid"] == beam][0]; say(line["attrs"]["Ax_Section"] == "IPE300" and "q1=0,0,-5" in line["attrs"]["Ax_DistLoad"], "the file has the section and the load", json.dumps(line))
            say(any(k["name"] == "ULS 1" for k in d["rhino"]["library"]["combinations"]), "the file has the combination"); good("send again to the same file", "Sent", call="send"); yield; yield; good("clear", "1 object", call="clear", ids=[slab]); yield; undone = Rhino.RhinoApp.RunScript("_Undo", False); yield; yield
            say("Shell" in c(call="read", ids=[slab]), "Undo of clear", c(call="read", ids=[slab]) + " | " + str(undone))
            with io.open(os.path.join(out, "ids.json"), "w", encoding="utf-8") as f: f.write(u"%s" % json.dumps({"beam": beam, "beam2": beam2, "slab": slab}))
            say(doc.WriteFile(three, Rhino.FileIO.FileWriteOptions()), "saved")
        else:
            with io.open(os.path.join(out, "ids.json"), encoding="utf-8") as f: ids = json.load(f)
            good("results: what there is", "line_forces", "ULS 1", call="results"); good("My of the beam under Live = qL2/8 = 22.5", "22.5 kNm", ids["beam"], call="results", kind="line_forces", value="My", case="Live", ids=[ids["beam"]])
            r = c(call="results", kind="line_forces", value="My", ids=[ids["beam"]]); say("33.75 kNm" in r and "ULS 1" in r, "over all cases the combination governs, 1.5 x 22.5", r)
            good("the biggest of all", "reaction" if False else "kN", call="results", kind="nodal_reactions", limit=5); bad("a kind that is not there", "Kinds:", call="results", kind="moments"); bad("a value that is not there", "Use Nx", call="results", kind="line_forces", value="M"); bad("a case that is not there", "Cases:", call="results", kind="line_forces", case="Wind")
            good("status knows the results", "written", call="status")
            # results and properties as attributes
            before = os.path.join(out, "Before.axlink.json"); after = os.path.join(out, "After.axlink.json"); good("send before", "Sent", call="send", file=before); yield
            good("results on the objects", "object(s) got attributes", call="result_attributes", each_case=True); yield
            at = lambda i: dict((k, doc.Objects.FindId(System.Guid(i)).Attributes.GetUserString(k)) for k in doc.Objects.FindId(System.Guid(i)).Attributes.GetUserStrings().AllKeys)
            b = at(ids["beam"]); shown = "\n      ".join("%s = %s" % k for k in sorted(b.items())); log.write(u"      %s\n" % shown)
            near = lambda v, w, p=0.002: v is not None and abs(float(v) - w) <= abs(w) * p
            say(near(b.get("AxRes_Force_My_min_kNm"), -33.75) and b.get("AxRes_Force_My_min_from", "").startswith("ULS 1"), "My of the beam: 33.75 from ULS 1", str(b.get("AxRes_Force_My_min_kNm")))
            say(near(b.get("AxRes_Force_My_min_kNm [Live]"), -22.5), "and 22.5 under Live by itself", str(b.get("AxRes_Force_My_min_kNm [Live]")))
            say(near(b.get("AxProp_EIy_kNm2"), 210000 * 83.56e6 / 1e9, 0.005) and near(b.get("AxProp_sec_A_mm2"), 5381, 0.005) and b.get("AxProp_mat_fy_N/mm2") == "355", "EIy, A and fy of IPE300 in S355", shown)
            s = at(ids["slab"]); say(any(k.startswith("AxRes_SurfForce_mx_max") for k in s) and s.get("AxProp_thickness_mm") == "200", "the slab has its surface forces and thickness", str(sorted(s)[:12]))
            say("Ax_Section" in b and "AxRes_" not in c(call="check"), "the structural attributes are still there"); good("send after", "Sent", call="send", file=after); yield
            def content(p):
                with io.open(p, encoding="utf-8-sig") as f: d = json.load(f)["rhino"]
                return dict((k, d[k]) for k in ("points", "lines", "surfaces") if k in d)
            say(content(before) == content(after) and content(after).get("lines"), "results on the objects change nothing in what is sent")
            good("only My of one kind on one object", "1 object", call="result_attributes", ids=[ids["beam"]], kinds=["line_forces"], values=["My"], properties=False); b = at(ids["beam"])
            say("AxRes_Force_My_min_kNm" in b and not any(k.startswith("AxProp_") or "_Nx_" in k for k in b), "older ones are replaced", str(sorted(b)))
            bad("a value that is not there", "Use", call="result_attributes", values=["M"]); bad("a case that is not there", "Cases:", call="result_attributes", cases=["Wind"]); yield
            good("taken off again", "cleared", call="result_attributes", remove=True); b = at(ids["beam"]); say("Ax_Section" in b and not any(k.startswith(("AxRes_", "AxProp_")) for k in b), "nothing is left but the structural attributes", str(sorted(b)))
            Rhino.RhinoApp.RunScript("_Undo", False); yield; yield; say("AxRes_Force_My_min_kNm" in at(ids["beam"]), "one Undo brings them back"); Rhino.RhinoApp.RunScript("-_AxResultAttributes", False); yield
    except Exception as e: say(False, "stopped", repr(e))
    except System.Exception as e: say(False, "stopped", str(e))
    log.write(u"RESULT passed %d failed %d\n" % (passed, failed)); log.close(); doc.Modified = False
    with io.open(os.path.join(out, "rhino.done"), "w") as f: f.write(u"%d" % failed)
