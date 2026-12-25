"""The main picture of the tool page: one building on its way from Rhino to AxisVM and back, cut out and laid over a Grasshopper definition.

    python "AxisVM plugin/docs/videos/hero.py" --raw FOLDER OUT-cut.webp        FOLDER: the pictures of Capture-Films.ps1 and Capture-RhinoFilms.ps1

Same recipe as cutout.py of Nextra.fem. The name must end in -cut.webp: the website shows such a picture without a white card."""
import glob, json, os, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__)); W, H = 1600, 1000
# scene, step, width in the picture, centre; the last one lies in front
LAYERS = [("rhino-visualize", "snow", 520, 320, 265), ("one-way-create", "moment", 820, 1130, 270), ("rhino-import", "result", 560, 1230, 725), ("rhino-import", "deflection", 720, 570, 715)]

def picture(raw, scene, step):
    s = [x for x in json.load(open(os.path.join(raw, scene, "shots.json"), encoding="utf-8")) if x["kind"] == "model" and x["step"] == step][-1]
    im = Image.open(os.path.join(raw, scene, s["file"])).convert("RGB"); d = ImageDraw.Draw(im); w, h = im.size
    if not scene.startswith("rhino-visualize"): d.rectangle((0, 0, 260, 90), fill="white"); d.rectangle((0, h - 190, 190, h), fill="white"); d.rectangle((w - 190, 0, w, h), fill="white")     # info box, axis cross, colour legend of AxisVM
    return im

def cut(im):
    """white and the pale grid become transparent; at the edges the white is taken out of the colour again"""
    a = np.asarray(im).astype(float); low = a.min(axis=2); pale = (low > 205) & (a.max(axis=2) - low < 26)
    solid = low < 200; near = np.asarray(Image.fromarray((solid * 255).astype("uint8")).filter(ImageFilter.MinFilter(3))) > 0
    alpha = np.where(near, 1.0, np.clip((255 - low) / 150, 0, 1)); alpha[pale] = 0
    rgb = np.where(alpha[..., None] > 0, (a - 255 * (1 - alpha[..., None])) / np.maximum(alpha[..., None], 1e-6), 255)
    out = Image.fromarray(np.dstack([np.clip(rgb, 0, 255), alpha * 255]).astype("uint8"), "RGBA")
    seen = alpha > .45; xs, ys = np.where(seen.sum(axis=0) > 3)[0], np.where(seen.sum(axis=1) > 3)[0]; return out.crop((max(0, xs[0] - 8), max(0, ys[0] - 8), xs[-1] + 9, ys[-1] + 9))

def canvas():
    """the example definition of the toolbox, soft at its edges, so that no rectangle is seen"""
    im = Image.open(os.path.join(HERE, "..", "images", "grasshopper-example.png")).convert("RGB"); k = max(W / im.width, H / im.height) * 1.12; im = im.resize((round(im.width * k), round(im.height * k)), Image.LANCZOS)
    x, y = (im.width - W) // 2, (im.height - H) // 2; im = im.crop((x, y, x + W, y + H)); m = Image.new("L", (W, H), 0)
    ImageDraw.Draw(m).rounded_rectangle((70, 70, W - 70, H - 70), 90, fill=100); im.putalpha(m.filter(ImageFilter.GaussianBlur(38))); return im

if __name__ == "__main__":
    a = sys.argv[1:]; raw = a[a.index("--raw") + 1]; target = [x for i, x in enumerate(a) if x != "--raw" and (i == 0 or a[i - 1] != "--raw")][0]; out = canvas()
    for scene, step, w, x, y in LAYERS:
        im = cut(picture(raw, scene, step)); im = im.resize((w, round(im.height * w / im.width)), Image.LANCZOS); at = (x - im.width // 2, y - im.height // 2)
        shade = Image.new("RGBA", (W, H), (0, 0, 0, 0)); shade.paste(Image.new("RGBA", im.size, (23, 48, 74, 110)), (at[0] + 6, at[1] + 16), im); out.alpha_composite(shade.filter(ImageFilter.GaussianBlur(12)))
        layer = Image.new("RGBA", (W, H), (0, 0, 0, 0)); layer.paste(im, at); out.alpha_composite(layer)
    out.save(target, quality=88, method=6) if target.endswith(".webp") else out.save(target)
