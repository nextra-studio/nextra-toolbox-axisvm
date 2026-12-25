"""Pictures of a talk with an assistant, for the film of the Assistant link.

    python "AxisVM plugin/docs/videos/chat.py" CALLS.jsonl RAW

CALLS.jsonl is what scripts/Check-Assistant.ps1 -Live leaves in its folder: every call to the real server and its real answer, on the check's own model. The questions
are examples; the calls and the answers are shown as they were (long ones cut, the folder of the check shortened)."""
import json, os, re, sys
from PIL import Image, ImageDraw
from make import ACCENT, BODY, HOT, INK, LINE, MUTED, W, font

TALK = [  # step, question, tool, what its arguments must hold, lines of the answer to show
    ("ask-model", "What is open in AxisVM?", "status", {}, 6),
    ("ask-moment", "What is the largest moment in the timber beam, and in which load case?", "results", {"kind": "line_forces", "component": "My", "ids": None, "case": False}, 5),
    ("ask-connection", "Which forces does it put on its supports? All combinations, please.", "connection_loads", {"show": "all"}, 6),
    ("ask-timber", "Is its deflection all right?", "timber_sls", {"floor": None}, 4),
    ("ask-dry", "Make it 400 mm deep. But tell me first what will change.", "section_size", {"depth_mm": 400, "dry_run": True}, 4),
    ("ask-change", "Yes, do it.", "section_size", {"depth_mm": 400, "dry_run": False}, 4),
    ("ask-undo", "No, take that back.", "undo", {}, 3),
    ("ask-reactions", "Put the reactions as loads on a new model, Foundation.axs.", "reaction_transfer", {"supports": "all", "dry_run": False}, 9),
    ("ask-rhino", "Send the results to Rhino.", "results_to_rhino", {"path": None}, 3),
]

def fits(call, tool, want):
    a = call["args"]
    if call["call"] != "axt_run" or call["error"] or a.get("tool") != tool: return False
    given = a.get("args") or {}
    return all((k in given) if v is None else (not given.get(k)) if v is False else given.get(k) == v for k, v in want.items())

def wrap(g, text, f, width):
    out = []
    for line in text.split("\n"):
        now = ""
        for word in re.split(r"(?<= )", line):
            if now and g.textlength(now + word, font=f) > width: out.append(now); now = "   "
            now += word
        out.append(now)
    return out

def picture(question, call, most):
    im = Image.new("RGB", (W, BODY), (244, 246, 249)); g = ImageDraw.Draw(im); spots = []; plain = lambda t: re.sub(r"[A-Za-z]:\\+(?:[^\\\"|\n]+\\+)*(?=[^\\\"|\n]+\.\w+)", r"C:\\Projects\\", t)
    f = font(40, False); w = g.textlength(question, font=f); x, y = W - 90 - w - 64, 56; g.rounded_rectangle((x, y, W - 90, y + 88), 26, fill=ACCENT); g.text((x + 32, y + 43), question, font=f, fill="white", anchor="lm"); spots.append(["question", round(x), y, round(w + 64), 88, "Other", 0])
    args = plain(json.dumps(call["args"].get("args") or {}, ensure_ascii=False)); mono = font(28, False); name = call["args"]["tool"]; y = 196; b = font(30); q = g.textlength(name, font=b); shown = args if g.textlength(args, font=mono) < W - 420 - q else args[:80] + " ..."
    r = 90 + 60 + q + 24 + g.textlength(shown, font=mono) + 30; g.rounded_rectangle((90, y, r, y + 66), 14, fill="white", outline=HOT, width=3); g.ellipse((112, y + 23, 132, y + 43), fill=HOT); g.text((150, y + 32), name, font=b, fill=INK, anchor="lm"); g.text((150 + q + 24, y + 32), shown, font=mono, fill=MUTED, anchor="lm"); spots.append(["tool", 90, y, round(r - 90), 66, "Other", 0])
    lines = plain(call["answer"]).strip().split("\n"); cut = len(lines) > most; lines = lines[:most]; table = [i for i, t in enumerate(lines) if " | " in t]; y = 300; size = 30; rows = []
    if table:                                                                    # the columns of a table under each other
        cells = [[c.strip() for c in lines[i].split("|")] for i in table]; n = max(map(len, cells)); f = font(26, False); wide = [max(g.textlength(c[k], font=f) if k < len(c) else 0 for c in cells) + 34 for k in range(n)]
    top = y; y += 24
    for i, t in enumerate(lines):
        if i in table:
            x = 122
            for k, c in enumerate(cells[table.index(i)]): rows.append((x, y, c, font(26, i == table[0]), MUTED if i == table[0] else INK)); x += wide[k]
            y += 46
        else:
            for part in wrap(g, t, font(size, False), W - 260): rows.append((122, y, part, font(size, False), INK)); y += 46
    if cut: rows.append((122, y, "...", font(size, False), MUTED)); y += 46
    y = min(y + 12, BODY - 20); g.rounded_rectangle((90, top, W - 90, y), 20, fill="white", outline=LINE, width=3)
    for x, at, t, f, c in rows:
        if at < y - 20: g.text((x, at), t, font=f, fill=c)
    g.rectangle((W - 88, top, W, y), fill=(244, 246, 249)); g.line((W - 90, top + 18, W - 90, y - 18), fill=LINE, width=3); spots.append(["answer", 90, top, W - 180, y - top, "Other", 0]); return im, spots

if __name__ == "__main__":
    calls = [json.loads(l) for l in open(sys.argv[1], encoding="utf-8")]; out = os.path.join(sys.argv[2], "assistant"); os.makedirs(out, exist_ok=True); shots = []
    window = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "images", "Assistant.png"); Image.open(window).convert("RGB").save(os.path.join(out, "000_window.png")); s = Image.open(window)
    shots.append({"kind": "form", "file": "000_window.png", "step": "window", "at": None, "title": "Assistant link", "controls": []})
    for n, (step, question, tool, want, most) in enumerate(TALK, 1):
        call = next((c for c in calls if fits(c, tool, want)), None)
        if call is None: raise SystemExit(f"no call for {step}")
        im, spots = picture(question, call, most); im.save(os.path.join(out, f"{n:03}_{step}.png")); shots.append({"kind": "canvas", "file": f"{n:03}_{step}.png", "step": step, "at": None, "title": step, "controls": spots})
    json.dump(shots, open(os.path.join(out, "shots.json"), "w", encoding="utf-8"), ensure_ascii=False); print(len(shots), "pictures")
