"""One question to a real model that has only the skill and the given MCP servers: Claude models through Claude Code, gpt-... models
through Codex. Both use the subscription of this computer (no API key). Used by trial.py and trial_rhino.py."""
import glob, json, os, shutil, subprocess, tempfile
CLAUDE = os.environ.get('CLAUDE_EXE') or shutil.which('claude') or next(iter(sorted(glob.glob(os.path.expanduser('~/.vscode/extensions/anthropic.claude-code-*/resources/native-binary/claude.exe')), reverse=True)), 'claude')
CODEX = os.environ.get('CODEX_EXE') or next(iter(sorted(glob.glob(os.path.expanduser('~/.vscode/extensions/openai.chatgpt-*/bin/*/codex.exe')), reverse=True)), 'codex')
NAME = 'nextra-axisvm-toolbox'


def talk(model, question, skill, servers, env=None, seconds=600):
    """(what happened, calls, refused calls, the last answer). skill: the folder with SKILL.md; servers: {name: {command, args, env}}."""
    env = {k: v for k, v in {**os.environ, **(env or {})}.items() if k not in ('ANTHROPIC_API_KEY', 'OPENAI_API_KEY', 'CLAUDECODE') and not k.startswith('CLAUDE_CODE')}
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as cwd:
        gpt = model.startswith('gpt')
        if gpt:
            # Codex reads a skill with the shell, and in a read-only sandbox its review sometimes refuses that: here the pages are handed over as AGENTS.md
            pages = [os.path.join(skill, 'SKILL.md')] + sorted(glob.glob(os.path.join(skill, 'references', '*.md'))); q = lambda v: json.dumps(v)   # a JSON string is a TOML string
            open(os.path.join(cwd, 'AGENTS.md'), 'w', encoding='utf-8').write('The skill %s and its pages follow; no file needs to be opened.\n\n' % NAME + '\n\n'.join('<!-- %s -->\n%s' % (os.path.relpath(p, skill), open(p, encoding='utf-8').read()) for p in pages if not p.endswith('tools.md')))
            cmd = [CODEX, 'exec', '-m', model, '--json', '--ephemeral', '--ignore-user-config', '--skip-git-repo-check', '-s', 'read-only', '-C', cwd, '-c', 'project_doc_max_bytes=200000']
            for n, s in servers.items():
                for k, v in {'command': s['command'], 'args': s['args'], 'default_tools_approval_mode': 'approve', 'tool_timeout_sec': 300, 'startup_timeout_sec': 60}.items(): cmd += ['-c', 'mcp_servers.%s.%s=%s' % (n, k, q(v))]
                cmd += ['-c', 'mcp_servers.%s.env={%s}' % (n, ', '.join('%s=%s' % (k, q(v)) for k, v in s.get('env', {}).items()))]
            cmd.append(question)
        else:
            plug = os.path.join(cwd, 'plugin'); shutil.copytree(skill, os.path.join(plug, 'skills', NAME)); os.makedirs(os.path.join(plug, '.claude-plugin'))
            json.dump({'name': NAME, 'version': '1.0.0', 'description': 'test'}, open(os.path.join(plug, '.claude-plugin', 'plugin.json'), 'w')); conf = os.path.join(cwd, 'mcp.json'); f = open(conf, 'w'); json.dump({'mcpServers': servers}, f); f.close()
            cmd = [CLAUDE, '-p', question, '--model', model, '--plugin-dir', plug, '--mcp-config', conf, '--strict-mcp-config', '--setting-sources', '', '--tools', 'Skill,Read,Grep,ToolSearch', '--allowedTools', ','.join(['mcp__' + n for n in servers] + ['Skill', 'Read', 'Grep', 'ToolSearch']),
                   '--disallowedTools', 'mcp__nextra-rhinogh__memory', '--output-format', 'stream-json', '--verbose', '--max-turns', '50', '--no-session-persistence']
        try: r = subprocess.run(cmd, cwd=cwd, env=env, capture_output=True, text=True, encoding='utf-8', errors='replace', stdin=subprocess.DEVNULL, timeout=seconds); out, err = r.stdout, r.stderr
        except subprocess.TimeoutExpired as x: out, err = x.stdout or '', 'stopped after %d s' % seconds; out = out.decode('utf-8', 'replace') if isinstance(out, bytes) else out
    log, calls, wrong, final = [], 0, 0, ''
    def got(text, bad):
        nonlocal wrong; bad = bool(bad) or 'ERROR' in text[:200]; wrong += bad; log.append(('WRONG ' if bad else 'GIVES ') + text[:900])
    def words(c): return '\n'.join(y.get('text', '') for y in c if isinstance(y, dict)) if isinstance(c, list) else str(c)
    for raw in out.splitlines():
        try: m = json.loads(raw)
        except ValueError: continue
        if gpt:
            i = m.get('item') or {}; kind = i.get('type')
            if m.get('type') == 'item.completed' and kind == 'agent_message': final = i.get('text', ''); log.append('SAYS  ' + final)
            if m.get('type') == 'item.completed' and kind == 'mcp_tool_call':
                calls += 1; log.append('CALL  %s %s' % (i.get('tool'), json.dumps(i.get('arguments'), ensure_ascii=False))); res = i.get('result') or {}; got(words(res.get('content', '')) or json.dumps(i.get('error')), i.get('error') or i.get('status') == 'failed')
            if m.get('type') == 'item.completed' and kind == 'command_execution': log.append('SHELL %s\n      %s' % (i.get('command'), (i.get('aggregated_output') or '')[:300]))
            if m.get('type') in ('error', 'turn.failed'): log.append('ERROR ' + json.dumps(m)[:600])
            if m.get('type') == 'turn.completed': log.append('END   ' + json.dumps(m.get('usage')))
            continue
        content = (m.get('message') or {}).get('content')
        for c in content if isinstance(content, list) else []:
            if c.get('type') == 'text': log.append('SAYS  ' + c['text'])
            if c.get('type') == 'tool_use': calls += c['name'].startswith('mcp__'); log.append('CALL  %s %s' % (c['name'].split('__')[-1], json.dumps(c['input'], ensure_ascii=False)))
            if c.get('type') == 'tool_result': got(words(c.get('content')), c.get('is_error'))
        if m.get('type') == 'result': final = str(m.get('result', '')); log.append('END   turns %s, cost %.3f' % (m.get('num_turns'), m.get('total_cost_usd') or 0))
    return log + ([] if final else ['NOTHING ' + err[-1500:]]), calls, wrong, final
