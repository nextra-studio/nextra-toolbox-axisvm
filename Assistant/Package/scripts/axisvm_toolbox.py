"""AxisVM toolbox: args {call: status|list|search|help|run, tool?, args?, axisvm?} - see workflow axisvm-toolbox"""
# installed by Nextra Toolbox for AxisVM; a newer version replaces this file. Copy it under another name to change it.
# Works on the model that is open in AxisVM. The same tools as the MCP server nextra-axisvm-toolbox (axt_status, axt_run ...).
#   status                          -> the open AxisVM models, toolbox version
#   list                            -> every tool in one line
#   search {words}                  -> tools for a task
#   help {tool}                     -> the arguments and examples of one tool
#   run {tool, args}                -> run {tool:"results", args:{"kind":"line_forces"}}; tools that change something: dry_run first
#                                      the same as one line: run {tool:"results kind=line_forces"}
#   axisvm: process number or a part of the file name, needed when more than one AxisVM is open
import json
import os
import subprocess

RHINO = ("tag", "check", "send", "load", "read", "clear", "library", "catalog")
EXE = os.environ.get("NEXTRA_TOOLBOX_EXE") or os.path.join(os.environ.get("LOCALAPPDATA", ""), "NextraToolbox", "assistant", "nextra-axisvm-toolbox.exe")


def _run(words, text=None):
    p = subprocess.Popen([EXE] + words, stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.PIPE, env=dict(os.environ, NEXTRA_ENTRANCE="lib"), creationflags=0x08000000)
    o, e = p.communicate((text or "").encode("utf-8"))
    o, e = o.decode("utf-8", "replace").strip(), e.decode("utf-8", "replace").strip()
    return o if p.returncode == 0 else "ERROR " + ((o or e)[7:] if (o or e).startswith("Error: ") else (o or e))


a = dict(args or {})  # noqa: F821  (the host gives args)
call = str(a.get("call", "status"))
which = ["--axisvm", str(a["axisvm"])] if a.get("axisvm") else []
given = a.get("args") or {}
if call not in ("run", "status", "list", "search", "help") + RHINO:  # the tool's name as the call
    a["tool"], call = call, "run"
if call == "run" and not given:  # the tool's arguments beside its name
    given = {k: v for k, v in a.items() if k not in ("call", "tool", "args", "axisvm")}
if call in RHINO:
    out = "ERROR \"%s\" is a call for the Rhino file: run {lib:'axisvm_rhino', args:{call:'%s', ...}}. This script is for the model that is open in AxisVM." % (call, call)
elif not os.path.isfile(EXE):
    out = "ERROR The assistant part of Nextra Toolbox for AxisVM is not installed: run its installer, from https://nextra.studio/tools/axisvm-toolbox. Work in Rhino does not need it: use lib axisvm_rhino."
elif call == "run" and a.get("tool"):
    out = _run(["run", str(a["tool"]), "-"] + which, json.dumps(given))
elif call == "run":
    out = "ERROR run needs tool, such as {call:'run', tool:'results', args:{...}}"
elif call in ("status", "list"):
    out = _run([call] + which)
elif call == "search":
    out = _run(["search", str(a.get("words", ""))])
else:
    out = _run(["help"] + ([str(a["tool"])] if a.get("tool") else []))
print(out)
