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

def stack(far, fog, near):
    """M3b layer order: far background (opaque) -> Fog_Vignette.png -> island + near clouds (transparent)."""
    base = Image.open(far).convert("RGBA")
    base.alpha_composite(Image.open(fog).convert("RGBA").resize(base.size))
    base.alpha_composite(Image.open(near).convert("RGBA"))
    return base.convert("RGB")

def on_sky(path):
    """Renders with a transparent background over a plain dark navy (M3 makes the real data sky)."""
    a = Image.open(path).convert("RGBA"); bg = Image.new("RGBA", a.size, (12, 18, 34, 255)); bg.alpha_composite(a)
    return bg.convert("RGB")

# M2: entry / exit sides at rotation 0 (Unity local axes; travel = towards the exit)
ROAD_DOC = [
    ("PathTile_Straight", "in +X", "out -X", ""),
    ("PathTile_Corner_L", "in +X", "out -Z", "left turn"),
    ("PathTile_Corner_R", "in +X", "out +Z", "right turn"),
    ("PathTile_Merge_L",  "in +X, -Z", "out -X", "branch from the left"),
    ("PathTile_Merge_R",  "in +X, +Z", "out -X", "branch from the right"),
]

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
    p = os.path.join(RAW, "road_layout.png")
    if os.path.exists(p):
        im = on_sky(p); w, h = im.size
        c = im.crop(((w - 1000) // 2 + 15, (h - 760) // 2 + 30, (w + 1000) // 2 + 15, (h + 760) // 2 + 30))
        label(c, "M2b test layout at the game camera (100%): less cyan; one Scout with its ring on the road (left, top row)", (14, 10), 18)
        label(c, "LookRotation(dir_in) * Euler(0, 90, 0)  -  right corner, merge (branch from the right), left corner, cliffs", (14, 36), 15, (150, 160, 175))
        save(c, "_GameCamera_RoadLayout.png")
    p = os.path.join(RAW, "road_layout_enemy2x.png")
    if os.path.exists(p):
        c = on_sky(p); w, h = c.size
        c = c.crop(((w - 1200) // 2, (h - 800) // 2, (w + 1200) // 2, (h + 800) // 2))
        label(c, "M2b enemy check, 2x zoom of the game camera: Scout (enemy E1) with its tinted ring on a straight tile", (14, 10), 18)
        label(c, "E1 blue (#4F81BD) is the ring colour closest to the road cyan - the hardest case", (14, 36), 15, (150, 160, 175))
        save(c, "_GameCamera_RoadEnemy2x.png")
    p = os.path.join(RAW, "road_pieces.png")
    if os.path.exists(p):
        im = on_sky(p); w, h = im.size
        c = im.crop(((w - 1200) // 2, (h - 820) // 2 + 40, (w + 1200) // 2, (h + 820) // 2 + 40))
        label(c, "M2 pieces at the game camera (100%), rotation 0 (cliffs turned 180 so they face the camera)", (14, 10), 18)
        label(c, "Straight | Corner_L | Corner_R | Merge_L | Merge_R    GroundTile A | B | C    IslandEdge Straight | Straight_B | Corner", (14, 36), 15, (150, 160, 175))
        save(c, "_GameCamera_RoadPieces.png")
    fog = os.path.join(HERE, "..", "exports_map", "Background", "Fog_Vignette.png")
    far = os.path.join(RAW, "sky_alone_far.png")
    if os.path.exists(far) and os.path.exists(fog):
        for near, out in (("sky_alone_near.png", "sky_alone.png"), ("sky_island_near.png", "sky_island.png")):
            if os.path.exists(os.path.join(RAW, near)):
                stack(far, fog, os.path.join(RAW, near)).save(os.path.join(RAW, out))   # composed raw, labelled below
    for raw, out, title, sub in (
        ("sky_alone.png", "_Sky_Alone.png", "M3b data sky alone at the game camera (1920x1080, today's board zoom)",
         "soft cloud banks, a few dim data motes and streaks, faint far city in the corners, navy fog vignette (Fog_Vignette.png)"),
        ("sky_island.png", "_Sky_GameCamera_Island.png", "M3b data sky with the M2b test island at the game camera (1920x1080, 100%)",
         "layers: sky + far clouds -> fog vignette -> island and the clouds its cliffs fall into"),
        ("sky_overview.png", "_Sky_Overview.png", "M3b placement overview (no fog): same camera, zoomed out x2.2",
         "the layout reaches past the frame on every side, so slowly drifting clouds never uncover an empty edge")):
        p = os.path.join(RAW, raw)
        if os.path.exists(p):
            c = Image.open(p).convert("RGB")
            label(c, title, (16, 12), 22); label(c, sub, (16, 42), 16, (150, 160, 175))
            save(c, out)
    tops = [os.path.join(RAW, "top_" + d[0] + ".png") for d in ROAD_DOC]
    if all(os.path.exists(t) for t in tops):
        cw, head, foot = 420, 70, 92
        sheet = Image.new("RGB", (cw * len(tops), head + cw + foot), BG)
        label(sheet, "M2 road pieces from above at rotation 0  -  image right = Unity +X, image up = Unity +Z; travel follows the arrows", (14, 12), 18)
        label(sheet, "Board rule: rotation = LookRotation(dir_in) * Euler(0, 90, 0); corners/merges: pick _L/_R from Cross(dir_in, dir_out).y (< 0 left, > 0 right)", (14, 40), 15, (150, 160, 175))
        for i, (t, (n, a, b, note)) in enumerate(zip(tops, ROAD_DOC)):
            sheet.paste(Image.open(t).convert("RGB"), (i * cw, head))
            label(sheet, n, (i * cw + 12, head + cw + 8), 17)
            label(sheet, a + "   " + b, (i * cw + 12, head + cw + 34), 16, (110, 230, 255))
            label(sheet, note, (i * cw + 12, head + cw + 60), 14, (150, 160, 175))
        save(sheet, "_Road_TopDown.png")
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
