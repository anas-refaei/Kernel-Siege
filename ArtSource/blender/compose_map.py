"""
Kernel Siege MAP ART - builds ArtSource/previews_map/_*.png from compare_map.py's raw renders.
Plain Python with Pillow:  python compose_map.py
"""
import glob, os, tempfile
from PIL import Image, ImageDraw, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "..", "previews_map")
RAW = os.path.join(tempfile.gettempdir(), "ks_map_raw")
BG = (12, 15, 24)

def font(size):
    for f in ("arialbd.ttf", "arial.ttf"):
        try:
            return ImageFont.truetype(f, size)
        except OSError:
            pass
    return ImageFont.load_default()

def label(img, text, xy, size=20, fill=(235, 240, 248)):
    ImageDraw.Draw(img).text(xy, text, font=font(size), fill=fill)

def crop_centre(path, cw, ch, dy=0):
    im = Image.open(path).convert("RGB"); w, h = im.size
    return im.crop(((w - cw) // 2, (h - ch) // 2 + dy, (w + cw) // 2, (h + ch) // 2 + dy))

def save(img, name):
    img.save(os.path.join(OUT, name)); print("wrote", name)

def main():
    os.makedirs(OUT, exist_ok=True)
    p = os.path.join(RAW, "rocks_game.png")
    if os.path.exists(p):
        c = crop_centre(p, 1500, 600, -90)
        label(c, "M1 rocks at the in-game camera angle and zoom (100% pixels)", (14, 10))
        label(c, "Pillar  |  Cluster  |  Mesa  |  Broken (deco)  |  Pebbles (deco)", (14, 36), 16, (150, 160, 175))
        save(c, "_GameCamera_Rocks.png")
    p = os.path.join(RAW, "platform_close.png")
    if os.path.exists(p):
        c = Image.open(p).convert("RGB")
        label(c, "Rock_Cluster + existing TowerSlot (on SlotAnchor) + Tower_Sniper (on BuildAnchor)", (14, 10), 18)
        save(c, "_Platform_CloseUp.png")
    p = os.path.join(RAW, "platform_game.png")
    if os.path.exists(p):
        c = crop_centre(p, 1200, 520, -40)
        label(c, "Platforms with slot + tower at the game camera (100%): Pillar+Sentinel, Cluster+Sniper, Mesa+Carousel", (14, 10), 18)
        save(c, "_GameCamera_Platforms.png")
    files = [f for f in sorted(glob.glob(os.path.join(OUT, "*.png"))) if not os.path.basename(f).startswith("_")]
    if files:
        cell, cols = 360, 5
        rows = (len(files) + cols - 1) // cols
        sheet = Image.new("RGB", (cols * cell, rows * cell), BG)
        for i, f in enumerate(files):
            sheet.paste(Image.open(f).convert("RGB").resize((cell, cell)), ((i % cols) * cell, (i // cols) * cell))
            label(sheet, os.path.basename(f)[:-4], ((i % cols) * cell + 8, (i // cols) * cell + 6), 16)
        save(sheet, "_ContactSheet.png")

if __name__ == "__main__":
    main()
