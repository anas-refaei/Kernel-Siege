"""
Kernel Siege UPGRADE TIERS - checks and preview sheet for the tier models (read-only on every FBX).

Tier files: tier 1 = the originals in Assets/Art/Models/<Towers|Enemies>/ (never modified),
higher tiers = Assets/Art/Models/Tiers/<Towers|Enemies>/<Name>_T<n>.fbx (Carousel: _T1 and _T2 there).

    blender -b --factory-startup --python tiers.py -- --anchors   # node names + Unity positions per tier
    blender -b --factory-startup --python tiers.py -- --cells     # game-camera cells -> <temp>/ks_tiers_raw/
    python tiers.py                                               # compose ArtSource/previews_map/_Tiers.png

Cells use compare_map.py's game camera (M2 axis fix, KernelSiegeBoard rotation 48/-32, Trial 1 zoom,
100 % in-game size); all tiers of one row share one camera centre, so heights and ground line compare.
Nothing is written into Assets/.
"""
import json, os, sys, tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.abspath(os.path.join(HERE, "..", ".."))
MODELS = os.path.join(PROJECT, "Assets", "Art", "Models")
OUT = os.path.join(PROJECT, "ArtSource", "previews_map", "_Tiers.png")
RAW = os.path.join(tempfile.gettempdir(), "ks_tiers_raw")
CELL = 280

# (row name, [(tier label, version it came from, path relative to Assets/Art/Models), ...])
def _tw(n):
    return ("Tower_" + n, [("T1", "original (v1)", "Towers/Tower_%s.fbx" % n),
                           ("T2", "step2_cores", "Tiers/Towers/Tower_%s_T2.fbx" % n),
                           ("T3", "step4_projectiles", "Tiers/Towers/Tower_%s_T3.fbx" % n)])
def _en(n):
    return ("Enemy_" + n, [("T1", "original (v1)", "Enemies/Enemy_%s.fbx" % n),
                           ("T2", "step4_projectiles", "Tiers/Enemies/Enemy_%s_T2.fbx" % n)])
ROWS = [_tw(n) for n in ("Sentinel", "Sniper", "Finisher", "Guardian")] + [
    ("Tower_Carousel", [("T1", "step9_carousel", "Tiers/Towers/Tower_Carousel_T1.fbx"),
                        ("T2", "step4_projectiles", "Tiers/Towers/Tower_Carousel_T2.fbx")])
] + [_en(n) for n in ("Swarm", "Scout", "Carrier", "Tank", "Boss")]

# names the C# looks up today (TowerView, EnemyView) or the upgrade plan will use
CODE_NAMES = ["TurretPivot", "MuzzlePoint", "Gyro", "BarrelSpin", "VisualRoot", "HealthBarAnchor",
              "LabelAnchor", "Crystals", "ThrowArm", "CrystalHalo"]

def code_relevant(name):
    return (name in CODE_NAMES or name.endswith("_Core") or name.startswith("Pip_")
            or name.startswith("Crystal_"))

