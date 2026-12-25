"""Packs the assistant part of the toolbox. Usage: python scripts/Build-Assistant.py [--check] [--out dist/assistant]

  program/                    what the installer puts into %LOCALAPPDATA%/NextraToolbox/assistant: the server, skill, scripts, workflows,
                              and info.json + skill.zip for the toolbox switch of nextra.rhinogh
  plugin/                     the plug-in for Claude Code and Codex (server, skill)
  nextra-axisvm-toolbox.mcpb  for Claude Desktop: double-click
  nextra-axisvm-toolbox-skill.zip  the skill alone, for claude.ai and ChatGPT

references/tools.md comes from the server itself; references/grasshopper.md from scripts/Check-Grasshopper.ps1 -Only reference.
--check: only say whether the files made from the program are up to date (exit code 1 when not)."""
import time, argparse, json, os, re, shutil, subprocess, sys, tempfile, zipfile
REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__))); P = os.path.join(REPO, 'Assistant', 'Package'); NAME = 'nextra-axisvm-toolbox'
WHAT = 'The functions of the Nextra Toolbox on the model that is open in AxisVM, and the link with Rhino and Grasshopper.'
SITE = 'https://nextra.studio/tools/axisvm-toolbox'; SOURCE = 'https://github.com/nextra-studio/nextra-toolbox-axisvm'


def read(p): return open(p, encoding='utf-8-sig').read().replace('\r\n', '\n')
def write(p, text):
    os.makedirs(os.path.dirname(p), exist_ok=True); open(p, 'w', encoding='utf-8', newline='\n').write(text)
def copy(a, b): os.makedirs(os.path.dirname(b), exist_ok=True); shutil.copyfile(a, b)
def pack(folder, target):
    with zipfile.ZipFile(target, 'w', zipfile.ZIP_DEFLATED) as z:
        for d, _, files in os.walk(folder):
            for f in sorted(files): z.write(os.path.join(d, f), os.path.relpath(os.path.join(d, f), folder).replace('\\', '/'))


