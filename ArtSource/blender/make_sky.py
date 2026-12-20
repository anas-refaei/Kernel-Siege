"""
Kernel Siege MAP ART (M3) - the "data night" sky texture, made with Pillow (plain Python):
    python make_sky.py
Writes ArtSource/exports_map/Background/
    Sky_DataNight.png            1920 x 1080  screen backdrop (camera background quad): dark navy at the top,
                                              deep teal towards the horizon line low on the screen, a faint
                                              perspective grid below it fading into the distance
    Sky_DataNight_Panorama.png   2048 x 1024  the same idea as a 2:1 panorama for a Panoramic skybox
                                              (horizon on the middle row, grid on the lower half)
    Fog_Vignette_Playback.png    1920 x 1080  M4: the same, centred on the Playback focus (island right of the UI)
    Fog_Vignette.png             1920 x 1080  M3b: navy fog (RGBA) drawn over the far background only (sky, cloud
                                              sea, far city) and under the island: clear in the middle, denser
                                              towards the bottom and the corners, so the eye goes to the island
No purple: every colour is navy -> teal. A little noise dither keeps the gradient from banding.
"""
import math, os, random
from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "..", "exports_map", "Background")

NAVY = (6, 10, 24)          # top
MID = (8, 22, 40)
TEAL = (10, 52, 62)         # at the horizon
FLOOR = (6, 26, 36)         # below the horizon, darkening with distance from it
GRID = (40, 150, 165)

def lerp(a, b, t):
    return tuple(a[i] + (b[i] - a[i]) * t for i in range(3))

def sky(w, h, horizon):
    """horizon = row of the horizon line (0..h)."""
    img = Image.new("RGB", (w, h))
    px = img.load()
    rng = random.Random(4)
    for y in range(h):
        if y <= horizon:
            t = y / max(1, horizon)
            c = lerp(NAVY, MID, min(1, t / 0.55)) if t < 0.55 else lerp(MID, TEAL, ((t - 0.55) / 0.45) ** 1.6)
        else:
            t = (y - horizon) / max(1, h - horizon)
            c = lerp(TEAL, FLOOR, min(1, t * 2.2)) if t < 0.45 else lerp(FLOOR, NAVY, (t - 0.45) / 0.55)
        for x in range(w):
            n = rng.uniform(-0.6, 0.6)
            px[x, y] = tuple(int(max(0, min(255, v + n))) for v in c)
    # perspective grid on the "floor" below the horizon, fading towards the horizon
    over = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    d = ImageDraw.Draw(over)
    vx, depth = w / 2, h - horizon
    for k in range(1, 40):                                   # receding horizontal lines (1/z spacing)
        z = 1 + k * 0.55
        y = horizon + depth / z
        if y - horizon < 2:
            break
        a = int(46 * min(1, (y - horizon) / depth * 2.2))
        d.line([(0, y), (w, y)], fill=(*GRID, a), width=1)
    for i in range(-30, 31):                                 # lines converging to the vanishing point
        xb = vx + i * w / 14
        a = 34
        d.line([(vx + (xb - vx) * 0.03, horizon + depth * 0.03), (xb, h)], fill=(*GRID, a), width=1)
    fade = Image.new("L", (w, h), 0)                         # grid fades into the distance (and near the bottom edge a bit)
    fp = fade.load()
    for y in range(horizon, h):
        t = (y - horizon) / depth
        v = int(255 * min(1, t * 2.5) * (1 - 0.35 * t))
        for x in range(w):
            fp[x, y] = v
    r, g, b, a = over.split()
    over.putalpha(Image.composite(a, Image.new("L", (w, h), 0), fade))
    base = img.convert("RGBA")
    base.alpha_composite(over)
    return base.convert("RGB")

FOG = (5, 8, 18)

def fog_vignette(w, h, cx=0.5, cy=0.44, max_a=0.9):
    """Alpha: 0 in an ellipse around (cx, cy) (screen fractions, y down), rising smoothly to max_a in the
    corners; an extra ramp darkens the bottom of the screen."""
    img = Image.new("RGBA", (w, h))
    px = img.load()
    for y in range(h):
        v = y / h
        bottom = max(0.0, (v - 0.62) / 0.38) ** 1.4 * 0.75
        for x in range(w):
            u = x / w
            d = math.hypot((u - cx) / 0.62, (v - cy) / 0.56)
            r = max(0.0, min(1.0, (d - 0.48) / 0.62))
            r = r * r * (3 - 2 * r)
            a = min(max_a, max(r * max_a, bottom))
            px[x, y] = (*FOG, int(a * 255))
    return img

def main():
    os.makedirs(OUT, exist_ok=True)
    sky(1920, 1080, int(1080 * 0.78)).save(os.path.join(OUT, "Sky_DataNight.png"))
    sky(2048, 1024, 512).save(os.path.join(OUT, "Sky_DataNight_Panorama.png"))
    fog_vignette(1920, 1080).save(os.path.join(OUT, "Fog_Vignette.png"))
    # M4: the same fog centred on the board's Playback focus (KernelSiegeGame: x 450 px .. 99 %, y 108 px .. 310 px from the bottom)
    fx, fy = (450 / 1920 + 0.99) / 2, ((108 / 1080) + (1 - 310 / 1080)) / 2
    fog_vignette(1920, 1080, cx=fx, cy=fy).save(os.path.join(OUT, "Fog_Vignette_Playback.png"))
    print("wrote Sky_DataNight.png, Sky_DataNight_Panorama.png, Fog_Vignette.png, Fog_Vignette_Playback.png")

if __name__ == "__main__":
    main()
