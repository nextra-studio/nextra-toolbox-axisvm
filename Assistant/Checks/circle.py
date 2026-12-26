"""The AxisVM half of Check-RhinoApi.ps1: a scratch AxisVM loads and calculates the model from Rhino, a tool writes the results.
Usage: circle.py <server.exe> <Stage.exe> <Hall.axlink.json> <folder> [example]     example: the model of the Grasshopper example"""
import json, os, shutil, subprocess, sys
exe, stage, link, out = sys.argv[1:5]
print('== AxisVM', flush=True)
p = subprocess.Popen([stage, link, out], stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True, encoding='utf-8'); pid = None
for line in p.stdout:
    print('      ' + line.strip())
    if line.startswith('READY'): pid = line.split()[1]; break
    if line.startswith('FAILED'): break
bad = 0; os.environ['NEXTRA_OUTSIDE'] = '1'; shutil.rmtree(os.path.join(out, 'settings'), ignore_errors=True); os.environ['NEXTRA_TIMBERSLS_DIR'] = os.path.join(out, 'settings')   # not the settings of the person
try:
    if pid is None: sys.exit(1)
    example = sys.argv[5:] == ['example']
    # by hand: qL2/8 = 5 * 6^2 / 8 = 22.5 kNm in the hall; 3 kN/m2 on 6 x 5 m = 90 kN on four supports, 22.5 kN each, in the example
    look = ('results', {'kind': 'nodal_reactions', 'case': 'Live', 'value': 'Rz'}, '22.5') if example else ('results', {'kind': 'line_forces', 'case': 'Live'}, '22.5')
    for tool, args, want in [('status', {}, 'Hall.axs'), look, ('properties', {'lines': 'all', 'values': ['EIy']}, 'kNm²'), ('results_to_rhino', {'path': link}, '.axresults.json')]:
        r = subprocess.run([exe, 'run', tool, '-', '--axisvm', pid], input=json.dumps(args), capture_output=True, text=True, encoding='utf-8')
        ok = r.returncode == 0 and want in r.stdout; bad += not ok; print(('PASS  ' if ok else 'FAIL  ') + tool + ('' if ok else '\n' + r.stdout + r.stderr), flush=True)
finally: p.stdin.close(); p.wait(90)
sys.exit(1 if bad else 0)
