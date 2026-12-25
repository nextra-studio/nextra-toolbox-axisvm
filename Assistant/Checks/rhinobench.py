"""A Rhino of our own for tests with nextra.rhinogh: the plug-in and the components of this working copy, installed nowhere.
Usage: with RhinoBench(folder_with_bin_and_gha) as b: b.call('query', scope='status')   - needs the package Nextra-RhinoGh and the repo ../RhinoGh"""
import json, os, subprocess, threading, time
HERE = os.path.dirname(os.path.abspath(__file__)); REPO = os.path.dirname(os.path.dirname(HERE))
RHINOGH = os.path.join(os.path.dirname(REPO), 'RhinoGh', 'bridge', 'server', 'index.js'); APP = os.path.join(os.environ['APPDATA'], 'NextraRhinoGh')

START = r'''#! python 3
import sys, io, System, Rhino, clr
def say(text):
    with io.open(r'%(folder)s\ready.txt', 'w', encoding='utf-8') as f: f.write(text)
def idle(sender, e):   # when Rhino is idle: Grasshopper does not open inside another command
    Rhino.RhinoApp.Idle -= sys.nextra_idle
    try:
        clr.AddReference('Grasshopper'); import Grasshopper
        Rhino.RhinoApp.RunScript('_-Grasshopper _Window _Show _Enter', False)
        server = Grasshopper.Instances.ComponentServer; F = System.Reflection.BindingFlags
        load = [m for m in server.GetType().GetMethods(F.NonPublic | F.Instance) if m.Name == 'LoadGHA'][0]
        for f in System.IO.Directory.GetFiles(r'%(folder)s\gha', '*.gha'): load.Invoke(server, System.Array[System.Object]([Grasshopper.Kernel.GH_ExternalFile(f), False]))
        say('ok')
    except Exception as x: say('error: %%r' %% (x,))
try:
    for n in ('Newtonsoft.Json', 'AxisBridgeChecks'): System.Reflection.Assembly.LoadFrom(r'%(folder)s\bin' + '\\' + n + '.dll')
    sys.nextra_idle = System.EventHandler(idle); Rhino.RhinoApp.Idle += sys.nextra_idle
except Exception as x: say('error: %%r' %% (x,))
'''


class Node:
    """An MCP server over standard input and output."""
    def __init__(self, command, env):
        self.p = subprocess.Popen(command, stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, env={**os.environ, **env}); self.n = 0
        self.ask('initialize', {'protocolVersion': '2025-06-18', 'capabilities': {}, 'clientInfo': {'name': 'checks', 'version': '1'}})

    def ask(self, method, params, seconds=300):
        self.n += 1; self.p.stdin.write((json.dumps({'jsonrpc': '2.0', 'id': self.n, 'method': method, 'params': params}) + '\n').encode()); self.p.stdin.flush()
        t = threading.Timer(seconds, self.p.kill); t.start()
        try:
            for raw in self.p.stdout:
                m = json.loads(raw.decode('utf-8'))
                if m.get('id') == self.n: return m.get('result') or m
            raise TimeoutError(method)
        finally: t.cancel()

    def call(self, tool, **a):
        r = self.ask('tools/call', {'name': tool, 'arguments': a})
        return '\n'.join(c.get('text', '[picture]') for c in r.get('content', [])) if 'content' in r else json.dumps(r)

    def close(self):
        try: self.p.stdin.close(); self.p.wait(10)
        except Exception: self.p.kill()


class RhinoBench:
    def __init__(self, folder, file=None): self.folder, self.file, self.p, self.node = os.path.abspath(folder), file, None, None

    def __enter__(self):
        ready = os.path.join(self.folder, 'ready.txt'); start = os.path.join(self.folder, 'start.py')
        if os.path.exists(ready): os.remove(ready)
        with open(start, 'w', encoding='utf-8') as f: f.write(START % {'folder': self.folder})
        self.p = subprocess.Popen('"C:\\Program Files\\Rhino 8\\System\\Rhino.exe" /nosplash /notemplate /scheme=NextraFilms /runscript="-_ScriptEditor _Run %s"%s' % (start, ' "%s"' % self.file if self.file else ''))
        try:
            end = time.time() + 150; server = os.path.join(APP, 'server-%d.json' % self.p.pid)
            while time.time() < end and self.p.poll() is None and not (os.path.exists(ready) and os.path.exists(server)): time.sleep(0.3)
            text = open(ready, encoding='utf-8').read() if os.path.exists(ready) else 'Rhino did not get ready'
            if text != 'ok' or not os.path.exists(server): raise RuntimeError(text + ('' if os.path.exists(server) else '; nextra.rhinogh did not start in it'))
            self.env = {'NEXTRA_PID': str(self.p.pid)}; self.node = Node(['node', RHINOGH], self.env)
        except BaseException: self.__exit__(); raise
        return self

    def call(self, tool, **a): return self.node.call(tool, **a)

    def __exit__(self, *x):
        if self.node: self.node.close()
        if self.p and self.p.poll() is None: self.p.kill(); self.p.wait(20)
