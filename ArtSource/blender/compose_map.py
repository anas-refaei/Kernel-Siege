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

def level1(fog):
    """M4 compositions from level_map.py's raw renders and ArtSource/maps/level1_power_on.json."""
    import json
    jp = os.path.join(HERE, "..", "maps", "level1_power_on.json")
    if not os.path.exists(jp):
        return
    L = json.load(open(jp, encoding="utf-8"))
    far, near = os.path.join(RAW, "l1_game_far.png"), os.path.join(RAW, "l1_game_near.png")
    game = None
    if os.path.exists(far) and os.path.exists(near):
        fogp = os.path.join(HERE, "..", "exports_map", "Background", "Fog_Vignette_Playback.png")
        game = stack(far, fogp if os.path.exists(fogp) else fog, near)
        g = game.copy()
        d = ImageDraw.Draw(g)
        fx0, fy0, fx1, fy1 = 450, 108, 1920 * 0.99, 1080 - 310       # Playback focus (screen pixels, y down)
        for x in range(int(fx0), int(fx1), 24):
            d.line([(x, fy0), (x + 12, fy0)], fill=(90, 110, 130)); d.line([(x, fy1), (x + 12, fy1)], fill=(90, 110, 130))
        for y in range(int(fy0), int(fy1), 24):
            d.line([(fx0, y), (fx0, y + 12)], fill=(90, 110, 130)); d.line([(fx1, y), (fx1, y + 12)], fill=(90, 110, 130))
        label(g, "Level 1 \"Power On\" - game camera 1920x1080, KernelSiegeBoard framing (Playback focus, dashed), real heights", (16, 12), 20)
        label(g, "ortho size %.2f (today's board %.2f, x%.2f)  -  gate top-left, vault bottom-right, 7 platforms (6 with towers), a wave of 8 enemies" % (
            L["camera"]["orthographic_size"], L["camera"]["today_board_orthographic_size"],
            L["camera"]["orthographic_size"] / L["camera"]["today_board_orthographic_size"]), (16, 40), 15, (150, 160, 175))
        label(g, "UI panels (left / bottom)", (16, 1050), 14, (110, 125, 140))
        save(g, "_Level1_GameCamera.png")
    top = os.path.join(RAW, "l1_top.png")
    if os.path.exists(top):
        im = Image.new("RGBA", (1900, 1300), (12, 18, 34, 255)); im.alpha_composite(Image.open(top).convert("RGBA"))
        img = im.convert("RGB"); d = ImageDraw.Draw(img)
        P = lambda x, z: ((x + 2) * 100, (11 - z) * 100)
        g = L["grid"]["island_rect"]
        for k in range(17):
            x = g["x_min"] + k; d.line([P(x, g["z_min"]), P(x, g["z_max"])], fill=(70, 90, 105), width=1)
        for k in range(11):
            z = g["z_min"] + k; d.line([P(g["x_min"], z), P(g["x_max"], z)], fill=(70, 90, 105), width=1)
        for x in range(16):
            label(img, str(x), (P(x, 0)[0] - 6, P(0, -0.5)[1] + 8), 16, (150, 160, 175))
        for z in range(10):
            label(img, str(z), (P(-0.5, z)[0] - 30, P(0, z)[1] - 9), 16, (150, 160, 175))
        label(img, "x ->  (Unity +X)", (P(13, 0)[0], P(0, -1.4)[1]), 15, (150, 160, 175))
        label(img, "z (Unity +Z)", (8, P(0, 9.9)[1]), 15, (150, 160, 175))
        for t in L["road"]["waypoints"]:
            cx, cy = P(t["x"], t["z"])
            d.rectangle([cx - 15, cy - 11, cx + 15, cy + 11], fill=(10, 16, 28))
            label(img, str(t["i"]), (cx - (5 if t["i"] < 10 else 10), cy - 10), 16, (110, 230, 255))
        for p_ in L["platforms"]:
            cx, cy = P(p_["position"][0], p_["position"][2])
            d.ellipse([cx - 22, cy - 22, cx + 22, cy + 22], fill=(255, 200, 90), outline=(20, 20, 20), width=2)
            label(img, str(p_["spot"]), (cx - 6, cy - 12), 22, (20, 20, 30))
            label(img, p_["rock"].replace("Rock_", ""), (cx - 26, cy + 24), 14, (255, 220, 150))
        for key, text in (("gate", "GATE"), ("vault", "VAULT")):
            cx, cy = P(L[key]["position"][0], L[key]["position"][2])
            d.rectangle([cx - 34, cy - 14, cx + 34, cy + 14], fill=(255, 90, 160) if key == "gate" else (90, 255, 170))
            label(img, text, (cx - 27, cy - 11), 18, (20, 20, 30))
        label(img, "Level 1 \"Power On\" from above - tile grid with coordinates (tile (x, z) centred on world x, z), road order 0..%d gate -> vault, platform spots 1-7" % (
            L["road"]["length"] - 1), (16, 10), 18)
        label(img, "road %d tiles (Straight + Corner_L/R), island 16 x 10, preview towers on spots 1-5 and 7, spot 6 empty" % L["road"]["length"], (16, 36), 15, (150, 160, 175))
        save(img, "_Level1_TopDown.png")
    hero = os.path.join(RAW, "l1_hero.png")
    if os.path.exists(hero):
        sky = Image.open(os.path.join(HERE, "..", "exports_map", "Background", "Sky_DataNight.png")).convert("RGBA").resize((1920, 1080))
        sky.alpha_composite(Image.open(hero).convert("RGBA"))
        h = sky.convert("RGB")
        label(h, "Kernel Siege  -  Episode 1 \"Boot Sequence\"  -  Level 1 \"Power On\"", (24, 20), 26)
        label(h, "the first curve in front, column 1 rising to the gate at the back", (24, 56), 17, (150, 160, 175))
        save(h, "_Level1_Hero.png")
    oj = os.path.join(RAW, "l1_occlusion.json")
    if game is not None and os.path.exists(oj):
        O = json.load(open(oj))
        g = game.copy(); d = ImageDraw.Draw(g)
        for t in O["preview"]["tiles"]:
            for x, y, hid in t["samples"]:
                c = (255, 60, 60) if hid else (60, 230, 110)
                d.ellipse([x - 1.6, y - 1.6, x + 1.6, y + 1.6], fill=c)
        label(g, "Occlusion check at the game camera: dots = sample points on every road tile (green visible, red hidden behind a rock/tower/deco/gate/vault)", (16, 12), 18)
        y = 40
        for key in ("preview", "worst"):
            r = O[key]; hidden = [t for t in r["tiles"] if t["hidden_pct"] > 0]
            txt = "%s: %d of %d tiles fully visible" % (r["label"], len(r["tiles"]) - len(hidden), len(r["tiles"]))
            if hidden:
                txt += "; " + ", ".join("tile %d (%d,%d) %.1f%% by %s" % (t["i"], t["x"], t["z"], t["hidden_pct"], "/".join(t["by"])) for t in hidden)
            label(g, txt, (16, y), 15, (150, 160, 175)); y += 22
        save(g, "_Level1_Occlusion.png")

