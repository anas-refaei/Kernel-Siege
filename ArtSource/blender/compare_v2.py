"""
Kernel Siege art v2 - before/after renders (Blender, read-only on the originals)
================================================================================
Imports the ORIGINAL FBX files (Assets/Art/Models, read-only) and the v2 FBX files
(ArtSource/exports_v2) and renders them with the same camera, light and scale, so the
comparison shows exactly what Unity would receive. Nothing is written into Assets/.

Run:
    "D:\\unity\\blender.exe" -b --factory-startup --python compare_v2.py -- --models Tower_Sentinel,Tower_Sniper
    (no --models = every model that exists in both folders; add --no-game to skip the game camera)
Then build the images with:  python compose_v2.py

Raw renders go to <temp>/ks_compare_raw/ :
    <Model>__old.png / <Model>__new.png      3/4 view, same ortho scale for old and new
    game__old.png / game__new.png            lineup through the in-game board camera, 1920x1080
"""
import bpy, math, os, sys, glob, tempfile
from mathutils import Vector, Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.abspath(os.path.join(HERE, "..", ".."))
OLD = os.path.join(PROJECT, "Assets", "Art", "Models")
NEW = os.path.join(PROJECT, "ArtSource", "exports_v2")
RAW = os.path.join(tempfile.gettempdir(), "ks_compare_raw")
SUBS = ["Towers", "Enemies", "World", "Items", "FX"]
R = math.radians

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
MODELS = argv[argv.index("--models") + 1].split(",") if "--models" in argv else None
DO_GAME = "--no-game" not in argv
CELLS = argv[argv.index("--cells") + 1] if "--cells" in argv else None      # a versions/<name> folder
ANGLES = argv[argv.index("--angles") + 1].split(",") if "--angles" in argv else None   # new models, 2 views each
TOWERS_GAME = "--towers-game" in argv                                     # towers-only game-camera lineup
RING_DEMO = "--ring-demo" in argv                                         # FX_EnemyRing under every enemy
PROJ_DEMO = "--projectiles" in argv                                       # each projectile next to its tower
if "--old" in argv: OLD = os.path.abspath(argv[argv.index("--old") + 1])     # default: Assets/Art/Models (v1)
if "--new" in argv: NEW = os.path.abspath(argv[argv.index("--new") + 1])     # default: ArtSource/exports_v2

def label_for(folder):
    f = os.path.normpath(folder)
    if f == os.path.normpath(os.path.join(PROJECT, "Assets", "Art", "Models")): return "v1 (Assets/Art/Models)"
    if f == os.path.normpath(os.path.join(PROJECT, "ArtSource", "exports_v2")): return "current exports_v2"
    return os.path.basename(f)

def fbx(root, name):
    for sub in SUBS:
        p = os.path.join(root, sub, name + ".fbx")
        if os.path.exists(p):
            return p
    return None

def names(root):
    return sorted(os.path.splitext(os.path.basename(p))[0] for p in glob.glob(os.path.join(root, "*", "*.fbx")))

# ------------------------------------------------------------------ scene
def reset(game=False):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    sc.render.engine = 'BLENDER_EEVEE'
    sc.render.film_transparent = False
    try: sc.eevee.taa_render_samples = 48
    except Exception: pass
    sc.view_settings.view_transform = 'Standard'
    w = bpy.data.worlds.new("W"); sc.world = w
    try: w.use_nodes = True
    except Exception: pass
    bg = w.node_tree.nodes.get("Background")
    bg.inputs[0].default_value = (0.2, 0.23, 0.32, 1) if game else (0.05, 0.06, 0.09, 1)
    bg.inputs[1].default_value = 0.9 if game else 1.0
    def sun(name, energy, rot, color):
        ld = bpy.data.lights.new(name, 'SUN'); ld.energy = energy; ld.color = color
        o = bpy.data.objects.new(name, ld); o.rotation_euler = rot; sc.collection.objects.link(o)
        return o
    if game:
        # Unity BoardSun: rotation (55, -60, 0), intensity 1.25, warm white
        d = unity_to_blender(unity_forward(55, -60))
        o = sun("Sun", 3.2, (0, 0, 0), (1.0, 0.95, 0.88))
        o.rotation_euler = (-d).to_track_quat('Z', 'Y').to_euler()
    else:
        sun("Key", 3.2, (R(50), R(10), R(145)), (1.0, 0.96, 0.9))
        sun("Rim", 2.0, (R(-60), 0, R(-20)), (0.55, 0.75, 1.0))
        sun("Fill", 0.6, (R(70), 0, R(40)), (0.6, 0.6, 0.8))
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); cam.data.type = 'ORTHO'
    cam.data.clip_end = 500; sc.collection.objects.link(cam); sc.camera = cam
    return sc, cam

