"""Erzeugt eigene (freie) Texturen fuer Kleidung und Fell der Figuren: Fellstraehnen mit Transparenz,
Wollstoff, Leder, Federn, Fransen. Aufruf: python3 make_textures.py  -> gen_textures/*.png"""
import os, math, random
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "gen_textures")
os.makedirs(OUT, exist_ok=True)

def noise(w, h, scale, seed, octaves=4):
    rng = np.random.default_rng(seed)
    acc = np.zeros((h, w)); amp = 1.0; tot = 0
    for o in range(octaves):
        s = max(1, int(scale * 2 ** o))
        g = rng.random((s + 1, s + 1))
        img = Image.fromarray((g * 255).astype(np.uint8)).resize((w, h), Image.BICUBIC)
        acc += np.asarray(img, dtype=float) / 255 * amp; tot += amp; amp *= 0.5
    return acc / tot

def fur_card(name, base, tip, root, seed, locks=34, w=512, h=512, root_band=0.12):
    """Fell-Straehnen (Locken): Buescheln von Haaren, die zur Spitze zusammenlaufen; dazwischen durchsichtig."""
    rnd = random.Random(seed)
    col = Image.new("RGBA", (w, h), (*[int(c * 255) for c in root], 0))
    d = ImageDraw.Draw(col)
    d.rectangle([0, 0, w, int(h * root_band)], fill=(*[int(c * 255) for c in root], 255))
    for L in range(locks):
        cx = rnd.uniform(0, w); lw = rnd.uniform(14, 34)
        length = rnd.uniform(0.6, 0.98) * h
        tipx = cx + rnd.uniform(-0.25, 0.25) * lw * 3
        shade = rnd.uniform(0.75, 1.2)
        for sidx in range(int(lw * 1.6)):
            x0 = cx + rnd.uniform(-lw / 2, lw / 2)
            y0 = rnd.uniform(0, h * root_band)
            ll = length * rnd.uniform(0.75, 1.0)
            steps = 12
            pts = []
            for st in range(steps + 1):
                t = st / steps
                x = x0 + (tipx - x0) * (t ** 1.4) * 0.85 + math.sin(t * 4 + sidx) * 1.5
                pts.append((x, y0 + ll * t))
            for st in range(steps):
                t = st / steps
                c = [(root[k] * (1 - t) + (base[k] * (1 - t * 0.5) + tip[k] * t * 0.5) * t) * shade for k in range(3)]
                c = [min(1, max(0, v * rnd.uniform(0.9, 1.1))) for v in c]
                a = int(255 * (1 - max(0, t - 0.8) / 0.2 * 0.8))
                d.line([pts[st], pts[st + 1]], fill=(*[int(v * 255) for v in c], a), width=2 if t < 0.6 else 1)
    col.save(os.path.join(OUT, name + ".png"))

def tile_fabric(name, color, seed, w=512, h=512, weave=True):
    n = noise(w, h, 6, seed)
    fine = noise(w, h, 64, seed + 1, 2)
    v = 0.75 + 0.35 * (n - 0.5) + 0.25 * (fine - 0.5)
    if weave:
        yy, xx = np.mgrid[0:h, 0:w]
        v *= 0.88 + 0.12 * (np.sin(xx * math.pi / 2.0) * np.sin(yy * math.pi / 2.0 + 1) * 0.5 + 0.5)
    img = np.clip(np.stack([v * c for c in color], -1), 0, 1)
    Image.fromarray((img * 255).astype(np.uint8)).save(os.path.join(OUT, name + ".png"))

def leather(name, color, seed, w=512, h=512):
    n = noise(w, h, 8, seed, 5)
    cr = noise(w, h, 40, seed + 3, 2)
    v = 0.7 + 0.5 * (n - 0.5) - 0.25 * (cr > 0.62)
    img = np.clip(np.stack([v * c for c in color], -1), 0, 1)
    Image.fromarray((img * 255).astype(np.uint8)).filter(ImageFilter.SMOOTH).save(os.path.join(OUT, name + ".png"))