def level1_v2(fog):
    """M5 compositions from level_map_v2.py's raw renders and ArtSource/maps/level1_power_on_v2.json."""
    import json
    jp = os.path.join(HERE, "..", "maps", "level1_power_on_v2.json")
    if not os.path.exists(jp):
        return
    L = json.load(open(jp, encoding="utf-8"))
    fogp = os.path.join(HERE, "..", "exports_map", "Background", "Fog_Vignette_Playback.png")
    sizes = os.path.join(RAW, "l2_sizes.json")
    S = json.load(open(sizes)) if os.path.exists(sizes) else None
    views = {}
    for name, out, title in (("l2_close", "_Level1v2_GameCamera_Close.png", "closer start camera"), ("l2_overview", "_Level1v2_Overview.png", "full-map overview (zoom-out limit)")):
        far, near = os.path.join(RAW, name + "_far.png"), os.path.join(RAW, name + "_near.png")
        if not (os.path.exists(far) and os.path.exists(near)):
            continue
        g = stack(far, fogp, near); views[name] = g.copy()
        d = ImageDraw.Draw(g)
        fx0, fy0, fx1, fy1 = 450, 108, 1920 * 0.99, 1080 - 310
        for x in range(int(fx0), int(fx1), 24):
            d.line([(x, fy0), (x + 12, fy0)], fill=(90, 110, 130)); d.line([(x, fy1), (x + 12, fy1)], fill=(90, 110, 130))
        for y in range(int(fy0), int(fy1), 24):
            d.line([(fx0, y), (fx0, y + 12)], fill=(90, 110, 130)); d.line([(fx1, y), (fx1, y + 12)], fill=(90, 110, 130))
        cam = L["camera"]["start" if name == "l2_close" else "overview"]
        label(g, "Level 1 \"Power On\" v2 (20 x 12, M5 platforms) - %s, 1920x1080, Playback focus dashed" % title, (16, 12), 20)
        sub = "ortho size %.2f" % cam["orthographic_size"]
        if name == "l2_close":
            sub += "  -  %.0f%% of the island inside the focus, pan for the rest" % (100 * cam["island_coverage_in_focus"])
            if S:
                sub += "  -  Scout %.0f-%.0f px, Swarm %.0f px on screen" % (min(S["Enemy_Scout"]["close_on_screen_px"].values()),
                       max(S["Enemy_Scout"]["close_on_screen_px"].values()), max(S["Enemy_Swarm"]["close_on_screen_px"].values()))
        else:
            sub += "  (M4: 12.99, today's board 7.65)  -  46-tile road, 7 platform spots (6 with towers, tinted pads)"
        label(g, sub, (16, 40), 15, (150, 160, 175))
        save(g, out)
    top = os.path.join(RAW, "l2_top.png")
    if os.path.exists(top):
        im = Image.new("RGBA", (2300, 1500), (12, 18, 34, 255)); im.alpha_composite(Image.open(top).convert("RGBA"))
        img = im.convert("RGB"); d = ImageDraw.Draw(img)
        P = lambda x, z: ((x + 2) * 100, (13 - z) * 100)
        g = L["grid"]["island_rect"]
        for k in range(L["grid"]["width"] + 1):
            x = g["x_min"] + k; d.line([P(x, g["z_min"]), P(x, g["z_max"])], fill=(70, 90, 105), width=1)
        for k in range(L["grid"]["height"] + 1):
            z = g["z_min"] + k; d.line([P(g["x_min"], z), P(g["x_max"], z)], fill=(70, 90, 105), width=1)
        for x in range(L["grid"]["width"]):
            label(img, str(x), (P(x, 0)[0] - 6, P(0, -0.5)[1] + 8), 16, (150, 160, 175))
        for z in range(L["grid"]["height"]):
            label(img, str(z), (P(-0.5, z)[0] - 30, P(0, z)[1] - 9), 16, (150, 160, 175))
        for t in L["road"]["waypoints"]:
            cx, cy = P(t["x"], t["z"])
            d.rectangle([cx - 15, cy - 11, cx + 15, cy + 11], fill=(10, 16, 28))
            label(img, str(t["i"]), (cx - (5 if t["i"] < 10 else 10), cy - 10), 16, (110, 230, 255))
        for p_ in L["platforms"]:
            cx, cy = P(p_["position"][0], p_["position"][2])
            d.ellipse([cx - 22, cy - 22, cx + 22, cy + 22], fill=(255, 200, 90), outline=(20, 20, 20), width=2)
            label(img, str(p_["spot"]), (cx - 6, cy - 12), 22, (20, 20, 30))
            label(img, p_["rock"].replace("Platform_", ""), (cx - 26, cy + 24), 14, (255, 220, 150))
        for key, text in (("gate", "GATE"), ("vault", "VAULT")):
            cx, cy = P(L[key]["position"][0], L[key]["position"][2])
            d.rectangle([cx - 34, cy - 14, cx + 34, cy + 14], fill=(255, 90, 160) if key == "gate" else (90, 255, 170))
            label(img, text, (cx - 27, cy - 11), 18, (20, 20, 30))
        label(img, "Level 1 v2 from above - 20 x 12 tile grid with coordinates, road order 0..%d gate -> vault, platform spots 1-7" % (L["road"]["length"] - 1), (16, 10), 18)
        label(img, "wide M5 platforms (pad tinted with the tower colour; spot 6 empty = dim neutral)", (16, 36), 15, (150, 160, 175))
        save(img, "_Level1v2_TopDown.png")
    oj = os.path.join(RAW, "l2_occlusion.json")
    if "l2_overview" in views and os.path.exists(oj):
        O = json.load(open(oj)); g = views["l2_overview"]; d = ImageDraw.Draw(g)
        for t in O["preview"]["tiles"]:
            for x, y, hid in t["samples"]:
                d.ellipse([x - 1.4, y - 1.4, x + 1.4, y + 1.4], fill=(255, 60, 60) if hid else (60, 230, 110))
        label(g, "Level 1 v2 occlusion check (overview camera): green = road sample visible, red = hidden behind a platform/tower/deco/gate/vault", (16, 12), 18)
        y = 40
        for key in ("preview", "worst"):
            r = O[key]; hidden = [t for t in r["tiles"] if t["hidden_pct"] > 0]
            txt = "%s: %d of %d tiles fully visible" % (r["label"], len(r["tiles"]) - len(hidden), len(r["tiles"]))
            if hidden:
                txt += "; " + ", ".join("tile %d (%d,%d) %.1f%% by %s" % (t["i"], t["x"], t["z"], t["hidden_pct"], "/".join(t["by"])) for t in hidden)
            label(g, txt, (16, y), 15, (150, 160, 175)); y += 22
        save(g, "_Level1v2_Occlusion.png")
    sky = os.path.join(HERE, "..", "exports_map", "Background", "Sky_DataNight.png")
    for raw, out, title, sub in (("l2_pads_game.png", "_Pads_Tinted_GameCamera.png", "M5 pads at the closer game camera (100%)",
                                  "PadGlow tinted with the tower colour: Sentinel blue | Sniper green | Finisher red-orange | Guardian gold | Carousel ivory | empty pad = dim neutral"),
                                 ("l2_pads_close.png", "_Pads_Tinted_CloseUp.png", "M5 wide platforms with tinted pads - close-up",
                                  "Platform_Pillar, Platform_Cluster, Platform_Mesa; tower on the pad's BuildAnchor, clear space around the tower base")):
        p = os.path.join(RAW, raw)
        if os.path.exists(p):
            b = Image.open(sky).convert("RGBA").resize((1920, 1080)); b.alpha_composite(Image.open(p).convert("RGBA"))
            c = b.convert("RGB"); label(c, title, (16, 12), 20); label(c, sub, (16, 40), 15, (150, 160, 175))
            save(c, out)

