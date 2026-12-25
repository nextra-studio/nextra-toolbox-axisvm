"""Checks of the assistant server over its real standard input and output. Usage: check.py <server.exe> <folder> [<Stage.exe>]"""
import csv, json, os, re, subprocess, sys, threading, queue, time
sys.stdout.reconfigure(encoding='utf-8')
EXE, OUT = sys.argv[1], sys.argv[2]
if os.path.exists(os.path.join(OUT, 'calls.jsonl')): os.remove(os.path.join(OUT, 'calls.jsonl'))   # only this run
HERE = os.path.dirname(os.path.abspath(__file__))
failed = passed = 0


def check(ok, name, more=''):
    global failed, passed
    print(('PASS  ' if ok else 'FAIL  ') + name + ('' if ok else '\n' + str(more)[:1500]), flush=True)
    if ok: passed += 1
    else: failed += 1
    return ok


class Server:
    def __init__(self, **env):
        self.p = subprocess.Popen([EXE, 'mcp'], stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.PIPE, env={**os.environ, **env})
        self.n = 0; self.answers = {}; self.bad = []; self.got = threading.Condition()
        threading.Thread(target=self._read, daemon=True).start()

    def _read(self):
        for raw in self.p.stdout:
            try: m = json.loads(raw.decode('utf-8'))
            except Exception: self.bad.append(raw); continue
            with self.got: self.answers[m.get('id')] = m; self.got.notify_all()

    def send(self, method, params=None):
        self.n += 1
        self.p.stdin.write((json.dumps({'jsonrpc': '2.0', 'id': self.n, 'method': method, 'params': params or {}}) + '\n').encode()); self.p.stdin.flush()
        return self.n

    def wait(self, i, seconds=300):
        with self.got:
            if not self.got.wait_for(lambda: i in self.answers, seconds): raise TimeoutError('no answer to %s' % i)
            return self.answers.pop(i)

    def ask(self, method, params=None): return self.wait(self.send(method, params))

    def call(self, name, /, **a):
        r = self.ask('tools/call', {'name': name, 'arguments': a})['result']
        with open(os.path.join(OUT, 'calls.jsonl'), 'a', encoding='utf-8') as f: f.write(json.dumps({'call': name, 'args': a, 'error': r.get('isError', False), 'answer': r['content'][0]['text']}, ensure_ascii=False, default=str) + '\n')   # what an assistant sees
        return r.get('isError', False), r['content'][0]['text']

    def run(self, tool, **args): return self.call('axt_run', tool=tool, args=args)

    def close(self): self.p.stdin.close(); self.p.wait(20)


def fits(schema, value, where=''):
    """A small JSON Schema check: enough for what the server writes."""
    kinds = schema.get('type'); kinds = [kinds] if isinstance(kinds, str) else kinds
    real = {'object': dict, 'array': list, 'string': str, 'boolean': bool, 'integer': int, 'number': (int, float)}
    if not any(isinstance(value, real[k]) and not (k in ('integer', 'number') and isinstance(value, bool)) for k in kinds): return where + ' is not ' + str(kinds)
    if 'enum' in schema and value not in schema['enum']: return where + ' not in enum: ' + str(value)
    if kinds == ['object']:
        for k in schema.get('required', []):
            if k not in value: return where + ' lacks ' + k
        for k, v in value.items():
            if k not in schema['properties']: return where + ' has no ' + k
            e = fits(schema['properties'][k], v, where + '.' + k)
            if e: return e
    return ''