def fringe(name, color, seed, w=512, h=256):
    """Stoffband, das unten in Fransen ausfaellt (Alpha)."""
    rnd = random.Random(seed)
    base = noise(w, h, 10, seed)
    img = np.zeros((h, w, 4))
    for c in range(3):
        img[..., c] = np.clip(color[c] * (0.75 + 0.4 * (base - 0.5)), 0, 1)
    alpha = np.zeros((h, w))
    alpha[: int(h * 0.35)] = 1
    x = 0
    while x < w:
        sw = rnd.randint(6, 14); L = rnd.uniform(0.55, 1.0)
        alpha[: int(h * L), x:x + sw - 2] = 1
        x += sw
    img[..., 3] = alpha
    Image.fromarray((img * 255).astype(np.uint8)).save(os.path.join(OUT, name + ".png"))

def feather(name, seed, w=128, h=512):
    rnd = random.Random(seed)
    im = Image.new("RGBA", (w, h), (0, 0, 0, 0)); d = ImageDraw.Draw(im)
    cx = w / 2
    for y in range(20, h - 10, 2):
        t = (y - 20) / (h - 30)
        half = (w * 0.42) * (math.sin(math.pi * min(1.0, t * 1.15)) ** 1.6) * (1 - t * 0.35)
        band = (int(t * 7) % 2 == 0)
        c = (225, 215, 190) if band else (70, 55, 45)
        c = tuple(int(v * rnd.uniform(0.85, 1.1)) for v in c)
        for side in (-1, 1):
            d.line([(cx, y), (cx + side * half, y + 10 + rnd.uniform(-2, 4))], fill=(*c, 255), width=2)
    d.line([(cx, 0), (cx, h)], fill=(235, 230, 215, 255), width=3)
    im.filter(ImageFilter.SMOOTH).save(os.path.join(OUT, name + ".png"))

def bark(name, seed, w=256, h=512):
    n1 = noise(w, h, 4, seed, 3)
    yy, xx = np.mgrid[0:h, 0:w]
    streak = noise(w, 8, 40, seed + 1, 2)
    streak = np.asarray(Image.fromarray((streak * 255).astype(np.uint8)).resize((w, h), Image.BICUBIC), dtype=float) / 255
    v = 0.55 + 0.35 * (n1 - 0.5) + 0.45 * (streak - 0.5)
    col = (0.3, 0.22, 0.15)
    img = np.clip(np.stack([v * c for c in col], -1), 0, 1)
    Image.fromarray((img * 255).astype(np.uint8)).save(os.path.join(OUT, name + ".png"))

if __name__ == "__main__":
    bark("bark_staff", 12)
    fur_card("fur_wolf", base=(0.42, 0.38, 0.33), tip=(0.85, 0.82, 0.76), root=(0.18, 0.14, 0.11), seed=1)
    fur_card("fur_dark", base=(0.2, 0.15, 0.11), tip=(0.42, 0.36, 0.3), root=(0.08, 0.06, 0.05), seed=2)
    fur_card("fur_white", base=(0.82, 0.8, 0.75), tip=(0.95, 0.94, 0.9), root=(0.45, 0.42, 0.38), seed=3)
    fur_card("hair_strands", base=(0.05, 0.045, 0.04), tip=(0.1, 0.085, 0.075), root=(0.03, 0.03, 0.03), seed=4, locks=60, root_band=0.05)
    tile_fabric("wool_dark", (0.22, 0.2, 0.19), 5)
    tile_fabric("wool_gray", (0.36, 0.34, 0.31), 6)
    leather("leather_dark", (0.12, 0.1, 0.09), 7)
    leather("leather_brown", (0.32, 0.2, 0.12), 8)
    fringe("fringe_dark", (0.16, 0.14, 0.13), 9)
    fringe("fringe_hide", (0.38, 0.3, 0.22), 10)
    feather("feather", 11)
    print("ok", sorted(os.listdir(OUT)))

