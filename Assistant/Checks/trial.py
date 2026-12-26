"""Model trials: an assistant gets only the plug-in (server and skill) and a question in an engineer's words, on a scratch AxisVM of its
own. Everything it called is written down, to find the mistakes that belong in a tool, a check, or references/lessons.md.
Usage: trial.py <server.exe> <Stage.exe> <out folder> [--model haiku,gpt-6-luna] [--only name,name] [--parallel 3]
 The questions that change the model run one after another, each on a fresh model."""
import argparse, os, re, shutil, subprocess, sys, time
from concurrent.futures import ThreadPoolExecutor
sys.stdout.reconfigure(encoding='utf-8'); HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE); from talk import NAME, talk
ap = argparse.ArgumentParser(); [ap.add_argument(x) for x in ('exe', 'stage', 'out')]
ap.add_argument('--model', default='haiku'); ap.add_argument('--only', default=''); ap.add_argument('--parallel', type=int, default=3); a = ap.parse_args()
out = os.path.abspath(a.out); os.makedirs(out, exist_ok=True); shutil.rmtree(os.path.join(out, 'settings'), ignore_errors=True); L = os.path.join(out, 'Hall.axlink.json')
# name, changes the model, question, what must be in the answer, what must be in the calls
TRIALS = [
    ('moment', 0, 'What is the largest bending moment in the timber beam that stands alone at y = 20 m, and which load combination gives it?', [r'33[.,]75', 'ULS'], ['"results"']),
    ('uplift', 0, 'Is any support lifted (uplift) in this model? If so where and how much?', [], ['nodal_reactions']),
    ('foundation', 0, 'How much vertical load goes into the foundations in total under the live load only?', [], ['nodal_reactions']),
    ('joint', 0, 'I need the design loads for the connection where the beams meet the column at x = 6, y = 5, z = 3.6.', ['ULS'], ['connection_loads']),
    ('timber', 0, 'Please check the deflection of the timber beam at y = 20 m to Eurocode 5. It is an office floor, indoors. Only the load cases Dead and Live matter.', [r'(?i)l\s*/\s*\d'], ['timber_sls', 'psi']),
    ('rhino', 0, 'I want to look at the results in Rhino. The model came from %s. Can you prepare that?' % L, ['AxResults'], ['results_to_rhino']),
    ('strut', 0, 'Please design a step joint: a timber strut 120 x 140 at 45 degrees on a chord 120 wide and 280 deep, C24, notch 45 mm deep and 250 mm of wood in front. The strut presses with 40 kN and wind pushes it sideways with 1 kN. Hold it with screws 8 x 240 (thread 80 mm). Does it work? Medium-term, indoors.', ['2025|econd gen'], ['connection_check', 'side_kN', 'step']),
    ('row', 0, 'Five joists 80 x 200 C24 come every 600 mm onto the side of a beam 140 x 280 C24, each with fully threaded screws 8 x 300 at 45 degrees and 4 kN. Is the joint strong enough, also with the joists so close to each other?', [], ['connection_check', 'next_joint_mm', 'joints_in_row']),
    ('stress', 0, 'What is the maximum von Mises stress in the slab, and is that at the top or the bottom?', [], ['surface_stresses']),
    ('appendix', 0, 'Check the deflection of the timber beam at y = 20 m to Eurocode 5 (office floor, indoors, only Dead and Live matter) and save the calculation with its formulas as a PDF for my appendix: %s' % os.path.join(out, 'beam-{model}.pdf'), [r'\.pdf'], ['timber_sls', '"report"']),
    ('vibration', 1, 'How badly does the concrete slab at level 3.6 m vibrate when somebody walks on it? It is an office. Count the dead load and 20 %% of the live load as mass.'.replace('%%', '%'), [r'(?i)level', r'(?i)own weight|self.weight', r'(?<![\d.,])6[.,]\d'], ['floor_vibration', 'mass_loads', '20', 'own_weight']),
    ('deeper', 1, 'Make the timber beam at y = 20 m 140 wide and 400 high. What is its deflection under live load after that?', [], ['section_size']),
    ('panels', 1, 'The load panels at the roof should carry their load in one direction only, over the short span.', [], ['one_way_panels']),
    ('hinges', 1, 'Make all steel... no, all beams at level 3.6 hinged at both ends about the horizontal axis.', [], ['end_pins']),
    ('slab', 1, 'Change the horizontal load panel into a real concrete slab, 200 mm thick, C30/37.', [], ['load_panels']),
    ('update', 1, 'I changed the model in Rhino and sent it. Bring AxisVM up to date from %s, but tell me first what will change.' % L, [], ['rhino_load', 'dry_run']),
]
if a.only: TRIALS = [t for t in TRIALS if t[0] in a.only.split(',')]
SKILL = os.path.join(HERE, '..', 'Package', 'skill'); server = {'command': os.path.abspath(a.exe), 'args': ['mcp'], 'env': {'NEXTRA_OUTSIDE': '1', 'NEXTRA_TIMBERSLS_DIR': os.path.join(out, 'settings')}}   # this build, not the add-on that is installed in AxisVM
p = subprocess.Popen([a.stage, os.path.join(HERE, 'stage.axlink.json'), out], stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True, encoding='utf-8')
for line in p.stdout:
    if line.startswith('READY'): server['env']['NEXTRA_AXISVM'] = line.split()[1]; break
    if line.startswith('FAILED'): sys.exit(line)


def stage(word):
    p.stdin.write(word + '\n'); p.stdin.flush()
    for line in p.stdout:
        if line.startswith('DONE'): return


def ask(one, t):
    name, writes, question, answer, calls = t; t0 = time.time(); log, n, wrong, final = talk(one, question.replace('{model}', one), SKILL, {NAME: server}); used = '\n'.join(l for l in log if l.startswith('CALL'))
    ok = all(re.search(w, final) for w in answer) and all(w in used for w in calls)
    open(os.path.join(out, '%s-%s.txt' % (one, name)), 'w', encoding='utf-8').write('QUESTION ' + question + '\n' + '\n'.join(log))
    print('%s  %-10s %-14s %d calls, %d refused, %.0f s\n      %s' % ('PASS' if ok else 'LOOK', name, one, n, wrong, time.time() - t0, final.replace('\n', ' ')[:600]), flush=True); return ok



try:
    for one in a.model.split(','):
        with ThreadPoolExecutor(a.parallel) as pool: good = list(pool.map(lambda t: ask(one, t), [t for t in TRIALS if not t[1]]))
        for t in [t for t in TRIALS if t[1]]: good.append(ask(one, t)); stage('reset'); stage('analyse')
        print('%s: %d of %d as expected; the logs are in %s. Read them, also the good ones.' % (one, sum(good), len(good), out), flush=True)
finally: p.stdin.close(); p.wait(90)
