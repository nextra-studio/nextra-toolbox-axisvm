"""Model trials in Rhino and Grasshopper: an assistant gets the skill and nextra.rhinogh, and a question in an engineer's words, in a
Rhino of its own. What counts is what stands in Rhino, on the canvas or in the link file afterwards, not what the assistant says.
Usage: trial_rhino.py <bench folder> <out folder> [--model haiku,gpt-6-luna] [--only name,name] [--times 1]     (bench folder: Check-Siblings.ps1 -BenchOnly)
One question after another, each on a fresh file."""
import argparse, json, os, re, shutil, sys, time
sys.stdout.reconfigure(encoding='utf-8'); sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from rhinobench import RHINOGH, RhinoBench, REPO
from talk import talk
ap = argparse.ArgumentParser(); [ap.add_argument(x) for x in ('bench', 'out')]
ap.add_argument('--model', default='haiku'); ap.add_argument('--only', default=''); ap.add_argument('--times', type=int, default=1); a = ap.parse_args()
out = os.path.abspath(a.out); os.makedirs(out, exist_ok=True); shutil.rmtree(os.path.join(out, 'skill'), ignore_errors=True); LINK = os.path.join(out, 'Hall.axlink.json').replace('\\', '/')
LIB = {n: os.path.join(REPO, 'Assistant', 'Package', 'scripts', n + '.py').replace('\\', '/') for n in ('axisvm_toolbox', 'axisvm_rhino')}
# the scripts are not installed in the user's folder for a test: in this copy of the skill their names are paths
plug = shutil.copytree(os.path.join(REPO, 'Assistant', 'Package', 'skill'), os.path.join(out, 'skill'), dirs_exist_ok=True)
for d, _, files in os.walk(plug):
    for f in files:
        if f.endswith('.md'):
            p = os.path.join(d, f); t = open(p, encoding='utf-8').read()
            for n, full in LIB.items(): t = t.replace('lib: "%s"' % n, 'lib: "%s"' % full)
            open(p, 'w', encoding='utf-8', newline='\n').write(t)
HALL = '''import Rhino, System
import Rhino.Geometry as G
d = Rhino.RhinoDoc.ActiveDoc
for o in list(d.Objects): d.Objects.Delete(o, True)
for t in list(d.Strings.GetEntryNames("AxisBridge") or []): d.Strings.Delete("AxisBridge", t)
def layer(n):
    i = d.Layers.FindByFullPath(n, -1); return i if i >= 0 else d.Layers.Add(n, System.Drawing.Color.Black)
def add(n, g):
    x = Rhino.DocObjects.ObjectAttributes(); x.LayerIndex = layer(n); return d.Objects.Add(g, x)
P = G.Point3d; H = 4000
for x in (0, 6000):
    for y in (0, 5000): add("Columns", G.LineCurve(P(x, y, 0), P(x, y, H))); add("Feet", G.Point(P(x, y, 0)))
for y in (0, 5000): add("Beams", G.LineCurve(P(0, y, H), P(6000, y, H)))
add("Floor", G.NurbsSurface.CreateFromCorners(P(10000, 0, 0), P(15000, 0, 0), P(15000, 4000, 0), P(10000, 4000, 0)).ToBrep())
print("ready")'''
READ = '''import Rhino, json
d = Rhino.RhinoDoc.ActiveDoc; r = []
for o in d.Objects:
    s = o.Attributes.GetUserStrings(); r.append([d.Layers[o.Attributes.LayerIndex].Name, dict((k, s[k]) for k in s.AllKeys)])
print("DATA" + json.dumps(r) + "END")'''


def on(rows, layer, n, **want):
    """Every object of the layer has these values (regular expressions; a load is looked for in every load attribute)."""
    mine = [r[1] for r in rows if r[0] == layer]; bad = []
    if len(mine) != n: bad.append('%d objects on %s' % (len(mine), layer))
    for m in mine:
        loads = ' | '.join(v for k, v in m.items() if 'Load' in k and k != 'Ax_LoadTargets')
        for k, w in want.items():
            have = loads if k.startswith('load') else m.get('Ax_' + k, '')
            if not re.search(w, have, re.I): bad.append('%s: %s is "%s"' % (layer, k, have))
    return bad


def model(text, members, nodes):
    """The Model component on the canvas: its first report line, and no error anywhere."""
    m = re.search(r'(\d+) nodes?, (\d+) members?', text); bad = [] if m else ['no report of Model on the canvas']
    if m and (int(m.group(2)) != members or int(m.group(1)) < nodes): bad.append('the model holds ' + m.group(0))
    return bad + (['an error on the canvas'] if re.search(r'\berrors?\b\s*[:=]\s*[1-9"\[]|\bERR\b', text) else [])


def sent():
    if not os.path.exists(LINK): return None
    j = json.load(open(LINK, encoding='utf-8-sig')); return j.get('rhino', j)


