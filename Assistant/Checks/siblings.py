"""The scripts and the skill together with nextra.rhinogh and nextra.axisvm, live, each through its own MCP server.
Usage: siblings.py <server.exe> <Stage.exe> <bench folder> <out folder>   (scripts/Check-Siblings.ps1 builds what it needs)
It starts its own Rhino and its own AxisVM, puts nothing into the folders of those programs and writes nothing to their memory."""
import json, os, re, shutil, subprocess, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); sys.stdout.reconfigure(encoding='utf-8')
from rhinobench import Node, RhinoBench, REPO
exe, stage, bench, out = [os.path.abspath(x) for x in sys.argv[1:5]]
os.environ.update(NEXTRA_TOOLBOX_EXE=exe, NEXTRA_NO_AUTOLOG='1')
P = os.path.join(REPO, 'Assistant', 'Package'); LIB = {n: os.path.join(P, 'scripts', n + '.py') for n in ('axisvm_toolbox', 'axisvm_rhino')}; AXISVM = os.path.join(os.path.dirname(REPO), 'AxisVM', 'plugin', 'nextra-axisvm', 'server', 'index.js')
passed = failed = 0


def check(name, text, *want, never=()):
    global passed, failed
    ok = all(w in text for w in want) and not any(n in text for n in never); passed += ok; failed += not ok
    print(('PASS  ' if ok else 'FAIL  ') + name + ('' if ok else '\n' + text[:1800]), flush=True); return text


def stage_run(link, folder):
    p = subprocess.Popen([stage, link, folder], stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True, encoding='utf-8')
    for line in p.stdout:
        if line.startswith('READY'): return p, line.split()[1]
        if line.startswith('FAILED'): raise RuntimeError(line)
    raise RuntimeError('AxisVM did not start')


link = os.path.join(out, 'Canvas', 'Beam.axlink.json').replace('\\', '/'); shutil.rmtree(os.path.dirname(link), ignore_errors=True); os.makedirs(os.path.dirname(link))
print('== nextra.rhinogh'); recipe = open(os.path.join(P, 'skill', 'references', 'grasshopper-how.md'), encoding='utf-8').read().split('```')[3].strip()
with RhinoBench(bench) as b:
    r = check('the canvas of the skill, as written', b.call('gh_edit', new=True, ops=recipe.replace('C:/Projects/Beam.axlink.json', link)), '11/11 lines applied'); ids = dict(re.findall(r'(\w+)=(g\d+)', r))
    check('send from the canvas', b.call('gh_edit', ops='%s {v=true}' % ids['go']), 'ok'); check('the link file is there', str(os.path.exists(link)), 'True'); b.call('gh_edit', ops='%s {v=false}' % ids['go'])
    row = open(os.path.join(P, 'skill', 'references', 'grasshopper-how.md'), encoding='utf-8').read().split('```')[5].strip()
    lib = lambda **a: b.call('run', lib=LIB['axisvm_rhino'], args=a)
    r = b.call('run', code='import Rhino\nd=Rhino.RhinoDoc.ActiveDoc\nprint(d.Objects.AddLine(Rhino.Geometry.Point3d(0,9000,0), Rhino.Geometry.Point3d(5000,9000,0)))'); gid = re.search(r'[0-9a-f]{8}-[0-9a-f-]{27}', r).group(0)
    check('tag by script', lib(call='tag', ids=[gid], set={'Type': 'Beam', 'Section': 'IPE300', 'Material': 'S355'}, loads=[{'case': 'Live', 'q': [0, 0, -2]}]), 'Tagged 1 object')
    r = b.call('query', filter='type:curve'); hs = re.findall(r'\br\d+\b', r); check('the short handle of nextra.rhinogh works too', lib(call='read', ids=hs[-1:]) if hs else r, 'IPE300'); check('a wrong id is explained', lib(call='read', ids=['nothing']), 'an id looks like'); check('undo of nextra.rhinogh takes it back', b.call('undo') and lib(call='read', ids=[gid]), never=['IPE300'])
    check('the toolbox without an AxisVM says what to do', b.call('run', lib=LIB['axisvm_toolbox'], args={'call': 'help', 'tool': 'rhino_load'}), 'dry_run')

    print('== nextra.axisvm, and back', flush=True); p, pid = stage_run(link, os.path.dirname(link)); p.stdin.write('close-start\n'); p.stdin.flush(); p.stdout.readline()   # an undo by nextra.axisvm fails in AxisVM while its start window is open
    try:
        os.environ['NEXTRA_AXISVM'] = pid; os.environ['NEXTRA_OUTSIDE'] = '1'; n = Node(['node', AXISVM], {'NEXTRA_AXISVM_PID': pid})
        try:
            tool = lambda t, **a: n.call('run', lib=LIB['axisvm_toolbox'], args={'call': 'run', 'tool': t, 'args': a, 'axisvm': pid})
            check('nextra.axisvm is on this AxisVM', n.call('query', filter='type:beam'), 'IPE')
            check('status by script', n.call('run', lib=LIB['axisvm_toolbox'], args={'call': 'status', 'axisvm': pid}), 'Live'); check('help by script', n.call('run', lib=LIB['axisvm_toolbox'], args={'call': 'help', 'tool': 'results'}), 'kind')
            check('a tool as a call works too', n.call('run', lib=LIB['axisvm_toolbox'], args={'call': 'results', 'kind': 'line_forces', 'case': 'Live', 'axisvm': pid}), '22.5'); check('and so does one line', n.call('run', lib=LIB['axisvm_toolbox'], args={'call': 'run', 'tool': 'results kind=line_forces case=Live', 'axisvm': pid}), '22.5'); check('results: qL2/8', tool('results', kind='line_forces', case='Live'), '22.5')
            check('both agree on My', n.call('query', scope='results', case='Live', kind='forces', filter='type:beam'), '22.5')
            check('an edit by nextra.axisvm', n.call('edit', ops='set l1 sec=IPE 400'), 'ok'); check('is seen by the toolbox', tool('find'), 'IPE 400'); c = re.search(r'(c\d+) Nextra edit', n.call('undo', list=True)); check('its undo back to the edit, past the reading since', n.call('undo', checkpoint=c.group(1)) if c else 'no edit in the list', never=['no edit', 'ERROR']); check('and undone', tool('find'), 'IPE 300')
            check('hinges by the toolbox', tool('end_pins', lines=[1]), never=['ERROR']); check('are seen by nextra.axisvm', n.call('query', filter='l1', level='detail'), 'release'); check('and undone by the toolbox', tool('undo'), never=['ERROR'])
            check('analyse with nextra.axisvm', n.call('edit', analyze='linear'), never=['FAILED', 'ERROR']); check('write the results for Rhino', tool('results_to_rhino', path=link), 'axresults.json')
        finally: n.close()
    finally: p.stdin.close(); p.wait(90)
    r = b.call('gh_edit', ops='%s (Read=false)' % ids['r']); check('the results on the canvas', b.call('query', scope='gh', filter=ids['r'], level='data'), '22.5')
    r = b.call('gh_edit', new=True, ops=row); check('the row of beams of the skill, as written', r, 'lines applied', never=['ERROR', ' ERR']); r = b.call('query', scope='gh', level='data', limit=200); check('its model: 5 beams, and nothing doubtful', r, '5 members', never=['stands alone'])
print('RESULT passed %d failed %d' % (passed, failed)); sys.exit(1 if failed else 0)