def floor(z=0.0, color=(0.022, 0.032, 0.055)):
    me = bpy.data.meshes.new("Floor")
    s = 80
    me.from_pydata([(-s, -s, z), (s, -s, z), (s, s, z), (-s, s, z)], [], [(0, 1, 2, 3)])
    m = bpy.data.materials.new("FloorMat")
    try: m.use_nodes = True
    except Exception: pass
    b = m.node_tree.nodes.get("Principled BSDF"); b.inputs["Base Color"].default_value = (*color, 1); b.inputs["Roughness"].default_value = 0.85
    me.materials.append(m)
    o = bpy.data.objects.new("Floor", me); bpy.context.scene.collection.objects.link(o)
    return o

def import_model(path, offset=(0, 0, 0), yaw=0.0):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=path)
    new = [o for o in bpy.data.objects if o not in before]
    roots = [o for o in new if o.parent is None]
    for r in roots:
        r.matrix_world = Matrix.Translation(Vector(offset)) @ Matrix.Rotation(yaw, 4, 'Z') @ r.matrix_world
    return new

def bounds(objs):
    lo = Vector((1e9, 1e9, 1e9)); hi = -lo
    bpy.context.view_layer.update()
    for o in objs:
        if o.type != 'MESH':
            continue
        for c in o.bound_box:
            w = o.matrix_world @ Vector(c)
            lo = Vector(map(min, lo, w)); hi = Vector(map(max, hi, w))
    return lo, hi

def render(path, w, h):
    sc = bpy.context.scene
    sc.render.resolution_x = w; sc.render.resolution_y = h
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)

# ------------------------------------------------------------------ per-model before/after
def compare_model(name):
    old, new = fbx(OLD, name), fbx(NEW, name)
    if not old or not new:
        print("[CMP] skip", name, "(missing old or new)"); return
    sc, cam = reset()
    a = import_model(old); b = import_model(new)
    lo, hi = bounds(a + b)
    floor(min(0.0, lo.z) - 0.002)
    center = (lo + hi) / 2; span = max(hi - lo)
    view = Vector((0.85, 1.15, 0.85)).normalized()
    cam.location = center + view * (span * 4 + 5)
    cam.rotation_euler = (-view).to_track_quat('-Z', 'Y').to_euler()
    cam.data.ortho_scale = span * 1.45 + 0.05
    for o in b: o.hide_render = True
    render(os.path.join(RAW, name + "__old.png"), 720, 720)
    for o in b: o.hide_render = False
    for o in a: o.hide_render = True
    render(os.path.join(RAW, name + "__new.png"), 720, 720)
    print("[CMP] rendered", name)

# ------------------------------------------------------------------ game camera (port of KernelSiegeBoard)
def unity_forward(pitch, yaw, v=(0, 0, 1)):
    """Unity Quaternion.Euler(pitch, yaw, 0) * v  (rotation order: Z, X, Y)."""
    x, y, z = v
    p, q = R(pitch), R(yaw)
    y, z = y * math.cos(p) - z * math.sin(p), y * math.sin(p) + z * math.cos(p)
    x, z = x * math.cos(q) + z * math.sin(q), -x * math.sin(q) + z * math.cos(q)
    return Vector((x, y, z))

def unity_to_blender(v):
    # verified mapping of the export: Unity +Z = Blender +Y, Unity +Y = Blender +Z, Unity +X = Blender -X
    return Vector((-v.x, v.z, v.y))