# ------------------------------------------------------------------ Blender side
def blender_main(argv):
    import bpy
    from mathutils import Vector, Matrix
    sys.dont_write_bytecode = True
    sys.path.insert(0, HERE)
    import compare_map as cm          # main() only runs when it is the script itself
    os.makedirs(RAW, exist_ok=True)

    def load(rel):
        cm.reset(game=True)
        return cm.import_model(os.path.join(MODELS, rel))

    if "--anchors" in argv:
        report = {}
        for row, tiers in ROWS:
            report[row] = {}
            for tier, _, rel in tiers:
                objs = load(rel); bpy.context.view_layer.update()
                nodes = {}
                for o in objs:
                    n = o.name.split(".")[0]
                    p = o.matrix_world.translation
                    nodes[n] = {"parent": o.parent.name.split(".")[0] if o.parent else None,
                                "unity": [round(p.x, 3), round(p.z, 3), round(p.y, 3)]}
                lo, hi = cm.bounds(objs)
                report[row][tier] = {"file": rel, "height": round(hi.z - lo.z, 3), "nodes": nodes}
        with open(os.path.join(RAW, "anchors.json"), "w") as f:
            json.dump(report, f, indent=1)
        for row, tiers in report.items():
            names = sorted({n for t in tiers.values() for n in t["nodes"] if code_relevant(n)})
            print("[TIERS] %s  heights %s" % (row, " / ".join("%s %.3f" % (k, v["height"]) for k, v in tiers.items())))
            for n in names:
                cells = []
                for k, t in tiers.items():
                    nd = t["nodes"].get(n)
                    cells.append("%s %s" % (k, ("%s<%s>" % (nd["unity"], nd["parent"])) if nd else "MISSING"))
                print("[TIERS]    %-16s %s" % (n, " | ".join(cells)))

    if "--cells" in argv:
        size = cm.game_ortho_size()
        upx = 2 * size * (1920 / 1080) / 1920
        f = cm.unity_to_blender(cm.unity_forward(48, -32))
        u = cm.unity_to_blender(cm.unity_forward(48, -32, (0, 1, 0)))
        x = cm.unity_to_blender(cm.unity_forward(48, -32, (1, 0, 0)))
        for row, tiers in ROWS:
            lo = Vector((1e9,) * 3); hi = -lo
            for _, _, rel in tiers:                       # one shared centre per row
                a, b = cm.bounds(load(rel))
                lo = Vector(map(min, lo, a)); hi = Vector(map(max, hi, b))
            centre = (lo + hi) / 2
            for tier, _, rel in tiers:
                sc, cam = cm.reset(game=True)
                cm.import_model(os.path.join(MODELS, rel))
                cm.floor(-0.001, (0.03, 0.045, 0.075))
                cam.matrix_world = Matrix.Translation(centre - f * 60) @ Matrix((x, u, -f)).transposed().to_4x4()
                cam.data.ortho_scale = CELL * upx             # 100 % in-game size, never scaled
                cm.render(os.path.join(RAW, "%s_%s.png" % (row, tier)), CELL, CELL)
                print("[TIERS] cell", row, tier)

# ------------------------------------------------------------------ Pillow side
def compose():
    from PIL import Image, ImageDraw, ImageFont
    def font(s):
        for n in ("arialbd.ttf", "arial.ttf"):
            try:
                return ImageFont.truetype(n, s)
            except OSError:
                pass
        return ImageFont.load_default()
    left, top, gap, arrow = 230, 112, 10, 46
    ncol = 3
    W = left + ncol * CELL + (ncol - 1) * arrow + gap * 2
    H = top + len(ROWS) * (CELL + gap) + 40
    img = Image.new("RGB", (W, H), (12, 15, 24)); d = ImageDraw.Draw(img)
    d.text((16, 14), "Kernel Siege - upgrade tiers (game camera, 100 % in-game size)", font=font(26), fill=(235, 240, 248))
    d.text((16, 50), "T1 = first in the game, then T2, T3. Towers are promoted by completed processes, enemies by wave/level. Visual only.",
           font=font(16), fill=(150, 165, 190))
    col_x = lambda c: left + c * (CELL + arrow)
    for c in range(ncol):
        d.text((col_x(c) + CELL // 2 - 12, top - 26), "T%d" % (c + 1), font=font(22), fill=(235, 240, 248))
    for r, (row, tiers) in enumerate(ROWS):
        y = top + r * (CELL + gap)
        d.text((16, y + CELL // 2 - 22), row, font=font(19), fill=(235, 240, 248))
        d.text((16, y + CELL // 2 + 4), "%d tiers" % len(tiers), font=font(15), fill=(150, 165, 190))
        for c in range(ncol):
            x = col_x(c)
            if c < len(tiers):
                tier, src, rel = tiers[c]
                img.paste(Image.open(os.path.join(RAW, "%s_%s.png" % (row, tier))).convert("RGB"), (x, y))
                d.text((x + 8, y + 6), tier, font=font(18), fill=(235, 240, 248))
                d.text((x + 8, y + CELL - 24), src, font=font(14), fill=(170, 185, 210))
                if c + 1 < len(tiers):
                    ay = y + CELL // 2
                    d.line((x + CELL + 8, ay, x + CELL + arrow - 10, ay), fill=(120, 200, 230), width=3)
                    d.polygon([(x + CELL + arrow - 8, ay), (x + CELL + arrow - 18, ay - 7), (x + CELL + arrow - 18, ay + 7)], fill=(120, 200, 230))
            else:
                d.rectangle((x, y, x + CELL - 1, y + CELL - 1), outline=(40, 48, 66))
                d.text((x + CELL // 2 - 6, y + CELL // 2 - 12), "-", font=font(22), fill=(70, 80, 100))
    img.save(OUT); print("wrote", OUT, img.size)

if __name__ == "__main__":
    import importlib.util
    if importlib.util.find_spec("bpy"):
        blender_main(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else [])
    else:
        compose()
