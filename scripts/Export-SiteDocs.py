"""The user guide and the films as pages of nextra.studio.

    python scripts/Export-SiteDocs.py WEBSITE_FOLDER

Writes scripts/content/toolbox-docs (one page per guide, an overview and a page with all films), copies the pictures to public/media/docs/axisvm-toolbox and the
small films of dist/films/cards to public/media/addons. Nothing is published: the website has its own script for that (scripts/update-toolbox-docs.mjs)."""
import json, os, re, shutil, sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__))); DOCS = os.path.join(ROOT, "AxisVM plugin", "docs"); SITE = sys.argv[1]
REPO = "https://github.com/nextra-studio/nextra-toolbox-axisvm/blob/HEAD/"; PAGE = "/tools/axisvm-toolbox/docs/"; MEDIA = "/media/docs/axisvm-toolbox/"
FILMS = "https://wikmezuftvctvslmpwns.supabase.co/storage/v1/object/public/media/axisvm-toolbox/films/"
films = json.load(open(os.path.join(DOCS, "videos", "films.json"), encoding="utf-8"))
# page, title, section, summary, films
PAGES = [
    ("rhino-import", "Rhino import and live link", "The add-ons", "Build a model from Rhino, update it, and send AxisVM changes back.", ["rhino-to-axisvm", "rhino-link"]),
    ("one-way-panels", "One-way load panels", "The add-ons", "Choose how a panel spans and which beams receive its load.", ["one-way-create", "one-way-convert"]),
    ("panel-tools", "Load panel tools", "The add-ons", "Convert panels and domains, split panels, merge neighbours.", ["panel-convert", "panel-split"]),
    ("end-pins", "End pin assign", "The add-ons", "Hinges and semi-rigid ends for many members at once.", ["end-pins", "end-pins-spring"]),
    ("reaction-transfer", "Reaction transfer", "The add-ons", "Support reactions of one model become loads in another.", ["reaction-transfer"]),
    ("section-modifier", "Section modifier", "The add-ons", "Change the width or the depth of rectangular sections.", ["section-modifier"]),
    ("connection-loads", "Connection loads", "The add-ons", "Forces that act together, for the governing combinations.", ["connection-loads"]),
    ("timber-sls", "Timber SLS check (WIP)", "The add-ons", "Timber deflection and floor vibration for floor and roof members.", ["timber-sls"]),
    ("floor-vibration", "Floor vibration (WIP)", "The add-ons", "What people feel when somebody walks on the floor.", ["floor-vibration"]),
    ("connection-check", "Connection check (WIP)", "The add-ons", "18 kinds of timber joint with the forces of the model.", ["connection-kinds", "connection-plates", "connection-angles"]),
    ("joist-section", "I-joist section (WIP)", "The add-ons", "Sections with the real stiffness of an I-joist.", ["joist-section"]),
    ("joist-check", "I-joist check (WIP)", "The add-ons", "I-joists by their approval or by Eurocode 5.", ["joist-check"]),
    ("panel-fasteners", "Panel fasteners (WIP)", "The add-ons", "The slip of screws and nails between sheets and joists or studs.", ["panel-fasteners"]),
    ("stud-wall-brace", "Stud wall brace (WIP)", "The add-ons", "A sheathed stud wall as diagonals with the same stiffness.", ["stud-wall-brace"]),
    ("reports", "Calculation reports", "The add-ons", "The timber checks as PDF, web page or LaTeX, with every formula.", ["reports"]),
    ("results", "Results (WIP)", "The add-ons", "Every result in a table and in 3D, and back to Rhino.", ["results"]),
    ("rhino-commands", "Rhino commands", "Rhino and Grasshopper", "Give Rhino geometry its sections, supports and loads.", ["rhino-start", "rhino-library", "rhino-points", "rhino-lines", "rhino-surfaces", "rhino-special", "rhino-visualize", "rhino-tidy"]),
    ("grasshopper", "Grasshopper components", "Rhino and Grasshopper", "Build a model on the canvas, send it and read the results.", ["grasshopper", "grasshopper-choose", "grasshopper-loads", "grasshopper-parts", "grasshopper-results"]),
    ("assistant", "Assistant link (WIP)", "AI assistants", "Let Claude, ChatGPT and others use the toolbox on your model.", ["assistant"]),
]
def link(m):
    text, to = m.group(1), m.group(2); name, _, mark = to.partition("#"); base = os.path.basename(name); mark = "#" + mark if mark else ""
    if re.match(r"https?:|/|#", to): return m.group(0)
    if "images/" in name: return f"[{text}]({MEDIA}{name.split('images/')[1]})"
    if base == "INSTALLATION.md": return f"[{text}]({PAGE}install)"
    if base == "README.md": return f"[{text}]({PAGE}overview)"
    if "/" not in name and base[:-3] in {p[0] for p in PAGES}: return f"[{text}]({PAGE}{base[:-3]}{mark})"
    full = os.path.normpath(os.path.join(DOCS, "user-guide", name)); assert os.path.exists(full), to
    return f"[{text}]({REPO}{os.path.relpath(full, ROOT).replace(os.sep, '/').replace(' ', '%20')}{mark})"
