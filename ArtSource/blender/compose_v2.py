"""
Kernel Siege art v2 - builds the comparison images from compare_v2.py's raw renders.
Run with normal Python (needs Pillow):   python compose_v2.py
Writes into ArtSource/previews_v2/:
    _Compare_<Model>.png      BEFORE (v1) left | AFTER (v2) right
    _GameCamera.png           v2 lineup through the in-game camera, cropped at 100% (no scaling)
    _Compare_GameCamera.png   v1 (left) vs v2 (right), same crop, 100%
    _ContactSheet.png         all v2 preview renders
"""
import glob, os, tempfile
from PIL import Image, ImageDraw, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "..", "previews_v2")
RAW = os.path.join(tempfile.gettempdir(), "ks_compare_raw")
BG = (12, 15, 24)

def font(size):
    for f in ("arialbd.ttf", "arial.ttf", "DejaVuSans-Bold.ttf"):
        try:
            return ImageFont.truetype(f, size)
        except OSError:
            pass
    return ImageFont.load_default()

def label(img, text, xy, size=26, fill=(235, 240, 248)):
    ImageDraw.Draw(img).text(xy, text, font=font(size), fill=fill)

def labels():
    p = os.path.join(RAW, "_labels.txt")
    if os.path.exists(p):
        a = [l.strip() for l in open(p, encoding="utf-8")]
        if len(a) >= 2: return a[0], a[1]
    return "v1", "v2"

def compare_models():
    lo, ln = labels()
    for old in sorted(glob.glob(os.path.join(RAW, "*__old.png"))):
        name = os.path.basename(old)[:-len("__old.png")]
        new = old.replace("__old.png", "__new.png")
        if name == "game" or not os.path.exists(new):
            continue
        a, b = Image.open(old).convert("RGB"), Image.open(new).convert("RGB")
        w, h = a.size
        sheet = Image.new("RGB", (w * 2 + 12, h + 56), BG)
        sheet.paste(a, (0, 56)); sheet.paste(b, (w + 12, 56))
        label(sheet, name + "   BEFORE: " + lo, (16, 14), 22); label(sheet, "AFTER: " + ln, (w + 28, 14), 22, fill=(110, 230, 255))
        sheet.save(os.path.join(OUT, "_Compare_" + name + ".png"))
        print("compare", name)

