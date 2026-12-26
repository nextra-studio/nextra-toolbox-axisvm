"""One film per group, and the short things for the website, joined from the films of make.py.

    python "AxisVM plugin/docs/videos/make.py" --raw RAW --out dist/films
    python "AxisVM plugin/docs/videos/make.py" --raw RAW --out dist/films/short --words cards.json
    python "AxisVM plugin/docs/videos/groups.py" dist/films

Writes group-NAME.mp4/.srt (the films of a group one after the other, one end card). From the short films in the folder short: toolbox.mp4 (every film's title and
its result, about a minute) and cards/NAME.mp4/.jpg (small and light, for the cards on the website)."""
import json, os, re, subprocess, sys
from concurrent.futures import ThreadPoolExecutor
import imageio_ffmpeg

HERE = os.path.dirname(os.path.abspath(__file__)); FF = imageio_ffmpeg.get_ffmpeg_exe(); END = 3.5     # the end card with its fade, see Film.end
ORDER = ["Rhino and AxisVM", "Grasshopper", "Load panels", "Members", "Timber", "Timber joints", "Results", "AI assistants"]
def run(*a): subprocess.run([FF, "-y", "-loglevel", "error", *a], check=True)
def length(f): h, m, s = re.search(r"Duration: (\d+):(\d+):([\d.]+)", subprocess.run([FF, "-i", f], capture_output=True, text=True).stderr).groups(); return int(h) * 3600 + int(m) * 60 + float(s)
def seconds(t): h, m, s = t.replace(",", ".").split(":"); return int(h) * 3600 + int(m) * 60 + float(s)
def stamp(t): ms = round(t * 1000); return "%02d:%02d:%02d,%03d" % (ms // 3600000, ms // 60000 % 60, ms // 1000 % 60, ms % 1000)
def subs(f): return [(seconds(a), seconds(b), t.strip()) for a, b, t in re.findall(r"(\S+) --> (\S+)\n(.*?)\n\n", open(f, encoding="utf-8").read() + "\n\n", re.S)]

def join(out, pieces, target, crf="20"):
    """pieces: (film, from, to)"""
    args, chain, at, lines = [], "", 0, []
    for i, (n, a, b) in enumerate(pieces):
        args += ["-ss", f"{a:.3f}", "-t", f"{b - a:.3f}", "-i", os.path.join(out, n + ".mp4")]; chain += f"[{i}:v]"
        lines += [(at + max(p, a) - a, at + min(q, b) - a, t) for p, q, t in subs(os.path.join(out, n + ".srt")) if q > a + .05 and p < b - .05]; at += b - a
    run(*args, "-filter_complex", f"{chain}concat=n={len(pieces)}:v=1[v]", "-map", "[v]", "-c:v", "libx264", "-preset", "medium", "-crf", crf, "-threads", "4", "-pix_fmt", "yuv420p", "-movflags", "+faststart", os.path.join(out, target + ".mp4"))
    with open(os.path.join(out, target + ".srt"), "w", encoding="utf-8") as f:
        for n, (a, b, t) in enumerate(lines, 1): f.write(f"{n}\n{stamp(a)} --> {stamp(b)}\n{t}\n\n")
    return f"{target}: {at:.0f} s, {len(pieces)} pieces"

# films without a short one: their title and the picture at this subtitle go into toolbox.mp4, before the results
NEW = {"joist-section": "The name tells what is inside", "joist-check": "The worst span in full", "floor-vibration": "Look at one mode", "panel-fasteners": "Where the screws are", "stud-wall-brace": "The wall is now studs", "connection-kinds": "or with timber on both sides", "connection-plates": "The plate follows the slope", "connection-angles": "The dowels take pull", "reports": "You can follow and check"}

def words(file): return json.load(open(os.path.join(HERE, file), encoding="utf-8"))
def by_group(films): return [(g, [n for n in films if films[n]["group"] == g]) for g in ORDER if any(f["group"] == g for f in films.values())]

if __name__ == "__main__":
    out = sys.argv[1]; short = os.path.join(out, "short"); os.makedirs(os.path.join(out, "cards"), exist_ok=True); jobs = []
    films = words("films.json"); long = {n: length(os.path.join(out, n + ".mp4")) for n in films}
    for g, names in by_group(films):
        if len(names) > 1: jobs.append(lambda names=names, g=g: join(out, [(n, 0, long[n] - (END if n != names[-1] else 0)) for n in names], "group-" + g.lower().replace(" ", "-"), "27"))
    cards = words("cards.json"); small = {n: length(os.path.join(short, n + ".mp4")) for n in cards}; every = [n for _, names in by_group(cards) for n in names]; last = every[-1]
    begin = lambda n: next(a for a, _, s in subs(os.path.join(out, n + ".srt")) if s.startswith(NEW[n])) + 1.; late = [p for n in NEW for p in ((os.path.join("..", n), 0, 1.9), (os.path.join("..", n), begin(n), begin(n) + 1.9))]
    parts = [p for n in every for p in ((late if n == last else []) + [(n, 0, 1.9), (n, small[n] - END - 1.9, small[n] - END - .05)])]; first = len(jobs); jobs.append(lambda: join(short, parts + [(last, small[last] - 3.3, small[last])], os.path.join("..", "toolbox")))
    def card(n):
        run("-t", f"{small[n] - END:.3f}", "-i", os.path.join(short, n + ".mp4"), "-vf", "scale=960:-2,fps=15", "-c:v", "libx264", "-preset", "slow", "-crf", "29", "-threads", "3", "-pix_fmt", "yuv420p", "-movflags", "+faststart", os.path.join(out, "cards", n + ".mp4"))
        run("-i", os.path.join(short, n + ".jpg"), "-vf", "scale=960:-2", "-q:v", "4", os.path.join(out, "cards", n + ".jpg")); return f"card {n}"
    jobs += [lambda n=n: card(n) for n in cards]
    if "toolbox" in sys.argv[2:]: jobs = jobs[first:first + 1]    # only this film
    with ThreadPoolExecutor(3) as pool:
        for r in pool.map(lambda j: j(), jobs): print(r, flush=True)
