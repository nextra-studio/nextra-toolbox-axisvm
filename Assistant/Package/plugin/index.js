// The MCP server "nextra-axisvm-toolbox" for Claude, Codex and others. It starts the program that the toolbox installer put on this
// computer, so an update of the toolbox needs no change in the assistant. Without it, it answers with one tool that says what to do.
'use strict';
const fs = require('fs'), os = require('os'), path = require('path');
const { spawn } = require('child_process');
const exe = process.env.NEXTRA_TOOLBOX_EXE || path.join(process.env.LOCALAPPDATA || path.join(os.homedir(), 'AppData', 'Local'), 'NextraToolbox', 'assistant', 'nextra-axisvm-toolbox.exe');
const WHY = process.platform !== 'win32'
  ? 'AxisVM and its toolbox run on Windows only.'
  : 'The Nextra Toolbox for AxisVM is not installed on this computer, or it is older than its assistant part. Ask the person to download it from https://nextra.studio/tools/axisvm-toolbox, run the installer, restart AxisVM and start a new session.';

function explain() {
  const write = (m) => process.stdout.write(JSON.stringify({ jsonrpc: '2.0', ...m }) + '\n');
  const answer = (line) => {
    let m; try { m = JSON.parse(line); } catch (e) { return; }
    if (!m || m.id === undefined || !m.method) return;
    if (m.method === 'initialize') write({ id: m.id, result: { protocolVersion: (m.params && m.params.protocolVersion) || '2025-06-18', capabilities: { tools: {} }, serverInfo: { name: 'nextra-axisvm-toolbox', version: '0' }, instructions: WHY } });
    else if (m.method === 'ping') write({ id: m.id, result: {} });
    else if (m.method === 'tools/list') write({ id: m.id, result: { tools: [{ name: 'axt_status', description: 'Why the AxisVM toolbox is not available here, and what to do.', inputSchema: { type: 'object', properties: {} }, annotations: { readOnlyHint: true, openWorldHint: false } }] } });
    else if (m.method === 'tools/call') write({ id: m.id, result: { content: [{ type: 'text', text: WHY }], isError: true } });
    else write({ id: m.id, error: { code: -32601, message: 'method not found: ' + m.method } });
  };
  let rest = ''; process.stdin.setEncoding('utf8');
  process.stdin.on('data', (chunk) => { const lines = (rest + chunk).split('\n'); rest = lines.pop(); lines.forEach(answer); });
}

if (process.platform !== 'win32' || !fs.existsSync(exe)) explain();
else {
  const child = spawn(exe, ['mcp'], { stdio: 'inherit', windowsHide: true });
  child.on('error', (e) => { process.stderr.write('nextra-axisvm-toolbox: ' + e.message + '\n'); process.exit(1); });
  child.on('exit', (code) => process.exit(code === null ? 1 : code));
  for (const s of ['SIGINT', 'SIGTERM']) process.on(s, () => child.kill());
}