def crop_game(img):
    w, h = img.size
    cw, ch = 900, 560                       # 100% pixels, centred on the lineup
    return img.crop(((w - cw) // 2, (h - ch) // 2 - 40, (w + cw) // 2, (h + ch) // 2 - 40))

def compare_game():
    old, new = os.path.join(RAW, "game__old.png"), os.path.join(RAW, "game__new.png")
    if not os.path.exists(new):
        return
    b = crop_game(Image.open(new).convert("RGB"))
    g = b.copy(); label(g, "v2 at the in-game camera angle and zoom (100% pixels, Trial 1 board, 1920x1080)", (14, 10), 20)
    g.save(os.path.join(OUT, "_GameCamera.png"))
    if os.path.exists(old):
        a = crop_game(Image.open(old).convert("RGB"))
        sheet = Image.new("RGB", (a.width * 2 + 10, a.height), BG)          # side by side, 100% pixels
        sheet.paste(a, (0, 0)); sheet.paste(b, (a.width + 10, 0))
        lo, ln = labels()
        label(sheet, "BEFORE: " + lo + " - game camera, 100%", (14, 10), 20)
        label(sheet, "AFTER: " + ln + " - game camera, 100%", (a.width + 24, 10), 20, (110, 230, 255))
        sheet.save(os.path.join(OUT, "_Compare_GameCamera.png"))
    print("game camera images")

def showcases():
    for first in sorted(glob.glob(os.path.join(RAW, "*__angle1.png"))):
        name = os.path.basename(first)[:-len("__angle1.png")]
        second = first.replace("__angle1.png", "__angle2.png")
        if not os.path.exists(second):
            continue
        a, b = Image.open(first).convert("RGB"), Image.open(second).convert("RGB")
        w, h = a.size
        sheet = Image.new("RGB", (w * 2 + 12, h + 56), BG)
        sheet.paste(a, (0, 56)); sheet.paste(b, (w + 12, 56))
        label(sheet, name + "   front 3/4", (16, 14), 22); label(sheet, "back / other side", (w + 28, 14), 22, (110, 230, 255))
        sheet.save(os.path.join(OUT, "_Showcase_" + name + ".png"))
        print("showcase", name)
    p = os.path.join(RAW, "gametowers__new.png")
    if os.path.exists(p):
        im = Image.open(p).convert("RGB"); w, h = im.size
        cw, ch = 1500, 460
        crop = im.crop(((w - cw) // 2, (h - ch) // 2 - 60, (w + cw) // 2, (h + ch) // 2 - 60))
        label(crop, "All towers at the in-game camera angle and zoom (100% pixels)", (14, 10), 20)
        crop.save(os.path.join(OUT, "_GameCamera_Towers.png"))
        print("towers game camera")

def ring_demo():
    p = os.path.join(RAW, "ringdemo__new.png")
    if not os.path.exists(p):
        return
    im = Image.open(p).convert("RGB"); w, h = im.size
    cw, ch = 1300, 760
    crop = im.crop(((w - cw) // 2, (h - ch) // 2, (w + cw) // 2, (h + ch) // 2))
    label(crop, "FX_EnemyRing at the game camera (100%), tinted per enemy as Unity would", (14, 10), 20)
    label(crop, "top row: every enemy with its ring   |   below: three per tile, 0.27 apart (as on the board)", (14, 36), 17, (150, 160, 175))
    crop.save(os.path.join(OUT, "_GameCamera_EnemyRing.png"))
    q = os.path.join(RAW, "ringdemo__scaled.png")
    if os.path.exists(q):
        im2 = Image.open(q).convert("RGB")
        c2 = im2.crop(((w - cw) // 2, (h - ch) // 2, (w + cw) // 2, (h + ch) // 2))
        label(c2, "Option: same ring scaled in Unity for the big enemies only (Tank x3.4, Boss x5.8)", (14, 10), 20, (110, 230, 255))
        sheet = Image.new("RGB", (cw, ch * 2 + 8), BG); sheet.paste(crop, (0, 0)); sheet.paste(c2, (0, ch + 8))
        sheet.save(os.path.join(OUT, "_GameCamera_EnemyRing_Options.png"))
    print("ring demo")

def projectile_demo():
    p = os.path.join(RAW, "projdemo__new.png")
    if not os.path.exists(p):
        return
    im = Image.open(p).convert("RGB"); w, h = im.size
    cw, ch = 1100, 820
    crop = im.crop(((w - cw) // 2, (h - ch) // 2, (w + cw) // 2, (h + ch) // 2))
    label(crop, "Per-tower projectiles in flight at the game camera (100%)", (14, 10), 20)
    label(crop, "Sentinel twin bolts | Sniper beam | Finisher tracer | Guardian shard | Carousel bomb", (14, 36), 17, (150, 160, 175))
    crop.save(os.path.join(OUT, "_GameCamera_Projectiles.png"))
    print("projectile demo")

def contact_sheet():
    files = [f for f in sorted(glob.glob(os.path.join(OUT, "*.png"))) if not os.path.basename(f).startswith("_")]
    if not files:
        return
    cell, cols = 360, 5
    rows = (len(files) + cols - 1) // cols
    sheet = Image.new("RGB", (cols * cell, rows * cell), BG)
    for i, f in enumerate(files):
        im = Image.open(f).convert("RGB").resize((cell, cell))
        sheet.paste(im, ((i % cols) * cell, (i // cols) * cell))
        label(sheet, os.path.basename(f)[:-4], ((i % cols) * cell + 8, (i // cols) * cell + 6), 16)
    sheet.save(os.path.join(OUT, "_ContactSheet.png"))
    print("contact sheet", len(files))

if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    compare_models(); compare_game(); showcases(); ring_demo(); projectile_demo(); contact_sheet()