def game_ortho_size(path_length=14, W=1920, H=1080):
    """Same maths as KernelSiegeBoard.LayoutPath/TowerSpot/Build/Frame for the playback view."""
    L, connector = path_length, 5
    count = L + 1
    rows = 1 if count <= 14 else 2 if count <= 31 else 3
    row_len = math.ceil((count - (rows - 1) * (connector - 1)) / rows)
    p, d = Vector((0, 0, 0)), Vector((1, 0, 0)); run, back, left = 1, 0, rows
    pts = [p.copy()]
    for _ in range(L):
        if back > 0:
            step = Vector((0, 0, -1)); back -= 1
            if back == 0: d = -d; run = 1
        elif run >= row_len and left > 1:
            step = Vector((0, 0, -1)); back = connector - 1; left -= 1
        else:
            step = d.copy(); run += 1
        p = p + step; pts.append(p.copy())
    dirs = [(pts[i + 1] - pts[i]).normalized() for i in range(L)] + [None]
    dirs[L] = dirs[L - 1]
    xs = [q.x for q in pts]; zs = [q.z for q in pts]
    tower = Vector((round((min(xs) + max(xs)) / 2), 0, -2.5 if min(zs) < -0.5 else 2.2))
    portal = pts[0] - dirs[0] * 1.15; vault = pts[L] + dirs[L] * 1.55
    cloud = list(pts) + [vault + Vector((1, 2.4, 1)), vault - Vector((1, 0, 1)), portal + Vector((0, 2.2, 1.4)), portal - Vector((0, 0, 1.4)),
                         tower + Vector((0.8, 2, 0.8)), tower - Vector((0.8, 0, 0.8))]
    lo = Vector((min(c.x for c in cloud), min(c.y for c in cloud), min(c.z for c in cloud)))
    hi = Vector((max(c.x for c in cloud), max(c.y for c in cloud), max(c.z for c in cloud)))
    right, up = unity_forward(48, -32, (1, 0, 0)), unity_forward(48, -32, (0, 1, 0))
    corners = [Vector((lo.x if i & 1 == 0 else hi.x, lo.y if i & 2 == 0 else hi.y, lo.z if i & 4 == 0 else hi.z)) for i in range(8)]
    X = [c.dot(right) for c in corners]; Y = [c.dot(up) for c in corners]
    fw = 0.99 - 450 / W; fh = (1 - 108 / H) - 310 / H; aspect = W / H
    return max((max(Y) - min(Y)) / (2 * fh), (max(X) - min(X)) / (2 * fw * aspect)) * 1.06

LINEUP_TOWERS = ["Tower_Sentinel", "Tower_Sniper", "Tower_Finisher", "Tower_Guardian", "Tower_Carousel"]
LINEUP_ENEMIES = ["Enemy_Swarm", "Enemy_Scout", "Enemy_Carrier", "Enemy_Tank", "Enemy_Boss"]

def game_lineup(root, out, towers_only=False):
    sc, cam = reset(game=True)
    size = game_ortho_size()
    floor(0.0, (0.03, 0.045, 0.075))
    yaw = R(145)     # 3/4 front towards the camera
    objs = []
    towers = [n for n in LINEUP_TOWERS if fbx(root, n)]
    for i, n in enumerate(towers):
        ux = (i - (len(towers) - 1) / 2) * (1.9 if towers_only else 2.3)
        objs += import_model(fbx(root, n), unity_to_blender(Vector((ux, 0.26, 0.6 if not towers_only else 0.0))), yaw)
    enemies = [] if towers_only else [n for n in LINEUP_ENEMIES if fbx(root, n)]
    xs = [-3.2, -2.2, -1.0, 0.5, 2.6]
    for i, n in enumerate(enemies):
        objs += import_model(fbx(root, n), unity_to_blender(Vector((xs[i], 0.04, -2.0))), R(115))
    # map all three camera axes (Unity -> Blender is a mirror, so 'right' must be mapped, not recomputed)
    f = unity_to_blender(unity_forward(48, -32)); u = unity_to_blender(unity_forward(48, -32, (0, 1, 0)))
    x = unity_to_blender(unity_forward(48, -32, (1, 0, 0))); z = -f
    rot = Matrix((x, u, z)).transposed()
    center = unity_to_blender(Vector((0, 0.8, 0.0) if towers_only else (0, 0.5, -0.6)))
    cam.matrix_world = Matrix.Translation(center - f * 60) @ rot.to_4x4()
    cam.data.ortho_scale = 2 * size * (1920 / 1080)
    render(out, 1920, 1080)
    print("[CMP] game camera", root, "ortho size", round(size, 3))