def rings_m5b():
    """M5b: dashed rings next to towers of the same colour (close camera) + a 2x zoom on the Boss/Guardian pair."""
    import json
    far, near, pj = (os.path.join(RAW, "l2b_rings_" + k) for k in ("far.png", "near.png", "") )
    pj = os.path.join(RAW, "l2b_rings.json")
    fogp = os.path.join(HERE, "..", "exports_map", "Background", "Fog_Vignette_Playback.png")
    if not (os.path.exists(far) and os.path.exists(near) and os.path.exists(pj)):
        return
    g = stack(far, fogp, near)
    pix = json.load(open(pj))
    bx, by = pix["Enemy_Boss_7"]
    x0 = int(min(max(bx - 300, 0), g.width - 600)); y0 = int(min(max(by - 150, 0), g.height - 380))
    z = g.crop((x0, y0, x0 + 600, y0 + 380)).resize((1200, 760), Image.LANCZOS)
    label(z, "2x zoom: Boss (E7 yellow, dashed round ring) beside the Guardian (gold, solid hex pad)", (14, 10), 18)
    save(z, "_Rings_Dashed_Zoom.png")
    label(g, "M5b dashed enemy rings at the closer camera - enemies next to towers of the same colour", (16, 12), 20)
    label(g, "rings: thin, round, separate dashes (FX_EnemyRing 8 / _Tank 18 / _Boss 28 dashes)  -  pads: thick solid hexagons", (16, 40), 15, (150, 160, 175))
    save(g, "_Rings_Dashed_Close.png")