def body(text): return re.sub(r"\[((?:[^\[\]]|\[[^\]]*\])*)\]\(([^)\s]+)\)", link, text)
def video(n): return f"**{films[n]['title']}.** {films[n]['sub']}.\n\n@[video]({FILMS}{n}.mp4)\n"

out = os.path.join(SITE, "scripts", "content", "toolbox-docs"); index = json.load(open(os.path.join(out, "index.json"), encoding="utf-8")); keep = {p["slug"]: p for p in index}
def write(slug, text): open(os.path.join(out, slug + ".md"), "w", encoding="utf-8", newline="\n").write(text.strip() + "\n")
for i, (slug, title, section, summary, own) in enumerate(PAGES):
    text = open(os.path.join(DOCS, "user-guide", slug + ".md"), encoding="utf-8").read(); text = re.sub(r"^# .*\n+", "", text); text = re.sub(r"\n\[All tools\].*\s*$", "\n", text)
    if own: text += "\n## " + ("Films" if len(own) > 1 else "Film") + "\n\n" + "\n".join(video(n) for n in own)
    write(slug, body(text)); keep[slug] = {"slug": slug, "title": title, "section": section, "summary": summary, "sort": 30 + 10 * i}
table = re.search(r"<!-- gen:tools-guide -->\n(.*?)<!-- /gen", open(os.path.join(DOCS, "user-guide", "README.md"), encoding="utf-8").read(), re.S).group(1)
write("overview", f"""AxisVM add-ons for model preparation and results, a Rhino 8 plug-in with Grasshopper components, and a link for AI assistants. Free, for **AxisVM X8 and AxisVM 27**.

![Rhino, Grasshopper, AxisVM and assistants work on one model](/media/axisvm-toolbox/overview.jpg)

:::info Works with
**Windows, AxisVM X8 or AxisVM 27, Rhino 8.6 or newer** for the Rhino plug-in. AI is optional: every tool also works without it.
:::

:::warning The toolbox does not update itself
Support for new AI models and new functions comes with a new version. [Download the latest version](/get/axisvm-toolbox/zip) and install it again. The version and its date are on the [product page](/tools/axisvm-toolbox).
:::

## Everything in one minute

@[video]({FILMS}toolbox.mp4)

## The tools

{body(table)}
## Where to next

- [Install the toolbox]({PAGE}install)
- [All films]({PAGE}videos)
- [Rhino commands]({PAGE}rhino-commands) and [Grasshopper components]({PAGE}grasshopper)
- [Use it with an AI assistant]({PAGE}assistant)
""")
keep["overview"].update(summary="AxisVM add-ons, a Rhino plug-in, Grasshopper components and a link for AI assistants.")
groups = {}
for n, f in films.items(): groups.setdefault(f["group"], []).append(n)
order = [g for g in ("Rhino and AxisVM", "Grasshopper", "Load panels", "Members", "Timber", "Timber joints", "Results", "AI assistants") if g in groups]
write("videos", "Films with subtitles, one for each tool. Each one starts with what you can do, then shows every step on real windows: what to select, what to type, and what the options mean.\n\n## Everything in one minute\n\n@[video](" + FILMS + "toolbox.mp4)\n\n" + "\n".join(
    f"## {g}\n\n" + (f"All {len(groups[g])} in one film:\n\n@[video]({FILMS}group-{g.lower().replace(' ', '-')}.mp4)\n\n" if len(groups[g]) > 1 else "") + "\n".join(f"### {films[n]['title']}\n\n{films[n]['sub']}.\n\n@[video]({FILMS}{n}.mp4)\n" for n in groups[g]) for g in order))
keep["videos"] = {"slug": "videos", "title": "Films", "section": "Getting started", "summary": "Every tool in a short film with subtitles.", "sort": 15}
json.dump(sorted(keep.values(), key=lambda p: p["sort"]), open(os.path.join(out, "index.json"), "w", encoding="utf-8", newline="\n"), ensure_ascii=False, indent=2)

pictures = os.path.join(SITE, "public", "media", "docs", "axisvm-toolbox"); used = set(re.findall(re.escape(MEDIA) + r"([^)\s]+)", "".join(open(os.path.join(out, f), encoding="utf-8").read() for f in os.listdir(out) if f.endswith(".md"))))
have = {os.path.relpath(os.path.join(d, f), pictures).replace(os.sep, "/") for d, _, fs in os.walk(pictures) for f in fs}
for f in sorted((used | have) - {"install/axisvm-tools.svg"}):
    src = os.path.join(DOCS, "images", f)
    if os.path.exists(src): os.makedirs(os.path.dirname(os.path.join(pictures, f)), exist_ok=True); shutil.copyfile(src, os.path.join(pictures, f))
    elif f in used and f not in have: raise SystemExit("no picture " + f)
    elif f in have: print("not in the guide any more:", f)
cards = os.path.join(ROOT, "dist", "films", "cards"); n = 0
for f in os.listdir(cards) if os.path.isdir(cards) else []: shutil.copyfile(os.path.join(cards, f), os.path.join(SITE, "public", "media", "addons", f)); n += 1
print(f"{len(keep)} pages, {len(used)} pictures, {n} card files")