# ------------------------------------------------------------------ choose-sheet cells
CELL_PX = 260
def render_cells(folder):
    """One cell per model of a version folder, seen through the game camera at 100% pixel size.
    Cached: a cell that already exists is never re-rendered (versions never change)."""
    out_dir = os.path.join(folder, "cells"); os.makedirs(out_dir, exist_ok=True)
    size = game_ortho_size()
    units_per_px = 2 * size * (1920 / 1080) / 1920
    f = unity_to_blender(unity_forward(48, -32)); u = unity_to_blender(unity_forward(48, -32, (0, 1, 0)))
    x = unity_to_blender(unity_forward(48, -32, (1, 0, 0)))
    rot = Matrix((x, u, -f)).transposed().to_4x4()
    for sub in SUBS:
        for p in sorted(glob.glob(os.path.join(folder, sub, "*.fbx"))):
            name = os.path.splitext(os.path.basename(p))[0]
            out = os.path.join(out_dir, name + ".png")
            if os.path.exists(out):
                continue
            sc, cam = reset(game=True)
            floor(-0.001, (0.03, 0.045, 0.075))
            yaw = R(145) if sub == "Towers" else R(115) if sub == "Enemies" else 0.0
            objs = import_model(p, (0, 0, 0), yaw)
            lo, hi = bounds(objs)
            centre = (lo + hi) / 2 if lo.x < 1e8 else Vector((0, 0, 0))
            cam.matrix_world = Matrix.Translation(centre - f * 60) @ rot
            cam.data.ortho_scale = CELL_PX * units_per_px
            render(out, CELL_PX, CELL_PX)
            print("[CMP] cell", name)

ENEMY_TINTS = ["4F81BD", "9BBB59", "C0504D", "F79646", "8064A2", "4BACC6", "E6C229", "E377C2", "17BECF"]   # game palette E1..