BEAM = dict(Type='Beam|Rib', Section='IPE ?300', Material='S ?355', Release='pin|1E10')
TRIALS = [
    ('beams', 'The lines on the layer Beams are steel beams, IPE 300 in S355, hinged at both ends. They carry a live load of 5 kN/m. Prepare them for AxisVM.',
     lambda s: on(s['rows'], 'Beams', 2, load='LC=Live.*-5', **BEAM)),
    ('feet', 'Make the points on the layer Feet hinged supports for AxisVM, that hold all three directions.', lambda s: on(s['rows'], 'Feet', 4, Support=r'pinned|1E10,1E10,1E10,0')),
    ('floor', 'The surface on the layer Floor is a concrete slab of 200 mm, C30/37. Put 1.5 kN/m2 dead and 3 kN/m2 live load on it, for AxisVM.',
     lambda s: on(s['rows'], 'Floor', 1, Thickness='^200', Material='C30/37', load1='LC=Dead[^|]*-1.5', load2='LC=Live[^|]*-3') + on(s['rows'], 'Beams', 2, Section='^$')),
    ('hall', 'Send the steel frame (layers Columns and Beams, supports on Feet, not the floor) to AxisVM with the file %s. Columns HEA200, beams IPE300, all S355, fixed at the feet, 8 kN/m live load on the beams. Add the combination 1.35 dead + 1.5 live.' % LINK,
     lambda s: ['nothing was sent'] if not s['sent'] else ([] if len(s['sent']['lines']) == 6 and not s['sent'].get('domains') else ['sent: %d lines, %d surfaces' % (len(s['sent']['lines']), len(s['sent'].get('domains') or []))])
     + on(s['rows'], 'Columns', 4, Section='HEA ?200', Material='S ?355') + on(s['rows'], 'Feet', 4, Support='fixed|1E10,1E10,1E10,1E10,1E10,1E10') + on(s['rows'], 'Beams', 2, load='LC=Live.*-8')
     + ([] if any({round(t['factor'], 2) for t in c['terms']} == {1.35, 1.5} for c in s['sent']['library']['combinations']) else ['the combination is missing'])),
    ('portal', 'Build a steel portal frame in Grasshopper with the Nextra.AxisVM components: span 8 m, height 4 m, columns HEA200, beam IPE300, S355, fixed feet, 10 kN/m live load on the beam. Get it ready to send to AxisVM, but do not send it.',
     lambda s: model(s['canvas'], 3, 2) + ([] if re.search(r'HEA ?200', s['canvas']) and re.search(r'IPE ?300', s['canvas']) else ['the sections are not there']) + (['it was sent'] if s['sent'] else [])),
    ('sliders', 'In Grasshopper, with the Nextra.AxisVM components: a row of timber beams GL24h, 200 x 400 mm, simply supported, 2 kN/m live load. The span (6 m), the spacing (1.5 m) and the number of beams (5) must be sliders. End with the Model component.',
     lambda s: model(s['canvas'], 5, 10) + ([] if len(re.findall(r'Slider', s['canvas'])) >= 3 else ['fewer than three sliders']) + ([] if re.search(r'GL ?24h', s['canvas'], re.I) else ['no GL24h'])),
]
if a.only: TRIALS = [t for t in TRIALS if t[0] in a.only.split(',')]
with RhinoBench(a.bench) as b:
    server = {'nextra-rhinogh': {'command': 'node', 'args': [RHINOGH], 'env': {**b.env, 'NEXTRA_NO_AUTOLOG': '1'}}}
    for one in a.model.split(','):
        good, tries, start = 0, 0, time.time()
        for name, question, verdict in TRIALS * a.times:
            if 'ready' not in b.call('run', code=HALL): sys.exit('the file could not be prepared')
            b.call('gh_edit', new=True, ops='x = Panel {text="empty"}'); [os.remove(p) for p in (LINK,) if os.path.exists(p)]; t0 = time.time(); tries += 1
            log, calls, wrong, final = talk(one, question, plug, server)
            got = re.search(r'DATA(.*?)END', b.call('run', code=READ), re.S); canvas = b.call('query', scope='gh', level='data', limit=400) + '\nLIST ' + b.call('query', scope='gh', level='list', limit=400)
            s = {'rows': json.loads(got.group(1)) if got else [], 'canvas': canvas, 'sent': sent()}
            try: bad = verdict(s)
            except Exception as x: bad = ['%s: %s' % (type(x).__name__, x)]
            good += not bad; open(os.path.join(out, '%s-%s-%d.txt' % (one, name, tries)), 'w', encoding='utf-8').write('QUESTION ' + question + '\n' + '\n'.join(log) + '\n\nAFTER ' + json.dumps(s['rows'])[:4000] + '\n' + canvas[:6000] + '\n' + '; '.join(bad))
            print('%s  %-8s %-14s %d calls, %d refused, %.0f s%s\n      %s' % ('LOOK' if bad else 'PASS', name, one, calls, wrong, time.time() - t0, '  -- ' + '; '.join(bad)[:400] if bad else '', final.replace('\n', ' ')[:200]), flush=True)
        print('%s: %d of %d as expected, %.0f s; the logs are in %s. Read them, also the good ones.' % (one, good, tries, time.time() - start, out), flush=True)