def fx_textures(out_dir):
    """Weiche Partikel-Texturen fuer Feuer, Rauch und Funken (Unity, Resources/Tex)."""
    os.makedirs(out_dir, exist_ok=True)
    w = 128
    yy, xx = np.mgrid[0:w, 0:w] / (w - 1) * 2 - 1
    r = np.sqrt(xx ** 2 + yy ** 2)
    # Flamme: tropfenfoermig (unten breit, oben spitz), Rand ausgefranst
    n = noise(w, w, 6, 41, 3)
    shape = np.sqrt((xx / (0.55 + 0.35 * (yy + 1) / 2)) ** 2 + (yy * 0.9) ** 2)
    a = np.clip(1 - shape + (n - 0.5) * 0.5, 0, 1) ** 1.4
    img = np.stack([np.ones_like(a), np.ones_like(a), np.ones_like(a), a], -1)
    Image.fromarray((img * 255).astype(np.uint8)).save(os.path.join(out_dir, "fx_flame.png"))
    # Rauch: wolkig, weicher Rand
    n2 = noise(w, w, 5, 42, 4)
    a = np.clip((1 - r) * 1.3, 0, 1) ** 1.5 * (0.45 + 0.75 * n2)
    img = np.stack([np.ones_like(a) * (0.75 + 0.25 * n2)] * 3 + [np.clip(a, 0, 1)], -1)
    Image.fromarray((img * 255).astype(np.uint8)).save(os.path.join(out_dir, "fx_smoke.png"))
    # Funke: kleiner heller Punkt
    a = np.clip(1 - r, 0, 1) ** 3
    img = np.stack([np.ones_like(a)] * 3 + [a], -1)
    Image.fromarray((img * 255).astype(np.uint8)).save(os.path.join(out_dir, "fx_spark.png"))

if __name__ == "__main__":
    fx_textures(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "RPG", "Assets", "Resources", "Tex"))
    print("fx ok")

def tent_hide(out_path, w=1024, h=1024, seed=50):
    """Saubere, helle Zeltplane (Rentierleder) mit Naehten und bemalten Schamanen-Baendern.
    u = einmal ein Sechstel rundherum, v = Boden (unten) bis Spitze (oben)."""
    rnd = random.Random(seed)
    n = noise(w, h, 5, seed, 4); f = noise(w, h, 60, seed + 1, 2)
    base = np.array([0.80, 0.70, 0.55])
    v = 0.93 + 0.1 * (n - 0.5) + 0.05 * (f - 0.5)
    img = np.clip(base[None, None, :] * v[..., None], 0, 1)
    im = Image.fromarray((img * 255).astype(np.uint8)).convert("RGB")
    d = ImageDraw.Draw(im)
    # Naehte (senkrecht und waagerecht, gestichelt)
    for x in (int(w * 0.5),):
        for y in range(0, h, 14):
            d.line([(x, y), (x, y + 8)], fill=(110, 85, 60), width=3)
    for yy in (0.33, 0.62):
        y = int(h * (1 - yy))
        for x in range(0, w, 16):
            d.line([(x, y), (x + 9, y)], fill=(110, 85, 60), width=3)
    red, black, ochre = (150, 40, 28), (35, 28, 24), (185, 120, 45)
    def band(y0, y1):
        d.rectangle([0, y0, w, y0 + 8], fill=black); d.rectangle([0, y1 - 8, w, y1], fill=black)
        mid = (y0 + y1) // 2; amp = (y1 - y0) // 2 - 16
        pts = []
        for i in range(9):
            x = i * w / 8
            pts.append((x, mid + (amp if i % 2 else -amp)))
        d.line(pts, fill=red, width=14)
        for i in range(8):   # Sonnen-/Augensymbole zwischen den Zacken
            cx = (i + 0.5) * w / 8; cy = mid + (-amp * 0.55 if i % 2 else amp * 0.55)
            d.ellipse([cx - 13, cy - 13, cx + 13, cy + 13], outline=black, width=5)
            d.ellipse([cx - 5, cy - 5, cx + 5, cy + 5], fill=ochre)
    band(int(h * 0.80), int(h * 0.93))     # unteres Band
    band(int(h * 0.30), int(h * 0.38))     # oberes Band
    # Tier-Symbol (Rentier/Hirsch stilisiert) in der Mitte
    cx, cy = w * 0.25, h * 0.6
    d.line([(cx - 60, cy), (cx + 60, cy)], fill=red, width=10)
    for k in (-40, 40):
        d.line([(cx + k, cy), (cx + k, cy + 70)], fill=red, width=8)
    d.line([(cx + 60, cy), (cx + 80, cy - 40)], fill=red, width=8)
    for k in (0, 1, 2):
        d.line([(cx + 80, cy - 40), (cx + 70 + k * 25, cy - 90 + k * 10)], fill=red, width=6)
    d.ellipse([w * 0.75 - 45, h * 0.6 - 45, w * 0.75 + 45, h * 0.6 + 45], outline=black, width=9)   # Trommel/Sonne
    for k in range(8):
        a = k / 8 * math.tau
        d.line([(w * 0.75 + 55 * math.cos(a), h * 0.6 + 55 * math.sin(a)), (w * 0.75 + 80 * math.cos(a), h * 0.6 + 80 * math.sin(a))], fill=black, width=7)
    im = im.filter(ImageFilter.SMOOTH)
    im.save(out_path, quality=92)