def srgb(hexv):
    c = [int(hexv[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return tuple(x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c)

def tint(objs, rgb):
    """Tint a neutral ring the way Unity would (base + emission colour); the FBX stays white."""
    for o in objs:
        if o.type == 'MESH':
            for m in o.data.materials:
                b = m.node_tree.nodes.get("Principled BSDF") if m.node_tree else None
                if b:
                    b.inputs["Base Color"].default_value = (*rgb, 1)
                    b.inputs["Emission Color"].default_value = (*rgb, 1)
                    b.inputs["Emission Strength"].default_value = 2.0

def ring_demo(out, big_scale=None):
    """Row 1: every enemy with its tinted ring. Rows 2-3: three per tile, 0.27 apart (as on the board)."""
    sc, cam = reset(game=True)
    size = game_ortho_size()
    floor(0.0, (0.03, 0.045, 0.075))
    RING_FOR = {"Enemy_Tank": "FX_EnemyRing_Tank", "Enemy_Boss": "FX_EnemyRing_Boss"}   # others: FX_EnemyRing
    face = R(90)                                             # enemies walk towards Unity +X
    def place(name, ux, uz, k):
        at = unity_to_blender(Vector((ux, 0.0, uz)))
        import_model(fbx(NEW, name), at, face)
        r = import_model(fbx(NEW, RING_FOR.get(name, "FX_EnemyRing")), at)
        s = (big_scale or {}).get(name, 1.0)          # optional per-type scale, as Unity could apply it
        for o in r:
            if o.parent is None:
                o.matrix_world = Matrix.Translation(Vector(at)) @ Matrix.Scale(s, 4) @ Matrix.Translation(-Vector(at)) @ o.matrix_world
        tint(r, srgb(ENEMY_TINTS[k % len(ENEMY_TINTS)]))
    row = [("Enemy_Swarm", -3.4), ("Enemy_Scout", -2.0), ("Enemy_Carrier", -0.6), ("Enemy_Tank", 1.0), ("Enemy_Boss", 3.2)]
    for k, (n, x) in enumerate(row):
        place(n, x, 2.2, k)
    k = 0      # three per tile, exactly like KernelSiegeBoard.EnemyPosition: lanes 0.27 apart
    for n, x, z in (("Enemy_Swarm", -2.8, 0.0), ("Enemy_Scout", -1.0, 0.0), ("Enemy_Carrier", 0.9, 0.0),
                    ("Enemy_Tank", -1.6, -2.6), ("Enemy_Boss", 1.4, -2.6)):
        for lane in (-1, 0, 1):
            place(n, x, z + lane * 0.27, k); k += 1
    f = unity_to_blender(unity_forward(48, -32)); u = unity_to_blender(unity_forward(48, -32, (0, 1, 0)))
    x = unity_to_blender(unity_forward(48, -32, (1, 0, 0)))
    cam.matrix_world = Matrix.Translation(unity_to_blender(Vector((0.0, 0.5, -0.2))) - f * 60) @ Matrix((x, u, -f)).transposed().to_4x4()
    cam.data.ortho_scale = 2 * size * (1920 / 1080)
    render(out, 1920, 1080)
    print("[CMP] ring demo")

PROJECTILE_FOR = [("Tower_Sentinel", "FX_Bolt_Sentinel"), ("Tower_Sniper", "FX_Beam_Sniper"),
                  ("Tower_Finisher", "FX_Tracer_Finisher"), ("Tower_Guardian", "FX_Shard_Guardian"),
                  ("Tower_Carousel", "FX_Bomb")]

def projectile_demo(out):
    """Every tower fires sideways across the screen; its projectile is in flight 0.8 in front of the
    tower's real MuzzlePoint, aligned with the turret (as BoltFx does with LookRotation)."""
    sc, cam = reset(game=True)
    size = game_ortho_size()
    floor(0.0, (0.03, 0.045, 0.075))
    fire = Vector((0.85, 0.0, 0.53)).normalized()                 # Unity direction across the screen (to the right)
    yaw = math.atan2(fire.x, fire.z)                               # Unity yaw -> same angle about Blender Z
    row = Vector((-fire.z, 0.0, fire.x))                           # towers stacked perpendicular to the fire direction
    for i, (tower, proj) in enumerate(PROJECTILE_FOR):
        if not fbx(NEW, tower) or not fbx(NEW, proj):
            continue
        base = row * ((i - 2) * 1.9)
        objs = import_model(fbx(NEW, tower), unity_to_blender(base + Vector((0, 0.26, 0))), yaw)
        bpy.context.view_layer.update()
        muzzle = next((o for o in objs if o.name.startswith("MuzzlePoint")), None)
        start = muzzle.matrix_world.translation if muzzle else unity_to_blender(base + Vector((0, 1.0, 0)))
        at = start + unity_to_blender(fire) * 0.8
        for o in import_model(fbx(NEW, proj), (0, 0, 0), yaw):
            if o.parent is None:
                o.matrix_world = Matrix.Translation(at) @ o.matrix_world
    f = unity_to_blender(unity_forward(48, -32)); u = unity_to_blender(unity_forward(48, -32, (0, 1, 0)))
    x = unity_to_blender(unity_forward(48, -32, (1, 0, 0)))
    cam.matrix_world = Matrix.Translation(unity_to_blender(Vector((0.4, 0.8, 0.0))) - f * 60) @ Matrix((x, u, -f)).transposed().to_4x4()
    cam.data.ortho_scale = 2 * size * (1920 / 1080)
    render(out, 1920, 1080)
    print("[CMP] projectile demo")

def render_angles(name):
    p = fbx(NEW, name)
    if not p:
        print("[CMP] no new model", name); return
    for k, view in enumerate([Vector((0.85, 1.15, 0.85)), Vector((-1.15, -0.55, 0.8))]):
        sc, cam = reset()
        objs = import_model(p)
        lo, hi = bounds(objs)
        floor(min(0.0, lo.z) - 0.002)
        center = (lo + hi) / 2; span = max(hi - lo); view = view.normalized()
        cam.location = center + view * (span * 4 + 5)
        cam.rotation_euler = (-view).to_track_quat('-Z', 'Y').to_euler()
        cam.data.ortho_scale = span * 1.45 + 0.05
        render(os.path.join(RAW, "%s__angle%d.png" % (name, k + 1)), 720, 720)
    print("[CMP] angles", name)

def main():
    if CELLS:
        render_cells(CELLS); return
    if PROJ_DEMO:
        os.makedirs(RAW, exist_ok=True); projectile_demo(os.path.join(RAW, "projdemo__new.png")); return
    if RING_DEMO:
        os.makedirs(RAW, exist_ok=True)
        ring_demo(os.path.join(RAW, "ringdemo__new.png"))
        return
    if ANGLES or TOWERS_GAME:
        os.makedirs(RAW, exist_ok=True)
        for n in ANGLES or []:
            render_angles(n)
        if TOWERS_GAME:
            game_lineup(NEW, os.path.join(RAW, "gametowers__new.png"), towers_only=True)
        return
    os.makedirs(RAW, exist_ok=True)
    with open(os.path.join(RAW, "_labels.txt"), "w", encoding="utf-8") as fh:
        fh.write(label_for(OLD) + chr(10) + label_for(NEW) + chr(10))
    todo = MODELS or [n for n in names(NEW) if n in names(OLD)]
    for n in todo:
        compare_model(n)
    if DO_GAME:
        game_lineup(OLD, os.path.join(RAW, "game__old.png"))
        game_lineup(NEW, os.path.join(RAW, "game__new.png"))
    print("[CMP] DONE raw renders in", RAW)

main()
