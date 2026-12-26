"""How-to films of the toolbox from the pictures scripts/Capture-Films.ps1 takes (real runs: every scene also checks its result).

    python "AxisVM plugin/docs/videos/make.py" --raw FOLDER --out FOLDER [--words cards.json] [film ...]

films.json holds the words (cards.json those of the short films for the cards on the website): title, sub, icon, group, scenes, "can" (a list: what you can do with it), "tips" (a list: good to know) and the steps. A step is
[caption, subtitle], or {"cap", "say", "beats": [[control, subtitle], ...], "cmd", "chapter"}: each beat puts a frame round one control of the window, found by its
text, and moves the picture to it when it is small; cmd is typed in the command line of Rhino ("AxLine > what Rhino asks next"), or shown as a way through a menu ("menu: Add-ons > N. Results"). "scene/step" goes before "step".
A step that is not in the file is left out.
Writes NAME.mp4 (1920 x 1080, 30 fps, H.264, no sound, subtitles in the picture), NAME.srt and the poster NAME.jpg. Same look as the Nextra.fem films."""
import glob, json, os, subprocess, sys
from concurrent.futures import ProcessPoolExecutor
import imageio_ffmpeg
from PIL import Image, ImageChops, ImageDraw, ImageFilter, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__)); ICONS = os.path.join(HERE, "..", "images")
W, H, OUT, FPS, CAP = 1920, 984, 1080, 30, 130
BODY = H - CAP - 4
INK, MUTED, ACCENT, LINE, HOT = (24, 32, 44), (98, 112, 130), (15, 108, 189), (223, 229, 236), (240, 120, 20)
PRODUCT = "Nextra Toolbox for AxisVM"
COMMANDS = {"AxPoint": "supports and loads on points", "AxLine": "beams, ribs, trusses, springs, links and hinges", "AxDomain": "slabs, walls and load panels", "AxLibrary": "materials, sections and load cases of this file",
            "AxVisualize": "show the structure in the view", "AxPickup": "copy properties to other objects", "AxLayerTidyUp": "sort the objects into layers", "AxUpdateGuid": "new ids for copied objects",
            "AxClear": "take the structure off again", "AxExport": "write a file for AxisVM", "AxLink": "keep Rhino and AxisVM in step", "AxResults": "results of AxisVM on the model", "Grasshopper": "open Grasshopper"}

def font(size, bold=True): return ImageFont.truetype("C:/Windows/Fonts/" + ("segoeuib.ttf" if bold else "segoeui.ttf"), size)
def ease(u): return u * u * (3 - 2 * u)
def read_time(text): return .7 + len(text) / 17
def fit(im, w, h, most=9): k = min(w / im.width, h / im.height, most); return im.resize((round(im.width * k), round(im.height * k)), Image.LANCZOS)
def shrink(g, text, size, width, bold=True):
    while g.textlength(text, font=font(size, bold)) > width: size -= 2
    return font(size, bold)

def load(raw, scenes):
    """every picture of the scenes; "scene:..step" stops after the step, "scene:step.." starts at it"""
    out = []
    for d in scenes:
        d, _, part = d.partition(":"); a = [dict(s, dir=os.path.join(raw, d)) for s in json.load(open(os.path.join(raw, d, "shots.json"), encoding="utf-8"))]; first, _, last = part.partition(".."); names = [s["step"] for s in a]
        if first: a = a[names.index(first):]; names = [s["step"] for s in a]
        if last: a = a[:len(names) - names[::-1].index(last)]
        for s in a:
            if s["kind"] == "page":    # a page of a report: its picture
                import fitz
                p = fitz.open(os.path.join(s["dir"], s["file"]))[s["page"] - 1].get_pixmap(dpi=200); im = Image.frombytes("RGB", (p.width, p.height), p.samples); s["kind"], s["file"] = "form", s["file"][:-4] + "_p%d.png" % s["page"]; im.save(os.path.join(s["dir"], s["file"])); s["size"] = im.size
        out += a
    return out