def level2():
    """M6 compositions from level_map_l2.py's raw renders and ArtSource/maps/level2_kernel_core.json."""
    import json
    jp = os.path.join(HERE, "..", "maps", "level2_kernel_core.json")
    if not os.path.exists(jp):
        return
    L = json.load(open(jp, encoding="utf-8"))
    fogp = os.path.join(HERE, "..", "exports_map", "Background", "Fog_Vignette_Playback.png")
    sj = os.path.join(RAW, "l3_sizes.json")
    S = json.load(open(sj)) if os.path.exists(sj) else None
    views = {}
    for name, out, title in (("l3_close", "_Level2_GameCamera_Close.png", "closer start camera"), ("l3_overview", "_Level2_Overview.png", "full-map overview (zoom-out limit)")):
        far, near = os.path.join(RAW, name + "_far.png"), os.path.join(RAW, name + "_near.png")
        if not (os.path.exists(far) and os.path.exists(near)):
            continue
        g = stack(far, fogp, near); views[name] = g.copy()
        cam = L["camera"]["start" if name == "l3_close" else "overview"]
        label(g, "Level 2 \"Kernel Core\" (24 x 16) - %s, 1920x1080, Playback focus" % title, (16, 12), 20)
        sub = "ortho size %.2f" % cam["orthographic_size"]
        if name == "l3_close" and S:
            sub += "  -  %.0f%% of the island inside the focus  -  Scout %.0f-%.0f px, Swarm %.0f px on screen" % (
                100 * cam["island_coverage_in_focus"], min(S["Enemy_Scout"]["close_on_screen_px"].values()),
                max(S["Enemy_Scout"]["close_on_screen_px"].values()), max(S["Enemy_Swarm"]["close_on_screen_px"].values()))
        else:
            sub += "  -  gates A (left) and B (right) with their own roads to the core, sealed gate C (far edge) for Level 3, 8 platform spots"
        label(g, sub, (16, 40), 15, (150, 160, 175))
        save(g, out)
    top = os.path.join(RAW, "l3_top.png")
    if os.path.exists(top):
        im = Image.new("RGBA", (2700, 1900), (12, 18, 34, 255)); im.alpha_composite(Image.open(top).convert("RGBA"))
        img = im.convert("RGB"); d = ImageDraw.Draw(img)
        P = lambda x, z: ((x + 2) * 100, (17 - z) * 100)
        g = L["grid"]["island_rect"]
        for k in range(L["grid"]["width"] + 1):
            x = g["x_min"] + k; d.line([P(x, g["z_min"]), P(x, g["z_max"])], fill=(70, 90, 105), width=1)
        for k in range(L["grid"]["height"] + 1):
            z = g["z_min"] + k; d.line([P(g["x_min"], z), P(g["x_max"], z)], fill=(70, 90, 105), width=1)
        for x in range(L["grid"]["width"]):
            label(img, str(x), (P(x, 0)[0] - 6, P(0, -0.5)[1] + 8), 16, (150, 160, 175))
        for z in range(L["grid"]["height"]):
            label(img, str(z), (P(-0.5, z)[0] - 30, P(0, z)[1] - 9), 16, (150, 160, 175))
        cols = {"A": (110, 230, 255), "B": (150, 255, 190)}
        for p_ in L["paths"]:
            for t in p_["waypoints"]:
                cx, cy = P(t["x"], t["z"])
                d.rectangle([cx - 19, cy - 11, cx + 19, cy + 11], fill=(10, 16, 28))
                label(img, "%s%d" % (p_["id"], t["i"]), (cx - (12 if t["i"] < 10 else 17), cy - 10), 16, cols[p_["id"]])
        for p_ in L["platforms"]:
            cx, cy = P(p_["position"][0], p_["position"][2])
            d.ellipse([cx - 22, cy - 22, cx + 22, cy + 22], fill=(255, 200, 90), outline=(20, 20, 20), width=2)
            label(img, str(p_["spot"]), (cx - 6, cy - 12), 22, (20, 20, 30))
            label(img, p_["rock"].replace("Platform_", ""), (cx - 26, cy + 24), 14, (255, 220, 150))
        for gt in L["gates"]:
            cx, cy = P(gt["position"][0], gt["position"][2])
            col = (255, 90, 160) if gt["state"] == "open" else (150, 160, 175)
            d.rectangle([cx - 52, cy - 14, cx + 52, cy + 14], fill=col)
            label(img, ("GATE " + gt["id"]) if gt["state"] == "open" else "C sealed", (cx - 45, cy - 11), 18, (20, 20, 30))
        cx, cy = P(L["core"]["position"][0], L["core"]["position"][2])
        d.rectangle([cx - 36, cy - 14, cx + 36, cy + 14], fill=(90, 255, 170)); label(img, "CORE", (cx - 26, cy - 11), 18, (20, 20, 30))
        label(img, "Level 2 \"Kernel Core\" from above - 24 x 16 grid with coordinates; path A (cyan) and path B (green) in order gate -> core, platform spots 1-8", (16, 10), 20)
        label(img, "path A %d tiles, path B %d tiles; gate C sealed (opens in Level 3); towers on spots 1, 2, 4, 5, 6, 8, spots 3 and 7 empty" % (
            L["paths"][0]["length"], L["paths"][1]["length"]), (16, 38), 16, (150, 160, 175))
        save(img, "_Level2_TopDown.png")
    oj = os.path.join(RAW, "l3_occlusion.json")
    if "l3_overview" in views and os.path.exists(oj):
        O = json.load(open(oj)); g = views["l3_overview"]; d = ImageDraw.Draw(g)
        for t in O["preview"]["tiles"]:
            for x, y, hid in t["samples"]:
                d.ellipse([x - 1.3, y - 1.3, x + 1.3, y + 1.3], fill=(255, 60, 60) if hid else (60, 230, 110))
        label(g, "Level 2 occlusion check (overview camera): green = road sample visible, red = hidden (both paths)", (16, 12), 18)
        y = 40
        for key in ("preview", "worst"):
            r = O[key]; hidden = [t for t in r["tiles"] if t["hidden_pct"] > 0]
            txt = "%s: %d of %d tiles fully visible" % (r["label"], len(r["tiles"]) - len(hidden), len(r["tiles"]))
            if hidden:
                txt += "; " + ", ".join("%s%d (%d,%d) %.1f%% by %s, lanes clear" % (t["path"], t["i"], t["x"], t["z"], t["hidden_pct"], "/".join(t["by"])) if not t["lane_hidden"] else
                                        "%s%d %.1f%% by %s" % (t["path"], t["i"], t["hidden_pct"], "/".join(t["by"])) for t in hidden)
            label(g, txt, (16, y), 15, (150, 160, 175)); y += 22
        save(g, "_Level2_Occlusion.png")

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
    level1(fog)
    level1_v2(fog)
    rings_m5b()
    level2()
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