ap = argparse.ArgumentParser(); ap.add_argument('--check', action='store_true'); ap.add_argument('--out', default=os.path.join(REPO, 'dist', 'assistant')); a = ap.parse_args(); out = os.path.abspath(a.out)
version = re.search(r'Version = "([\d.]+)"', read(os.path.join(REPO, 'Assistant', 'Registry.cs'))).group(1)
with tempfile.TemporaryDirectory() as tmp:
    r = subprocess.run(['dotnet', 'build', os.path.join(REPO, 'Assistant', 'NextraToolbox.csproj'), '-c', 'Release', '-v:q', '-nologo', '-p:OutputPath=' + tmp + os.sep], capture_output=True, text=True)
    if r.returncode: sys.exit('The server did not build.\n' + '\n'.join(l for l in r.stdout.splitlines() if 'error' in l)[:2000])
    exe = os.path.join(tmp, NAME + '.exe'); subprocess.run([exe, 'reference', os.path.join(tmp, 'ref')], check=True, capture_output=True); tools = read(os.path.join(tmp, 'ref', 'reference.md'))
    mine = os.path.join(P, 'skill', 'references', 'tools.md')
    if a.check:
        ok = os.path.exists(mine) and read(mine) == tools; print('references/tools.md is up to date.' if ok else 'references/tools.md is out of date: run python scripts/Build-Assistant.py'); sys.exit(0 if ok else 1)
    write(mine, tools)
    if os.path.isdir(out):   # OneDrive and virus scanners hold a folder for a moment: try again, and an empty folder that stays does no harm
        def again(f, path, _):
            for _ in range(20):
                try: os.chmod(path, 0o700); f(path); return
                except OSError: time.sleep(0.1)
            if os.path.isfile(path): sys.exit(path + ' cannot be replaced: close the program that uses it.')
        shutil.rmtree(out, onerror=again)
    prog = os.path.join(out, 'program'); plug = os.path.join(out, 'plugin', NAME); skill = os.path.join(P, 'skill')
    copy(exe, os.path.join(prog, NAME + '.exe')); [shutil.copytree(os.path.join(P, a), os.path.join(prog, b), dirs_exist_ok=True) for a, b in (('skill', os.path.join('skill', NAME)), ('scripts', 'scripts'), ('workflows', 'workflows'))]
    icon = os.path.join(REPO, 'AxisVM plugin', 'docs', 'images', 'icons', 'Assistant@4x.png')
    base = {'name': NAME, 'version': version, 'description': WHAT, 'author': {'name': 'Tatsuki', 'url': SOURCE}, 'homepage': SITE, 'repository': SOURCE, 'keywords': ['axisvm', 'rhino', 'grasshopper', 'structural', 'mcp']}
    server = lambda root: {'mcpServers': {NAME: {'command': 'node', 'args': [root + 'server/index.js']}}}
    write(os.path.join(plug, '.claude-plugin', 'plugin.json'), json.dumps(base, indent=2)); write(os.path.join(plug, '.mcp.json'), json.dumps(server('${CLAUDE_PLUGIN_ROOT}/'), indent=2))
    codex = server(''); codex['mcpServers'][NAME].update(cwd='.', startup_timeout_sec=30, tool_timeout_sec=1200)
    write(os.path.join(plug, '.codex-plugin', 'plugin.json'), json.dumps({**base, 'skills': './skills/', 'mcpServers': './codex.mcp.json', 'interface': {'displayName': 'Nextra Toolbox for AxisVM', 'shortDescription': 'AxisVM toolbox, Rhino and Grasshopper link', 'longDescription': WHAT, 'developerName': 'Tatsuki', 'category': 'Engineering', 'capabilities': ['Read', 'Write'], 'websiteURL': SITE, 'defaultPrompt': ['Load C:/Projects/Hall.axlink.json into AxisVM and tell me what changed', 'Give me the governing loads of the connection I selected in AxisVM'], 'brandColor': '#1A7F37'}}, indent=2)); write(os.path.join(plug, 'codex.mcp.json'), json.dumps(codex, indent=2))
    copy(os.path.join(P, 'plugin', 'index.js'), os.path.join(plug, 'server', 'index.js')); shutil.copytree(skill, os.path.join(plug, 'skills', NAME), dirs_exist_ok=True)
    m = os.path.join(tmp, 'mcpb'); copy(os.path.join(P, 'plugin', 'index.js'), os.path.join(m, 'server', 'index.js')); listed = json.loads(read(os.path.join(tmp, 'ref', 'tools.json')))
    manifest = {'manifest_version': '0.2', 'name': NAME, 'display_name': 'Nextra Toolbox for AxisVM', 'version': version, 'description': WHAT, 'long_description': 'Install the toolbox first: ' + SITE + '. This part connects Claude to it.', 'author': {'name': 'Tatsuki'}, 'homepage': SITE,
                'server': {'type': 'node', 'entry_point': 'server/index.js', 'mcp_config': {'command': 'node', 'args': ['${__dirname}/server/index.js'], 'env': {'NEXTRA_MODE': '${user_config.mode}'}}},
                'user_config': {'mode': {'type': 'string', 'title': 'Mode', 'description': 'full = all tools, ask = only tools that read', 'default': 'full', 'required': False}},
                'tools': [{'name': 'axt_status', 'description': 'The open AxisVM models'}, {'name': 'axt_search', 'description': 'Find a tool'}, {'name': 'axt_help', 'description': 'Arguments and examples of a tool'}, {'name': 'axt_run', 'description': 'Run a tool'}], 'compatibility': {'platforms': ['win32']}}
    if os.path.exists(icon): copy(icon, os.path.join(m, 'icon.png')); manifest['icon'] = 'icon.png'
    write(os.path.join(m, 'manifest.json'), json.dumps(manifest, indent=2)); pack(m, os.path.join(out, NAME + '.mcpb'))
    s = os.path.join(tmp, 'skillzip'); shutil.copytree(skill, os.path.join(s, NAME)); pack(s, os.path.join(out, NAME + '-skill.zip'))
    copy(os.path.join(out, NAME + '-skill.zip'), os.path.join(prog, 'skill.zip'))   # these two: for the switch in nextra.rhinogh (Settings > Skills)
    write(os.path.join(prog, 'info.json'), json.dumps({'version': version, 'plugin': NAME + '.exe', 'command': NAME + '.exe', 'args': ['mcp']}, indent=2))
print('Packed %s: %d files' % (version, sum(len(f) for _, _, f in os.walk(out))) + ' in ' + out)