class Film:
    def __init__(self, name, words, raw, out):
        self.name, self.words, self.raw, self.out = name, words, raw, out
        self.last, self.frames, self.step, self.caption, self.sub, self.lines = None, 0, 0, "", "", []
        self.mouse = (W * .82, H * .9); self.band = None; self.boxes = {}; self.marks = []
        self.p = subprocess.Popen([imageio_ffmpeg.get_ffmpeg_exe(), "-y", "-loglevel", "error", "-f", "rawvideo", "-pix_fmt", "rgb24", "-s", f"{W}x{OUT}", "-r", str(FPS), "-i", "-", "-an", "-c:v", "libx264", "-preset", "veryfast", "-crf", "18", "-threads", "2", "-pix_fmt", "yuv420p", "-movflags", "+faststart", self.path("mp4")], stdin=subprocess.PIPE)
    def path(self, ext): return os.path.join(self.out, f"{self.name}.{ext}")

    def say(self, text):
        now = self.frames / FPS
        if self.lines: self.lines[-1][1] = now
        self.lines.append([now, now, text]); band = Image.new("RGB", (W, OUT - H), INK)
        if text: g = ImageDraw.Draw(band); g.text((W / 2, (OUT - H) / 2 - 2), text, font=shrink(g, text, 42, W - 120, False), fill="white", anchor="mm")
        self.band = band
    def put(self, im, n=1):
        full = Image.new("RGB", (W, OUT)); full.paste(im, (0, 0)); full.paste(self.band, (0, H)); data = full.tobytes()
        for _ in range(n): self.p.stdin.write(data)
        self.frames += n
    def show(self, im, seconds, fade=.3):
        n = round(fade * FPS) if self.last is not None else 0
        for k in range(1, n + 1): self.put(Image.blend(self.last, im, ease(k / n)))
        self.put(im, max(1, round(seconds * FPS))); self.last = im

    def bar(self, im):
        g = ImageDraw.Draw(im); g.rectangle((0, 0, W, CAP), fill="white"); g.ellipse((48, 35, 108, 95), fill=ACCENT); g.text((78, 64), str(self.step), font=font(34), fill="white", anchor="mm")
        right = g.textlength(PRODUCT, font=font(28)); g.text((W - 48, 65), PRODUCT, font=font(28), fill=MUTED, anchor="rm")
        g.text((132, 64), self.caption, font=shrink(g, self.caption, 50, W - 132 - right - 90), fill=INK, anchor="lm"); g.line((0, CAP, W, CAP), fill=LINE, width=2); return im
    def crop(self, folder):
        """the part of the window with the structure in it, the same for every picture of a scene; the info box and the axis cross of AxisVM do not count"""
        if folder not in self.boxes:
            box = None
            for f in glob.glob(os.path.join(folder, "*_model.png")):
                m = Image.open(f).convert("RGB"); g = ImageChops.darker(ImageChops.darker(*m.split()[:2]), m.split()[2]).point(lambda v: 255 if v < 165 else 0); d = ImageDraw.Draw(g)
                if not os.path.basename(folder).startswith(("rhino-", "gh-")) or m.width != 1920: d.rectangle((0, 0, 260, 90), fill=0); d.rectangle((0, m.height - 190, 170, m.height), fill=0)
                b = g.getbbox()
                if b: box = b if box is None else (min(box[0], b[0]), min(box[1], b[1]), max(box[2], b[2]), max(box[3], b[3]))
            if box is None: box = (0, 0, m.width, m.height)
            w, h, pad = box[2] - box[0], box[3] - box[1], .07 * (box[2] - box[0]); r = W / (H - CAP - 6); w, h = w + 2 * pad, h + pad; w, h = max(w, h * r), max(h, w / r); x, y = (box[0] + box[2]) / 2, (box[1] + box[3]) / 2; self.boxes[folder] = tuple(round(v) for v in (x - w / 2, y - h / 2, x + w / 2, y + h / 2))
        return self.boxes[folder]
    def model(self, file, numbers=()):
        im = Image.new("RGB", (W, H), "white"); src = Image.open(file).convert("RGB"); x0, y0, x1, y1 = self.crop(os.path.dirname(file)); g = ImageDraw.Draw(src)
        if src.width != 1920: g.rectangle((0, 0, 260, 90), fill="white")
        part = Image.new("RGB", (x1 - x0, y1 - y0), "white"); part.paste(src, (-x0, -y0)); p = fit(part, W, H - CAP - 6); im.paste(p, ((W - p.width) // 2, CAP + 4 + (H - CAP - 4 - p.height) // 2)); g = ImageDraw.Draw(im); y = CAP + 34
        for t in numbers:
            a, b = t.split("=", 1); w = max(g.textlength(a, font=font(26, False)), g.textlength(b, font=font(42))) + 48
            g.rounded_rectangle((W - 40 - w, y, W - 40, y + 112), 16, fill="white", outline=LINE, width=2); g.text((W - 64, y + 14), a, font=font(26, False), fill=MUTED, anchor="ra"); g.text((W - 64, y + 48), b, font=font(42), fill=INK, anchor="ra"); y += 128
        return im
    def pointer(self, im, x, y, ring=0.):
        im = im.copy(); g = ImageDraw.Draw(im)
        if ring > 0: r = 14 + 34 * (1 - ring); g.ellipse((x - r, y - r, x + r, y + r), outline=ACCENT, width=6)
        s = [(x + p * 1.15, y + q * 1.15) for p, q in [(0, 0), (0, 40), (10, 31), (17, 47), (24, 44), (17, 28), (30, 28)]]; g.polygon(s, fill="white"); g.line(s + s[:1], fill=(20, 20, 20), width=4, joint="curve"); return im
    # ---- a window or a canvas is a "world", larger than the screen; the camera looks at a part of it
    def world(self, back, shot, file):
        """returns the picture and the function from the pixels of the file to those of the world"""
        d = Image.open(file).convert("RGB")
        if shot["kind"] == "canvas":
            w = max(d.width, round(d.height * W / BODY)); h = max(d.height, round(w * BODY / W)); im = Image.new("RGB", (w, h), "white"); x, y = (w - d.width) // 2, (h - d.height) // 2; im.paste(d, (x, y)); return im, lambda r: (x + r[0], y + r[1], r[2], r[3])
        body = back.crop((0, CAP + 4, W, H)).filter(ImageFilter.GaussianBlur(3)); im = Image.blend(body, Image.new("RGB", body.size, (236, 240, 245)), .62).resize((2 * W, 2 * BODY), Image.BILINEAR)
        k = min((2 * W - 440) / d.width, (2 * BODY - 92) / d.height, 3.4); p = d.resize((round(d.width * k), round(d.height * k)), Image.LANCZOS); x, y = (2 * W - p.width) // 2, (2 * BODY - p.height) // 2
        shade = Image.new("L", im.size, 0); ImageDraw.Draw(shade).rectangle((x + 8, y + 28, x + p.width + 8, y + p.height + 28), fill=120); im.paste((30, 44, 62), (0, 0), shade.filter(ImageFilter.GaussianBlur(36))); im.paste(p, (x, y)); return im, lambda r: (x + r[0] * k, y + r[1] * k, r[2] * k, r[3] * k)
    @staticmethod
    def whole(world): return (0, 0, world.width, world.height)
    @staticmethod
    def look(world, now, r, room=2.2, least=1.0):
        """the view for the frame r: the one of now when r is already large enough in it"""
        x, y, w, h = r; inside = x > now[0] + 8 and y > now[1] + 8 and x + w < now[0] + now[2] - 8 and y + h < now[1] + now[3] - 8
        if inside and (h / now[3] > .045 or now[2] <= world.width / 1.7) and w / now[2] > .06 and now[2] < W * least * 1.35 + (0 if least < 1 else 9e9): return now
        vw = min(world.width, max(W * least, w * room, h * room * W / BODY)); vh = vw * BODY / W
        return (min(max(0, x + w / 2 - vw / 2), world.width - vw), min(max(0, y + h / 2 - vh / 2), world.height - vh), vw, vh)
    def view(self, world, v):
        im = Image.new("RGB", (W, H), "white"); im.paste(world.resize((W, BODY), Image.LANCZOS if v[2] > W else Image.BICUBIC, box=(max(0, v[0]), max(0, v[1]), min(world.width, v[0] + v[2]), min(world.height, v[1] + v[3]))), (0, CAP + 4)); return self.bar(im)
    @staticmethod
    def seen(v, r): k = W / v[2]; return ((r[0] - v[0]) * k, CAP + 4 + (r[1] - v[1]) * k, r[2] * k, r[3] * k)
    def move(self, world, a, b, seconds=.7):
        if a == b: return
        n = round(seconds * FPS)
        for k in range(1, n + 1): u = ease(k / n); self.last = self.view(world, tuple(p + (q - p) * u for p, q in zip(a, b))); self.put(self.last)
    def frame(self, im, r, on=1.):
        """a frame round the part that is spoken of; the rest a little darker"""
        x, y, w, h = r; box = (max(4, x - 9), max(CAP + 8, y - 9), min(W - 4, x + w + 9), min(H - 4, y + h + 9)); dark = Image.blend(im, Image.new("RGB", im.size, (40, 52, 68)), .15 * on); dark.paste(im.crop((0, 0, W, CAP + 3)), (0, 0)); m = Image.new("L", im.size, 0); ImageDraw.Draw(m).rounded_rectangle(box, 12, fill=255)
        dark.paste(im, (0, 0), m); g = ImageDraw.Draw(dark); g.rounded_rectangle(box, 12, outline=tuple(round(a + (b - a) * on) for a, b in zip((255, 255, 255), HOT)), width=6); return dark
    @staticmethod
    def find(shot, text):
        """the control with this text and what stands at its right, in pixels of the file; "=text" for the control alone, a list for several"""
        if isinstance(text, str) and text.startswith("#part "): x, y, w, h = (float(t) for t in text.split()[1:]); a, b = shot["size"]; return (x * a, y * b, w * a, h * b)    # shares of a report page
        if text == "#picture": return max((c[1:5] for c in shot["controls"] if not c[0] and c[5] == "Other" and c[3] > 150 and c[4] > 150), key=lambda c: c[0])    # the drawing at the right of the window
        if isinstance(text, list): r = [Film.find(shot, t) for t in text]; x, y = min(q[0] for q in r), min(q[1] for q in r); return (x, y, max(q[0] + q[2] for q in r) - x, max(q[1] + q[3] for q in r) - y)
        alone = text.startswith("="); t = text.lstrip("=").lower().rstrip(":"); all_ = shot.get("controls") or []; clean = lambda s: s.replace("&", "").strip().rstrip(":").lower()
        hit = [c for c in all_ if clean(c[0]) == t] or [c for c in all_ if clean(c[0]).startswith(t)] or [c for c in all_ if t in clean(c[0])]
        if not hit: raise SystemExit(f"{shot['dir']} {shot['step']}: no control \"{text}\"; there are {[c[0] for c in all_]}")
        c = hit[0]; x, y, w, h = c[1:5]
        if alone or c[5] != "Label": return (x, y, w, h)
        right = [q for q in all_ if q[5] != "Label" and q[6] == c[6] and q[1] >= x + w - 12 and q[2] < y + h and q[2] + q[4] > y and q[4] < 130]
        if not right: right = [q for q in all_ if q[5] in ("Combo", "Text") and q[1] >= x + w - 12 and q[1] < x + w + 260 and q[2] < y + h and q[2] + q[4] > y and q[4] < 60]
        below = [q for q in all_ if q[5] != "Label" and q[6] == c[6] and y + h - 4 <= q[2] < y + h + 14 and q[1] < x + w and q[1] + q[3] > x and q[4] < 130] if not right else []
        for q in right + below: x, y, w, h = min(x, q[1]), min(y, q[2]), max(x + w, q[1] + q[3]) - min(x, q[1]), max(y + h, q[2] + q[4]) - min(y, q[2])
        return (x, y, w, h)
    def typed(self, back, text):
        """Rhino's command line: what is typed letter by letter, the commands that Rhino offers, Enter, and what Rhino asks next ("AxLine > Select curves"). "menu: A > B" is a way through a menu."""
        f, small = font(38, False), font(30, False); g0 = ImageDraw.Draw(back)
        if text.startswith("menu:"):
            parts = [t.strip() for t in text[5:].split(">")]; w = sum(g0.textlength(t, font=font(42)) + 110 for t in parts); x, y = (W - w) / 2, CAP + 90
            for n in range(1, len(parts) + 1):
                im = back.copy(); g = ImageDraw.Draw(im); at = x; g.rounded_rectangle((x - 40, y - 24, x + w + 10, y + 124), 20, fill="white", outline=LINE, width=3)
                for i, t in enumerate(parts[:n]):
                    q = g.textlength(t, font=font(42)); on = i == n - 1; g.rounded_rectangle((at, y, at + q + 56, y + 100), 14, fill=ACCENT if on else (235, 241, 248)); g.text((at + 28, y + 48), t, font=font(42), fill="white" if on else INK, anchor="lm"); at += q + 110
                    if i < len(parts) - 1: g.polygon([(at - 40, y + 34), (at - 40, y + 66), (at - 18, y + 50)], fill=MUTED)
                self.show(im, .75, .15)
            return
        name, _, ask = (t.strip() for t in text.partition(">")); top = CAP + 6
        def line(im, words, caret=True, prompt="Command: "):
            g = ImageDraw.Draw(im); g.rectangle((0, top, W, top + 74), fill="white"); g.line((0, top + 74, W, top + 74), fill=(150, 160, 172), width=3); g.text((40, top + 37), prompt, font=f, fill=(70, 82, 98), anchor="lm"); x = 40 + g.textlength(prompt, font=f); g.text((x, top + 37), words, font=font(38), fill=INK, anchor="lm")
            if caret: e = x + g.textlength(words, font=font(38)) + 5; g.rectangle((e, top + 16, e + 3, top + 58), fill=INK)
            return g, x
        def key(g, on): x, y = W - 260, top + 108; g.rounded_rectangle((x, y, x + 210, y + 84), 14, fill=HOT if on else "white", outline=HOT, width=5); g.text((x + 105, y + 41), "Enter", font=font(42), fill="white" if on else HOT, anchor="mm")
        im = back.copy(); line(im, ""); self.show(im, .5, .15)
        for k in range(1, len(name) + 1):
            im = back.copy(); offers = sorted((c for c in COMMANDS if c.lower().startswith(name[:k].lower()) and k > 1), key=lambda c: c != name)[:12]
            g, x = line(im, name[:k])
            if offers:
                g.rectangle((x - 10, top + 76, x + 1120, top + 88 + 50 * len(offers)), fill="white", outline=(150, 160, 172), width=2)
                for i, c in enumerate(offers):
                    y = top + 82 + 50 * i
                    if i == 0: g.rectangle((x - 7, y, x + 1117, y + 49), fill=(205, 226, 246))
                    g.text((x, y + 25), c, font=font(32), fill=INK, anchor="lm"); g.text((x + 330, y + 25), COMMANDS[c], font=small, fill=MUTED, anchor="lm")
            key(g, False); self.put(im, 21 if k == 2 else 4)
        self.put(im, 14)
        for on in (True, True, False): g = ImageDraw.Draw(im); key(g, on); self.put(im, 6)
        self.last = im
        if ask: im = back.copy(); line(im, "", prompt=ask + (" " if ask.endswith(":") else ": ")); self.show(im, max(1.2, read_time(ask)), .1)
    def card(self, head, lines, say=""):
        """a list that fills line by line"""
        self.say(say); icon = self.icon(96); top = 250; step = min(104, (H - top - 40) / len(lines)); size = shrink(ImageDraw.Draw(Image.new("RGB", (9, 9))), max(lines, key=len), 44, W - 420, False)
        for n in range(len(lines) + 1):
            im = Image.new("RGB", (W, H), "white"); g = ImageDraw.Draw(im); g.rectangle((0, 0, 18, H), fill=ACCENT)
            if icon: im.paste(icon, (130, 82), icon)
            g.text((130 + (126 if icon else 0), 130), head, font=font(66), fill=INK, anchor="lm")
            for i, t in enumerate(lines[:n]): y = top + step * i + step / 2 - 10; g.ellipse((140, y - 9, 158, y + 9), fill=HOT if i == n - 1 else ACCENT); g.text((196, y), t, font=size, fill=INK, anchor="lm")
            if n: self.show(im, max(.7, read_time(lines[n - 1]) * .8), .2)
            else: self.show(im, .3)
        self.show(self.last, .8, 0)
    def chapter(self, text):
        im = Image.new("RGB", (W, H), INK); g = ImageDraw.Draw(im); g.text((W / 2, H / 2 - 10), text, font=shrink(g, text, 84, W - 240), fill="white", anchor="mm"); g.rectangle((W / 2 - 70, H / 2 + 66, W / 2 + 70, H / 2 + 74), fill=ACCENT); self.say(""); self.show(im, 1.3); self.marks.append((self.frames / FPS - 1.3, text)); self.caption = ""
    def go(self, im, b, seconds=.55):
        a = self.mouse; n = round(seconds * FPS)
        if a != b:
            for k in range(1, n + 1): u = ease(k / n); self.put(self.pointer(im, a[0] + (b[0] - a[0]) * u, a[1] + (b[1] - a[1]) * u))
        for k in range(9): self.put(self.pointer(im, *b, ring=1 - k / 9 + .01))
        self.mouse = b; self.last = self.pointer(im, *b)

    def title(self, back):
        im = Image.new("RGB", (W, H), "white"); g = ImageDraw.Draw(im); b = fit(back, W, 590); im.paste(b, ((W - b.width) // 2, 0)); g.rectangle((0, 590, W, H), fill=INK)
        t = self.words["title"]; f = shrink(g, t, 92, W - 420); w = g.textlength(t, font=f); icon = self.icon(110); x = (W - w - (150 if icon else 0)) / 2
        if icon: im.paste(icon, (round(x), 700), icon); x += 150
        g.text((x, 754), t, font=f, fill="white", anchor="lm"); g.text((W / 2, 880), self.words["sub"], font=shrink(g, self.words["sub"], 42, W - 200, False), fill=(190, 203, 220), anchor="mm")
        self.say(""); self.show(im, 2.2); im.save(self.path("jpg"), quality=88)
    def icon(self, size):
        n = self.words.get("icon"); f = os.path.join(ICONS, f"{n}-icon.png") if n else ""
        return Image.open(f).convert("RGBA").resize((size, size), Image.NEAREST) if os.path.exists(f) else None
    def end(self):
        im = Image.new("RGB", (W, H), "white"); g = ImageDraw.Draw(im); icon = self.icon(190)
        if icon: im.paste(icon, ((W - 190) // 2, 180), icon)
        g.text((W / 2, 470), PRODUCT, font=font(84), fill=INK, anchor="mm"); g.text((W / 2, 580), "Free, for AxisVM X8 and AxisVM 2027. Rhino 8 for the import and export.", font=font(38, False), fill=MUTED, anchor="mm")
        g.text((W / 2, 690), "nextra.studio/tools/axisvm-toolbox", font=font(46), fill=ACCENT, anchor="mm"); self.say("New functions come with a new version: download and install again to get them."); self.show(im, 3.2)

    def make(self):
        shots = load(self.raw, self.words["scenes"])
        steps = self.words["steps"]; key = lambda s: next((k for k in (os.path.basename(s["dir"]) + "/" + s["step"], s["step"]) if k in steps), None); use = [s for s in shots if key(s)]; missing = set(steps) - {k for s in shots for k in (s["step"], os.path.basename(s["dir"]) + "/" + s["step"])}
        if missing: raise SystemExit(f"{self.name}: no picture for {sorted(missing)}")
        file = lambda s: os.path.join(s["dir"], s["file"]); hook = next((s for s in reversed(use) if self.words.get("hook") in (s["step"], os.path.basename(s["dir"]) + "/" + s["step"])), None) or [s for s in use if s["kind"] == "model"][-1]
        self.title(self.model(file(hook)).crop((0, CAP + 4, W, H)) if hook["kind"] == "model" else self.view(*(lambda w: (w, self.whole(w)))(self.world(None, dict(hook, kind="canvas"), file(hook))[0])).crop((0, CAP + 4, W, H)))
        if self.words.get("can"): self.card("What you can do", self.words["can"])
        back = None; text = None; world = None; at_now = None; before = None
        for i, s in enumerate(use):
            v = steps[key(s)]; v = v if isinstance(v, dict) else {"cap": v[0], "say": (v + [None])[1]}; cap, sub, beats = v.get("cap"), v.get("say"), v.get("beats") or []
            if v.get("chapter"): self.chapter(v["chapter"]); world = None
            if cap and cap != self.caption: self.step += 1; self.caption = cap
            start = self.frames
            if not sub and not beats and cap and cap != text: sub = cap + "."
            if sub: self.say(sub)
            text = cap or text; last = i == len(use) - 1; nxt = None if last else steps[key(use[i + 1])]; more = lambda: self.show(self.last, max(hold, (read_time(sub) if sub else 0) - (self.frames - start) / FPS), 0)
            silent = not last and not v.get("cmd") and not beats and not (nxt if isinstance(nxt, dict) else {"say": (nxt + [None])[1]}).get("say") and not (isinstance(nxt, dict) and nxt.get("beats"))    # the subtitle goes on over the next picture
            if s["kind"] == "model":
                back = self.bar(self.model(file(s), s["numbers"])); plain = self.bar(self.model(file(s))) if s["numbers"] else back; world = None; self.show(plain if v.get("cmd") else back, .1); hold = 1.1
                if v.get("cmd"):    # the numbers would lie under the command line
                    self.typed(plain, v["cmd"])
                    if s["numbers"]: self.show(back, .1)
                for on, say in beats: self.say(say); self.show(back, read_time(say), 0)
            else:
                if v.get("cmd") and back is not None: here = self.bar(plain.copy()); self.show(here, .1); self.typed(here, v["cmd"])
                was, w0 = world, at_now; world, place = self.world((back or Image.new("RGB", (W, H), "white")).copy(), s, file(s)); hold = .35
                near = .62 if s["kind"] == "canvas" else min(1., max(.6, place((0, 0, 1, 1))[2] / 1.7))    # components are small, and so is the text of a tall window: go nearer
                keep = was is not None and was.size == world.size and before == s.get("title"); want = place(s["view"]) if s.get("view") else None
                at_now = w0 if keep else self.look(world, self.whole(world), want, 1.12, .8) if want else self.whole(world); self.show(self.view(world, at_now), .1, .2)
                if keep and want: goal = self.look(world, (0, 0, 1, 1), want, 1.12, .8); self.move(world, at_now, goal); at_now = goal
                elif keep and not beats and s["kind"] == "form": self.move(world, at_now, self.whole(world), .5); at_now = self.whole(world)
                before = s.get("title")
                for on, say in beats:
                    self.say(say); t0 = self.frames
                    if on:
                        r = place(self.find(s, on)); goal = self.look(world, (0, 0, 1, 1), r, 1.08, .55) if str(on).startswith("#part") else self.look(world, at_now, r, least=near); self.move(world, at_now, goal); at_now = goal; im = self.view(world, at_now); q = self.seen(at_now, r)
                        for k in range(1, 8): self.put(self.frame(im, q, k / 7))
                        self.last = self.frame(im, q)
                    else: self.show(self.view(world, at_now), .1, .2)
                    self.show(self.last, max(.8, read_time(say) - (self.frames - t0) / FPS), 0)
                if s.get("at") and not v.get("still"):
                    r = place(s["at"]); goal = self.look(world, at_now, r, least=near); self.move(world, at_now, goal); at_now = goal; q = self.seen(at_now, r); im = self.view(world, at_now); im = self.frame(im, q) if q[2] < W * .7 else im
                    self.show(im, .05, .15); self.go(im, (q[0] + min(q[2] * .6, 180), q[1] + min(q[3] * .6, 60)))
                sub = sub if not beats else None
            if silent: self.show(self.last, hold, 0)
            else: more()
        if self.words.get("tips"): self.card("Good to know", self.words["tips"])
        self.end(); self.say(""); self.p.stdin.close()
        if self.p.wait(): raise SystemExit(f"{self.name}: ffmpeg failed")
        stamp = lambda t: "%02d:%02d:%02d,%03d" % (t // 3600, t // 60 % 60, t % 60, round(t % 1 * 1000) % 1000)
        with open(self.path("srt"), "w", encoding="utf-8") as f:
            for n, (a, b, t) in enumerate([l for l in self.lines if l[2]], 1): f.write(f"{n}\n{stamp(a)} --> {stamp(b)}\n{t}\n\n")
        if self.marks:
            with open(self.path("chapters.txt"), "w", encoding="utf-8") as f: f.writelines("%d:%02d %s\n" % (t // 60, t % 60, n) for t, n in self.marks)
        return f"{self.name}: {self.frames / FPS:.1f} s, {self.step} steps"

def one(job): return Film(*job).make()
if __name__ == "__main__":
    a = sys.argv[1:]; raw, out = a[a.index("--raw") + 1], a[a.index("--out") + 1]; names = [x for i, x in enumerate(a) if not x.startswith("--") and (i == 0 or a[i - 1] not in ("--raw", "--out", "--words"))]
    films = json.load(open(os.path.join(HERE, a[a.index("--words") + 1] if "--words" in a else "films.json"), encoding="utf-8")); os.makedirs(out, exist_ok=True)
    with ProcessPoolExecutor(3) as pool:
        for r in pool.map(one, [(n, films[n], raw, out) for n in names or films]): print(r)