if __name__ == "__main__":
    tent_hide(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "RPG", "Assets", "Resources", "Tex", "tent_d.jpg"))
    print("tent ok")

def tunic_hide(name, seed=60, w=512, h=1024):
    """Abgetragenes, dunkles Leder/Wolle mit zerfranstem, zerrissenem Saum unten (Alpha)."""
    rnd = random.Random(seed)
    n = noise(w, h, 6, seed, 5); f = noise(w, h, 50, seed + 1, 2); stain = noise(w, h, 3, seed + 2, 3)
    v = 0.62 + 0.3 * (n - 0.5) + 0.12 * (f - 0.5) - 0.18 * np.clip(stain - 0.55, 0, 1) * 3
    col = np.array([0.30, 0.23, 0.17])
    img = np.zeros((h, w, 4))
    img[..., :3] = np.clip(col[None, None, :] * v[..., None], 0, 1)
    # Naehte/Flicken
    yy, xx = np.mgrid[0:h, 0:w]
    img[..., :3] *= (1 - 0.25 * ((np.abs(xx - w * 0.5) < 2) & (yy % 12 < 7)))[..., None]
    alpha = np.ones((h, w))
    x = 0
    while x < w:   # zerrissene Zacken unten
        sw = rnd.randint(10, 40); L = rnd.uniform(0.72, 0.97)
        for xi in range(x, min(w, x + sw)):
            t = (xi - x) / sw
            cut = L + (1 - L) * (abs(t - 0.5) * 2) ** 0.7 * rnd.uniform(0.0, 0.25)
            alpha[int(h * min(0.995, cut)):, xi] = 0
        x += sw
    img[..., 3] = alpha
    Image.fromarray((img * 255).astype(np.uint8)).save(os.path.join(OUT, name + ".png"))

def wraps(name, seed=61, w=512, h=512):
    """Dunkler Stoff mit ueberkreuzten Lederriemen (Bein- und Armwickel)."""
    n = noise(w, h, 8, seed, 4)
    base = np.clip(np.array([0.16, 0.13, 0.11])[None, None, :] * (0.8 + 0.4 * (n - 0.5))[..., None], 0, 1)
    im = Image.fromarray((base * 255).astype(np.uint8)).convert("RGB")
    d = ImageDraw.Draw(im)
    strap = (96, 66, 42); dark = (50, 34, 22)
    for k in range(-4, 6):
        x0 = k * w / 4
        for sgn in (1, -1):
            pts = [(x0, 0), (x0 + sgn * w / 2, h)] if sgn > 0 else [(x0 + w / 2, 0), (x0, h)]
            d.line(pts, fill=dark, width=34); d.line(pts, fill=strap, width=26)
    for y in range(0, h, 64):   # waagerechte Wicklungen
        d.line([(0, y), (w, y + 6)], fill=dark, width=10); d.line([(0, y), (w, y + 6)], fill=(110, 80, 52), width=6)
    im.filter(ImageFilter.SMOOTH).save(os.path.join(OUT, name + ".png"))

def sash(name, seed=62, w=256, h=256):
    n = noise(w, h, 10, seed, 3)
    yy, xx = np.mgrid[0:h, 0:w]
    v = 0.75 + 0.3 * (n - 0.5) + 0.12 * np.sin(yy * 0.6)
    img = np.clip(np.array([0.42, 0.33, 0.22])[None, None, :] * v[..., None], 0, 1)
    Image.fromarray((img * 255).astype(np.uint8)).save(os.path.join(OUT, name + ".png"))

if __name__ == "__main__":
    tunic_hide("tunic_hide"); wraps("wraps"); sash("sash")
    fur_card("fur_light", base=(0.62, 0.55, 0.45), tip=(0.85, 0.8, 0.7), root=(0.32, 0.26, 0.2), seed=63, locks=40)
    print("kid tex ok")