def offline():
    s = Server(NEXTRA_AXISVM='1')          # process 1 is never an AxisVM: nothing here may reach an open one
    r = s.ask('initialize', {'protocolVersion': '2025-06-18'})['result']
    check(r['serverInfo']['name'] == 'nextra-axisvm-toolbox' and 'axt_status' in r['instructions'], 'handshake')
    tools = s.ask('tools/list')['result']['tools']; names = [t['name'] for t in tools]
    check(names == ['axt_status', 'axt_search', 'axt_help', 'axt_run'] and all(t['inputSchema']['type'] == 'object' for t in tools), 'four tools up front'); size = len(json.dumps(tools)) + len(r['instructions'])
    check(size < 4500, 'they cost little to load (%d characters)' % size)
    folder = os.path.join(OUT, 'reference'); print(subprocess.run([EXE, 'reference', folder], capture_output=True, text=True, encoding='utf-8').stdout.strip())
    reg = json.load(open(os.path.join(folder, 'tools.json'), encoding='utf-8')); text = open(os.path.join(folder, 'reference.md'), encoding='utf-8').read()
    for t in reg:
        examples = [json.loads(x) for x in re.findall(r'```json\n(.*?)\n```', text.split('### ' + t['name'], 1)[1].split('\n### ')[0], re.S)]
        wrong = [e for e in (fits(t['inputSchema'], x['args'], t['name']) for x in examples) if e]
        check(examples and not wrong, '%s: %d examples, all valid' % (t['name'], len(examples)), wrong)
        said = [s.call('axt_run', tool=t['name'], args=x['args'])[1] for x in examples]
        check(all('No open AxisVM fits' in h or 'AxisVM is not open' in h for h in said), t['name'] + ': the server takes every example', said)
        err, h = s.call('axt_help', tool=t['name']); check(not err and t['description'] in h, t['name'] + ': help')
        err, h = s.call('axt_search', words=t['name'].replace('_', ' ')); check(not err and h.startswith(t['name']), t['name'] + ': found by its own words', h[:300])
    asks = json.load(open(os.path.join(HERE, 'searches.json'), encoding='utf-8'))
    known = {t['name'] for t in reg}
    for words, want in asks.items():
        if want not in known: continue
        err, h = s.call('axt_search', words=words); first = [l.split('(')[0] for l in h.split('\n') if re.match(r'^[a-z_]+\(', l)][:2]
        check(want in first, 'search "%s" gives %s' % (words, want), first)
    for args, part in [(dict(tool='section_siz'), 'Did you mean "section_size"'), (dict(tool='section_size', args={'width': 100}), 'Did you mean "width_mm"'), (dict(tool='section_size', args={'width_mm': '30 cm'}), 'the unit is in its name'),
                       (dict(tool='results', args={'kind': 'line forces'}), 'No open AxisVM fits'), (dict(tool='results', args={'kind': 'moments'}), 'Values: displacements'), (dict(tool='find', args='{"section": "IPE"}'), 'No open AxisVM fits')]:
        err, h = s.call('axt_run', **args); check(err and (part in h or 'AxisVM is not open' in h and part.startswith('No open')), 'wrong call answered: ' + part, h)
    err, h = s.call('axt_search', query='uplift of supports'); check(not err and 'All tools' not in h, 'search takes "query" as well', h[:200])
    err, h = s.call('axt_help', name='find'); check(not err and 'z_m' in h, 'help takes "name" as well', h[:200])
    err, h = s.call('axt_help', topic='find'); check(err and 'It takes: tool' in h, 'an unknown argument of a front tool is not passed over', h[:200])
    err, h = s.call('axt_run', tool='find', what='load panels'); check(err and ('No open AxisVM fits' in h or 'not open' in h), 'arguments beside the tool name, and a longer word for a value', h[:200])
    err, h = s.call('axt_run', tool='results', args={'kind': 'reactions'}); check(err and 'Values:' in h, 'a value that can mean several is asked back', h[:200])
    err, h = s.call('axt_run', tool='results', args={'analysis': 'not linear'}); check(err and 'Values:' in h, '"not linear" is not read as linear', h[:200])
    check('error' in s.ask('nonsense'), 'an unknown method is an error'); check(not s.bad, 'nothing but messages on standard output', s.bad); s.close()
    setup()
    s = Server(NEXTRA_MODE='ask', NEXTRA_AXISVM='1'); err, h = s.run('undo'); check(err and 'read-only' in h, 'read-only mode refuses a change, also through axt_run', h); s.close()
    return {t['name'] for t in reg}


