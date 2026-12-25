"""One picture of everything the toolbox does: Rhino and Grasshopper on one side, AxisVM on the other, assistants below.

    python "AxisVM plugin/docs/videos/overview.py" --raw FOLDER OUT.jpg        FOLDER: the pictures of Capture-Films.ps1 and Capture-RhinoFilms.ps1"""
import base64, io, os, subprocess, sys, tempfile
from PIL import Image
import hero
IMAGES = os.path.join(hero.HERE, "..", "images"); EDGE = r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"
def data(im): b = io.BytesIO(); im.save(b, "PNG"); return "data:image/png;base64," + base64.b64encode(b.getvalue()).decode()
def file(n): return data(Image.open(os.path.join(IMAGES, n)))
def cut(raw, scene, step): im = hero.cut(hero.picture(raw, scene, step)); im.thumbnail((1000, 800)); return data(im)
def tool(icon, name, text): return f'<div class=t><img src="{file(f"icons/{icon}@4x.png")}"><div><b>{name}</b><span>{text}</span></div></div>'
def page(raw):
    gh = Image.open(os.path.join(IMAGES, "grasshopper-example.png")).convert("RGB").crop((540, 250, 1340, 561))   # members, model and send, large enough to read
    return f"""<!doctype html><meta charset=utf-8><style>
*{{box-sizing:border-box;margin:0}}body{{width:1920px;height:1160px;background:#f3f6fa;font-family:'Segoe UI';color:#18202c;padding:44px 48px}}
h1{{font-size:50px;letter-spacing:-.02em}}h1 small{{font-size:26px;font-weight:400;color:#627082;margin-left:22px;letter-spacing:0}}
.row{{display:grid;grid-template-columns:560px 150px 1fr;margin-top:26px;height:790px}}.card{{background:#fff;border-radius:22px;box-shadow:0 0 0 1px #dfe5ec,0 12px 30px #1e2c3e14;padding:26px 28px;overflow:hidden;position:relative}}
h2{{font-size:32px;margin-bottom:4px}}p{{font-size:21px;color:#4c5a6c;line-height:1.35}}.pic{{display:block;object-fit:contain}}
.arrows{{display:flex;flex-direction:column;justify-content:center;gap:70px;text-align:center;font-size:19px;font-weight:600;color:#0f6cbd;padding:0 10px}}.arrows svg{{display:block;margin:0 auto 8px}}
.tools{{display:grid;grid-template-columns:1fr 1fr;gap:15px 22px;margin-top:20px}}.t{{display:flex;gap:16px;align-items:center}}.t img{{width:58px;height:58px;image-rendering:auto}}.t b{{display:block;font-size:22px}}.t span{{font-size:18px;color:#627082;line-height:1.25;display:block}}
.res{{display:flex;gap:10px;margin-top:8px;height:290px;align-items:center;justify-content:space-around}}.res img{{height:290px;max-width:530px}}
.ai{{margin-top:22px;display:grid;grid-template-columns:auto 1fr auto;gap:34px;align-items:center;padding:20px 28px;height:168px}}.ask{{display:flex;flex-wrap:wrap;gap:12px}}.ask span{{background:#eaf2fb;border-radius:20px;padding:9px 18px;font-size:19px}}
</style><h1>Nextra Toolbox for AxisVM<small>One model in Rhino, Grasshopper and AxisVM</small></h1>
<div class=row><div class=card><h2>Rhino</h2><p>Sections, supports, hinges and loads on your own geometry. Results in colour on the same objects.</p><img class=pic src="{cut(raw, "rhino-visualize", "snow")}" style="width:420px;height:300px;margin:8px auto">
<h2>Grasshopper</h2><p>Choose on the component, send, get the results back.</p><img src="{data(gh)}" style="width:504px;height:196px;object-fit:cover;object-position:60% 25%;border-radius:12px;margin-top:12px;box-shadow:0 0 0 1px #dfe5ec"></div>
<div class=arrows><div><svg width=120 height=44><path d="M4 22H100M84 6l18 16-18 16" fill=none stroke=#0f6cbd stroke-width=7 stroke-linecap=round stroke-linejoin=round /></svg>Model, sections, loads</div><div><svg width=120 height=44><path d="M116 22H20M36 6L18 22l18 16" fill=none stroke=#0f6cbd stroke-width=7 stroke-linecap=round stroke-linejoin=round /></svg>Changes and results</div></div>
<div class=card><h2>AxisVM</h2><p>Ten tools in the add-on menu, for AxisVM X8 and AxisVM 2027.</p><div class=tools>
{tool("RhinoImport", "Rhino import", "Load, update, or send changes back")}{tool("OneWayLoadPanel", "One-way load panels", "Floors, sloped roofs and walls")}
{tool("LoadPanelTools", "Load panel tools", "Convert, split and merge")}{tool("EndPinAssign", "End pin assign", "Hinges and semi-rigid ends")}
{tool("SectionModifier", "Section modifier", "Width and depth of many members")}{tool("ReactionTransfer", "Reaction transfer", "Reactions become loads elsewhere")}
{tool("ConnectionLoadExtractor", "Connection loads", "Forces that act together")}{tool("TimberSls", "Timber SLS check", "Deflection and vibration (WIP)")}
{tool("Results", "Results", "Every result in a table and in 3D (WIP)")}{tool("Assistant", "Assistant link", "For Claude, ChatGPT and others (WIP)")}</div>
<div class=res><img class=pic src="{cut(raw, "one-way-create", "moment")}"><img class=pic src="{cut(raw, "rhino-import", "deflection")}"></div></div></div>
<div class="card ai"><div><h2>AI assistants</h2><p>Ask in your own words.</p></div><div class=ask><span>“Load Hall.axlink.json, but tell me first what changes.”</span><span>“Hinge both ends of all beams at level 3.6.”</span><span>“Give me the governing loads for this connection.”</span><span>“Bring the results back to Rhino.”</span></div><p style="text-align:right">Free<br><b style="color:#0f6cbd">nextra.studio</b></p></div>"""
if __name__ == "__main__":
    a = sys.argv[1:]; raw = a[a.index("--raw") + 1]; target = [x for i, x in enumerate(a) if x != "--raw" and (i == 0 or a[i - 1] != "--raw")][0]
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as t:
        f = os.path.join(t, "page.html"); open(f, "w", encoding="utf-8").write(page(raw)); shot = os.path.join(t, "page.png")
        subprocess.run([EDGE, "--headless=new", "--disable-gpu", "--hide-scrollbars", f"--user-data-dir={t}\\profile", "--window-size=1920,1160", f"--screenshot={shot}", "file:///" + f.replace("\\", "/")], check=True, capture_output=True, timeout=60)
        Image.open(shot).convert("RGB").save(target, quality=90)