def setup():
    """The scripts and the skill for nextra.axisvm and nextra.rhinogh, in a made-up home."""
    import shutil
    home = os.path.join(OUT, 'home-%d' % os.getpid());  # a new one each run: Windows may still be deleting an old one
    [shutil.rmtree(os.path.join(OUT, d), ignore_errors=True) for d in os.listdir(OUT) if d.startswith('home')]; prog = os.path.join(home, 'program'); pack = os.path.join(HERE, '..', 'Package'); j = os.path.join
    os.makedirs(prog); [shutil.copy(j(os.path.dirname(EXE), f), prog) for f in os.listdir(os.path.dirname(EXE)) if f.startswith('nextra-axisvm-toolbox.')]
    for part in ('scripts', 'workflows'): shutil.copytree(j(pack, part), j(prog, part))
    shutil.copytree(j(pack, 'skill'), j(prog, 'skill', 'nextra-axisvm-toolbox')); exe = j(prog, os.path.basename(EXE))
    go = lambda *w: subprocess.run([exe, 'setup', *w], capture_output=True, text=True, encoding='utf-8', env={**os.environ, 'NEXTRA_SETUP_HOME': home}).stdout
    h = go(); check(h.count('nothing to do') == 2 and not os.path.exists(j(home, 'NextraRhinoGh')), 'setup: nothing where the programs are not', h)
    ax, rh = j(home, 'NextraAxisVM', 'user'), j(home, 'NextraRhinoGh', 'user'); os.makedirs(j(ax, 'scripts')); os.makedirs(rh)
    own = j(ax, 'scripts', 'axisvm_toolbox.py'); open(own, 'w').write('print("mine")')
    h = go('dry', 'skill'); check('would be written' in h and not os.path.exists(j(rh, 'skills')), 'setup: dry writes nothing', h)
    h = go(); check(os.path.exists(j(rh, 'scripts', 'axisvm_rhino.py')) and not os.path.exists(j(rh, 'skills')), 'setup: the skill only when it is asked for', h)
    flag = j(home, 'NextraAxisVM', 'toolbox.txt'); check(not os.path.exists(flag), 'setup: the installer leaves the switch of nextra.axisvm alone')
    h = go('skill'); check(open(flag).read() == 'on', 'setup: the button switches it on'); check('Left alone' in h and open(own).read() == 'print("mine")', 'setup: a file of the user stays', h)
    check(all(os.path.exists(j(rh, *f)) for f in (('scripts', 'axisvm_rhino.py'), ('scripts', 'axisvm_toolbox.py'), ('workflows', 'axisvm-toolbox.md'), ('skills', 'nextra-axisvm-toolbox', 'SKILL.md'), ('skills', 'nextra-axisvm-toolbox', 'references', 'lessons.md'))) and not os.path.exists(j(ax, 'scripts', 'axisvm_rhino.py')), 'setup: scripts, workflow and skill are where each program looks')
    h = go(); check(h.count(': 0 files written') == 2, 'setup: again, nothing to do', h)
    page = j(rh, 'skills', 'nextra-axisvm-toolbox', 'references', 'rhino.md'); os.remove(page); go(); check(os.path.exists(page), 'setup: a skill that is there is kept up to date')
    old = j(rh, 'scripts', 'axisvm_rhino.py'); open(old, 'a').write('# older'); h = go(); kept = [f for _, _, fs in os.walk(j(home, 'NextraToolbox', 'backups')) for f in fs]
    check('# older' not in open(old, encoding='utf-8').read() and kept == ['axisvm_rhino.py'], 'setup: an older one is replaced and kept as a copy', [h, kept])
    h = go('remove'); check(not os.path.exists(flag) and os.path.exists(own) and not os.path.exists(old) and not os.path.exists(j(rh, 'skills', 'nextra-axisvm-toolbox', 'SKILL.md')), 'setup remove: takes away only its own', h)


class Stage:
    def __init__(self, exe):
        self.p = subprocess.Popen([exe, os.path.join(HERE, 'stage.axlink.json'), OUT], stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True, encoding='utf-8'); self.pid = self.until('READY').split()[1]
    def until(self, word):
        for line in self.p.stdout:
            print('      stage: ' + line.rstrip())
            if line.startswith(word): return line
            if line.startswith('FAILED'): break
        raise SystemExit('The stage did not start.')
    def do(self, what): self.p.stdin.write(what + '\n'); self.p.stdin.flush(); return self.until('DONE')
    def close(self): self.p.stdin.close(); self.p.wait(90)


def live(names, exe):
    import live as steps
    stage = Stage(exe)
    try:
        s = Server(NEXTRA_AXISVM=stage.pid); steps.run(s, stage, check, OUT); s.close()
        check(not s.bad, 'live: nothing but messages on standard output', s.bad)
        missing = names - steps.USED; check(not missing, 'every tool was called on a live model', missing)
    finally: stage.close()


t0 = time.time(); names = offline()
if len(sys.argv) > 3: live(names, sys.argv[3])
print('RESULT passed %d failed %d in %d s' % (passed, failed, time.time() - t0)); sys.exit(1 if failed else 0)
