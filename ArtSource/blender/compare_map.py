"""
Kernel Siege MAP ART - renders for the map pieces (Blender, read-only on every model it imports).
The game-camera helpers are copied from compare_v2.py (that file is not modified and cannot be
imported because it runs on load). Nothing is written into Assets/ or exports_v2/.

    blender -b --factory-startup --python compare_map.py -- --cells <ArtSource/versions/<name>>
    blender -b --factory-startup --python compare_map.py -- --rocks-game
    blender -b --factory-startup --python compare_map.py -- --platform-demo
Raw renders go to <temp>/ks_map_raw/; python compose_map.py turns them into ArtSource/previews_map/_*.png
"""
import bpy, math, os, random, sys, glob, tempfile
from mathutils import Vector, Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.abspath(os.path.join(HERE, "..", ".."))
V2 = os.path.join(PROJECT, "ArtSource", "exports_v2")        # towers, slot, enemies (read-only)
MAP = os.path.join(PROJECT, "ArtSource", "exports_map")      # map pieces (read-only here)
RAW = os.path.join(tempfile.gettempdir(), "ks_map_raw")
SUBS = ["Rocks", "Road", "Ground", "Background", "FX", "Structures", "Levels"]               # map folders (the v2 folders are handled by compare_v2.py)
V2SUBS = ["Towers", "Enemies", "World", "Items", "FX"]
R = math.radians
argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
opt = lambda k: argv[argv.index(k) + 1] if k in argv else None

def find(name):
    for root, subs in ((MAP, SUBS), (V2, V2SUBS)):
        for s in subs:
            p = os.path.join(root, s, name + ".fbx")
            if os.path.exists(p):
                return p
    raise FileNotFoundError(name)

# ---------------------------------------------------------------- helpers copied from compare_v2.py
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
def unity_forward(pitch, yaw, v=(0, 0, 1)):
    """Unity Quaternion.Euler(pitch, yaw, 0) * v  (rotation order: Z, X, Y)."""
    x, y, z = v
    p, q = R(pitch), R(yaw)
    y, z = y * math.cos(p) - z * math.sin(p), y * math.sin(p) + z * math.cos(p)
    x, z = x * math.cos(q) + z * math.sin(q), -x * math.sin(q) + z * math.cos(q)
    return Vector((x, y, z))

def unity_to_blender(v):
    # M2 fix: Unity +Z = Blender +Y, Unity +Y = Blender +Z and Unity +X = Blender +X (compare_v2.py uses -X).
    # Unity's FBX import never mirrors a model, and a left-handed (Unity) -> right-handed (Blender) mapping
    # that keeps shapes un-mirrored must have determinant -1: (x, z, y). The old (-x, z, y) has
    # determinant +1, so together with its mirrored camera every imported model appeared mirrored in
    # its own X axis (layouts looked right). Evidence: the exported PathTile arrow points to Blender -X,
    # and KernelSiegeBoard.cs (line 86) relies on that arrow being Unity local -X.
    return Vector((v.x, v.z, v.y))

def unity_yaw_to_blender(deg):
    """Unity rotation about +Y (turns +Z towards +X) as a Blender rotation about +Z (radians)."""
    return -R(deg)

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


# ---------------------------------------------------------------- map renders
def game_camera(cam, centre_unity, size=None):
    """Point the camera exactly like KernelSiegeBoard (ortho, rotation 48/-32/0), 1920x1080 game zoom."""
    size = size or game_ortho_size()
    f = unity_to_blender(unity_forward(48, -32)); u = unity_to_blender(unity_forward(48, -32, (0, 1, 0)))
    x = unity_to_blender(unity_forward(48, -32, (1, 0, 0)))
    cam.matrix_world = Matrix.Translation(unity_to_blender(Vector(centre_unity)) - f * 60) @ Matrix((x, u, -f)).transposed().to_4x4()
    cam.data.ortho_scale = 2 * size * (1920 / 1080)
    return size

def anchor(objs, name):
    bpy.context.view_layer.update()
    o = next((o for o in objs if o.name.split(".")[0] == name), None)
    return o.matrix_world.translation.copy() if o else None

def render_cells(folder):
    """Choose-sheet cells for the map folders, at the game camera. 100% size when the model fits the
    260 px cell; bigger models (clouds, far islands, levels) are scaled to fit and get a '.scaled' marker."""
    out_dir = os.path.join(folder, "cells"); os.makedirs(out_dir, exist_ok=True)
    size = game_ortho_size()
    upx = 2 * size * (1920 / 1080) / 1920
    for sub in SUBS:
        for p in sorted(glob.glob(os.path.join(folder, sub, "*.fbx"))):
            name = os.path.splitext(os.path.basename(p))[0]
            out = os.path.join(out_dir, name + ".png")
            if os.path.exists(out):
                continue
            sc, cam = reset(game=True)
            objs = import_model(p)
            lo, hi = bounds(objs)
            floor(min(0.0, lo.z) - 0.001, (0.03, 0.045, 0.075))
            centre = (lo + hi) / 2
            span = max(hi.x - lo.x, hi.y - lo.y, (hi.z - lo.z) * 1.4)
            ortho = 260 * upx
            if span * 1.15 > ortho:
                ortho = span * 1.15
                open(os.path.join(out_dir, name + ".scaled"), "w").close()
            f = unity_to_blender(unity_forward(48, -32)); u = unity_to_blender(unity_forward(48, -32, (0, 1, 0)))
            x = unity_to_blender(unity_forward(48, -32, (1, 0, 0)))
            cam.matrix_world = Matrix.Translation(centre - f * 60) @ Matrix((x, u, -f)).transposed().to_4x4()
            cam.data.ortho_scale = ortho
            render(out, 260, 260)
            print("[MAPCMP] cell", name)

def rocks_game(out):
    sc, cam = reset(game=True)
    floor(0.0, (0.03, 0.045, 0.075))
    names = ["Rock_Pillar", "Rock_Cluster", "Rock_Mesa", "Rock_Broken", "Rock_Pebbles"]
    xs = [-5.4, -2.6, 0.4, 2.9, 4.6]
    for n, x in zip(names, xs):
        import_model(find(n), unity_to_blender(Vector((x, 0, 0))))
    game_camera(cam, (0.0, 0.3, 0.0))
    render(out, 1920, 1080)
    print("[MAPCMP] rocks game")

def platform_scene(rock, tower, at=(0, 0, 0)):
    """Rock + the existing TowerSlot on its SlotAnchor + a final tower on the slot's BuildAnchor."""
    base = unity_to_blender(Vector(at))
    r = import_model(find(rock), base)
    a = anchor(r, "SlotAnchor")
    s = import_model(find("TowerSlot"), a)
    b = anchor(s, "BuildAnchor")
    t = import_model(find(tower), b, R(150))
    lo, hi = bounds(r + s + t)
    return r + s + t, hi.z

def platform_demo(out_close, out_game):
    sc, cam = reset()
    objs, top = platform_scene("Rock_Cluster", "Tower_Sniper")
    lo, hi = bounds(objs)
    floor(0.0)
    centre = (lo + hi) / 2; span = max(hi - lo); view = Vector((0.85, 1.15, 0.85)).normalized()
    cam.location = centre + view * (span * 4 + 5)
    cam.rotation_euler = (-view).to_track_quat('-Z', 'Y').to_euler()
    cam.data.ortho_scale = span * 1.35
    render(out_close, 900, 900)
    print("[MAPCMP] platform close-up, tallest point %.3f" % top)
    sc, cam = reset(game=True)
    floor(0.0, (0.03, 0.045, 0.075))
    tops = []
    for rock, tower, x in (("Rock_Pillar", "Tower_Sentinel", -3.2), ("Rock_Cluster", "Tower_Sniper", 0.0), ("Rock_Mesa", "Tower_Carousel", 3.4)):
        tops.append((rock, tower, platform_scene(rock, tower, (x, 0, 0))[1]))
    game_camera(cam, (0.0, 0.8, 0.0))
    render(out_game, 1920, 1080)
    for r_, t_, h in tops:
        print("[MAPCMP] tallest point %s + %s: %.3f" % (r_, t_, h))

# ---------------------------------------------------------------- M2 road / ground / island edge
TILE_Y = 0.04                                     # KernelSiegeBoard.TileY: road tiles sit 0.04 above the ground
ROAD = ["PathTile_Straight", "PathTile_Corner_L", "PathTile_Corner_R", "PathTile_Merge_L", "PathTile_Merge_R"]

def place(name, unity_pos, unity_yaw=0.0):
    return import_model(find(name), unity_to_blender(Vector(unity_pos)), unity_yaw_to_blender(unity_yaw))

def tile_yaw(d_in):
    """KernelSiegeBoard rule: LookRotation(dir) * Euler(0, 90, 0) -> a Unity yaw in degrees.
    For corners and merges 'dir' is the direction travelled INTO the tile (main road for merges)."""
    return math.degrees(math.atan2(d_in[0], d_in[1])) + 90.0

def road_top(out_dir):
    """Each road piece at rotation 0, straight down (image right = Unity +X, image up = Unity +Z)."""
    for n in ROAD:
        sc, cam = reset(game=True)
        floor(-TILE_Y, (0.074, 0.090, 0.098))
        place(n, (0, 0, 0))
        cam.matrix_world = Matrix.Translation((0, 0, 20))
        cam.data.ortho_scale = 1.5
        render(os.path.join(out_dir, "top_" + n + ".png"), 420, 420)
    print("[MAPCMP] road top views")

def test_layout():
    """Small island: 10 x 6 ground, a road with a right corner, a merge and a left corner, cliffs, one platform."""
    rng = random.Random(3)
    for gx in range(-4, 5, 2):
        for gz in range(-2, 3, 2):
            place(rng.choice(["GroundTile_A", "GroundTile_B", "GroundTile_C"]), (gx, 0, gz), 90 * rng.randrange(4))
    main_road = [(x, 2) for x in range(-4, 1)] + [(0, 1), (0, 0), (0, -1), (0, -2)] + [(x, -2) for x in range(1, 5)]
    branch = [(x, -1) for x in range(-4, 0)]
    tiles = {}
    for path in (main_road, branch):
        for i, p in enumerate(path):
            d_in = (p[0] - path[i - 1][0], p[1] - path[i - 1][1]) if i else (path[1][0] - p[0], path[1][1] - p[1])
            d_out = (path[i + 1][0] - p[0], path[i + 1][1] - p[1]) if i + 1 < len(path) else d_in
            if p in tiles:                                          # the branch's last tile is the merge: keep the main tile
                continue
            tiles[p] = (d_in, d_out)
    tiles[(0, -1)] = ((0, -1), (0, -1), "PathTile_Merge_R")        # branch arrives from -X = right of travel (-Z)
    for p, t in tiles.items():
        d_in, d_out = t[0], t[1]
        cross = d_in[1] * d_out[0] - d_in[0] * d_out[1]             # Unity Vector3.Cross(d_in, d_out).y
        piece = t[2] if len(t) > 2 else "PathTile_Straight" if cross == 0 else ("PathTile_Corner_R" if cross > 0 else "PathTile_Corner_L")
        place(piece, (p[0], TILE_Y, p[1]), tile_yaw(d_in))
        print("[MAPCMP] tile (%d,%d) %s yaw %.0f" % (p[0], p[1], piece, tile_yaw(d_in) % 360))
    for i, x in enumerate(range(-4, 5, 2)):                        # cliffs: rotation 0 = outside towards +Z
        place(("IslandEdge_Straight", "IslandEdge_Straight_B")[i % 2], (x, 0, 3), 0)
        place(("IslandEdge_Straight_B", "IslandEdge_Straight")[i % 2], (x, 0, -3), 180)
    for i, z in enumerate(range(-2, 3, 2)):
        place(("IslandEdge_Straight", "IslandEdge_Straight_B")[i % 2], (5, 0, z), 90)
        place(("IslandEdge_Straight_B", "IslandEdge_Straight")[i % 2], (-5, 0, z), 270)
    for (cx, cz), yaw in (((5, 3), 0), ((5, -3), 90), ((-5, -3), 180), ((-5, 3), 270)):
        place("IslandEdge_Corner", (cx, 0, cz), yaw)
    r = place("Rock_Pillar", (2.6, 0, 0.5))
    s = import_model(find("TowerSlot"), anchor(r, "SlotAnchor"))
    import_model(find("Tower_Sentinel"), anchor(s, "BuildAnchor"), unity_yaw_to_blender(-120))
    place("Rock_Pebbles", (-2.2, 0, 0.6), 30)
    place("Rock_Broken", (3.4, 0, 2.3), 200)

ENEMY_CHECK = (-2.0, 2.0)          # M2b: one Scout (enemy E1, blue ring = closest to the road cyan) on a straight tile

def enemy_on_road(kind="Enemy_Scout", at=ENEMY_CHECK, d=(1, 0), tint_hex="4F81BD"):
    """Enemy + its tinted ring at the board's ground position (TileY), facing LookRotation(dir)."""
    yaw = math.degrees(math.atan2(d[0], d[1]))
    ring = place("FX_EnemyRing", (at[0], TILE_Y, at[1]), yaw)
    tint(ring, srgb(tint_hex))
    place(kind, (at[0], TILE_Y, at[1]), yaw)

def road_game(out_layout, out_pieces):
    sc, cam = reset(game=True)
    sc.render.film_transparent = True                # compose_map puts a dark sky behind it (M3 makes the real one)
    test_layout()
    enemy_on_road()
    size = game_camera(cam, (0.0, 0.0, -0.4))
    render(out_layout, 1920, 1080)
    game_camera(cam, (ENEMY_CHECK[0], 0.3, ENEMY_CHECK[1]), size / 2)        # same view, 2x zoom on the enemy (compose crops it)
    render(out_layout.replace(".png", "_enemy2x.png"), 1920, 1080)
    sc, cam = reset(game=True)
    sc.render.film_transparent = True
    for i, n in enumerate(ROAD):                     # every piece at rotation 0, 100 % game size
        place(n, (-4.4 + i * 2.2, 0, 3.0))
    for i, n in enumerate(["GroundTile_A", "GroundTile_B", "GroundTile_C"]):
        place(n, (-3.0 + i * 3.0, 0, 0.2))
    for i, n in enumerate(["IslandEdge_Straight", "IslandEdge_Straight_B", "IslandEdge_Corner"]):
        place(n, (-3.0 + i * 3.0, 0, -3.4), 180)       # cliff face towards the camera, like the near island edge
    game_camera(cam, (0.0, 0.0, 0.0))
    render(out_pieces, 1920, 1080)
    print("[MAPCMP] road game views")

# ---------------------------------------------------------------- M3 data sky
SKY_PNG = os.path.join(MAP, "Background", "Sky_DataNight.png")
CAM_F, CAM_R, CAM_U = unity_forward(48, -32), unity_forward(48, -32, (1, 0, 0)), unity_forward(48, -32, (0, 1, 0))
LAYER_HUG, LAYER_SEA, LAYER_DEEP = -3.3, -6.5, -9.5          # cloud heights: around the cliff tips, the sea, deeper
FAR_ISLAND_Y, SPIRE_FOOT_Y = -15.0, -30.0

def to_screen(p, centre):
    d = Vector(p) - Vector(centre)
    return d.dot(CAM_R), d.dot(CAM_U)

def from_screen(sx, sy, y, centre):
    """Unity point at height y that the game camera shows at screen offset (sx, sy) from the centre (units)."""
    c = Vector(centre)
    t = (y - c.y - sx * CAM_R.y - sy * CAM_U.y) / CAM_F.y
    return c + CAM_R * sx + CAM_U * sy + CAM_F * t

def island_hull(island, centre, bottom=-3.0):
    """Screen-space convex hull of the island box (top surface + cliff tips)."""
    x0, x1, z0, z1 = island
    pts = [to_screen((x, y, z), centre) for x in (x0, x1) for z in (z0, z1) for y in (0.0, bottom)]
    pts = sorted(set(pts))
    def half(seq):
        h = []
        for p in seq:
            while len(h) >= 2 and (h[-1][0] - h[-2][0]) * (p[1] - h[-2][1]) - (h[-1][1] - h[-2][1]) * (p[0] - h[-2][0]) <= 0:
                h.pop()
            h.append(p)
        return h
    lo, hi = half(pts), half(pts[::-1])
    return lo[:-1] + hi[:-1]                                   # counter-clockwise

def hull_distance(hull, s):
    """Signed distance (screen units) from s to the hull: negative inside."""
    inside, best = True, 1e9
    for i in range(len(hull)):
        a, b = Vector(hull[i]), Vector(hull[(i + 1) % len(hull)])
        p = Vector(s)
        e = b - a
        if e.x * (p.y - a.y) - e.y * (p.x - a.x) < 0:
            inside = False
        t = max(0.0, min(1.0, (p - a).dot(e) / e.length_squared))
        best = min(best, (a + e * t - p).length)
    return -best if inside else best

def background_layout(island, centre, size, seed=1, aspect=1920 / 1080):
    """Clouds, data particles and far elements that fill what the game camera sees around the island.
    island = (x0, x1, z0, z1) in Unity units, centre = the camera's look-at point, size = ortho size.
    Returns [(model, (x, y, z), yaw_deg, scale, group)] in Unity coordinates; group 'far' is drawn under
    Fog_Vignette.png, group 'near' (clouds hugging the cliffs) with the island, above the fog."""
    rng = random.Random(seed)
    W2, H2 = size * aspect, size
    hull = island_hull(island, centre)
    out, reserved = [], []
    # far city: islands and spire clusters in the screen corners away from the island
    for sx, sy, scl in ((-0.74, 0.62, 0.42), (0.80, -0.62, 0.36), (0.58, 0.80, 0.28)):   # ortho: 'far' = small + dark
        s = (sx * W2, sy * H2)
        if hull_distance(hull, s) > 1.5:
            out.append(("BG_FarIsland", tuple(from_screen(*s, FAR_ISLAND_Y, centre)), rng.uniform(0, 360), scl, "far"))
            reserved.append((s, 2.6))
    for cx, cy, n in ((0.82, 0.55, 5), (-0.88, -0.30, 3), (-0.45, 0.88, 3)):
        for k in range(n):
            s = (cx * W2 + (k - (n - 1) / 2) * 0.7 + rng.uniform(-0.15, 0.15), cy * H2 + rng.uniform(-0.5, 0.5))
            if hull_distance(hull, s) > 1.0:
                out.append(("BG_ServerSpire", tuple(from_screen(*s, SPIRE_FOOT_Y, centre)), rng.uniform(0, 90), rng.uniform(0.38, 0.55), "far"))
        reserved.append(((cx * W2, cy * H2 + 1.5), 2.4))
    near_reserved = lambda s: any((Vector(s) - Vector(c)).length < r for c, r in reserved)
    # M3b: fewer, wider banks on a coarser jittered screen grid (a little beyond the frame so drifting never
    # shows an empty edge). 'near' = the ring the cliffs fall into: rendered with the island, never fogged.
    cell = 5.2
    nx, ny = int((W2 + 4) * 2 / cell) + 1, int((H2 + 4) * 2 / cell) + 1
    for i in range(nx):
        for j in range(ny):
            s = (-W2 - 4 + (i + rng.uniform(0.2, 0.8)) * cell, -H2 - 4 + (j + rng.uniform(0.2, 0.8)) * cell)
            d = hull_distance(hull, s)
            if d < -2.0:
                continue                                        # hidden behind the island
            if near_reserved(s) and rng.random() < 0.85:
                continue                                        # gaps where the far city shows through
            yaw = 90 + rng.uniform(-20, 20)                     # banks lie roughly along one drift direction (+X)
            if d < 2.2:
                out.append((rng.choice(("Cloud_Medium", "Cloud_Small")), tuple(from_screen(*s, LAYER_HUG, centre)), yaw,
                            rng.uniform(0.9, 1.15), "near"))
            elif rng.random() < 0.72:
                y = LAYER_DEEP if rng.random() < 0.35 else LAYER_SEA
                out.append((rng.choice(("Cloud_Large", "Cloud_Large", "Cloud_Medium")), tuple(from_screen(*s, y, centre)), yaw,
                            rng.uniform(0.9, 1.2), "far"))
    # data particles: a few dim dots and only four short streaks drifting towards +X, never over the island
    streaks = 0
    for k in range(40):
        s = (rng.uniform(-W2, W2), rng.uniform(-H2, H2))
        if hull_distance(hull, s) < 0.8:
            continue
        streak = streaks < 4 and k % 4 == 0
        streaks += streak
        if not streak and k % 2:
            continue                                            # ~14 motes
        out.append(("FX_DataStreak" if streak else "FX_DataMote", tuple(from_screen(*s, rng.uniform(-1.5, -6.0), centre)),
                    90 + rng.uniform(-10, 10) if streak else 0.0, rng.uniform(0.8, 1.1), "far"))
    return out

def place_layout(items, group=None):
    for name, pos, yaw, scale, g in items:
        if group and g != group:
            continue
        objs = place(name, pos, yaw)
        for o in objs:
            if o.parent is None:
                o.scale = (scale, scale, scale)

def sky_backdrop(centre, size, aspect=1920 / 1080):
    """Sky_DataNight.png on an unlit quad filling the frame far behind everything (what a camera
    background quad does in Unity)."""
    c = unity_to_blender(Vector(centre) + CAM_F * 150)
    r, u = unity_to_blender(CAM_R) * size * aspect, unity_to_blender(CAM_U) * size
    me = bpy.data.meshes.new("Sky")
    me.from_pydata([c - r - u, c + r - u, c + r + u, c - r + u], [], [(0, 1, 2, 3)])
    uv = me.uv_layers.new()
    for li, (a, b) in enumerate(((0, 0), (1, 0), (1, 1), (0, 1))):
        uv.data[li].uv = (a, b)
    m = bpy.data.materials.new("SkyMat")
    try: m.use_nodes = True
    except Exception: pass
    nt = m.node_tree
    for n in list(nt.nodes):
        nt.nodes.remove(n)
    tex = nt.nodes.new("ShaderNodeTexImage"); tex.image = bpy.data.images.load(SKY_PNG)
    em = nt.nodes.new("ShaderNodeEmission"); out = nt.nodes.new("ShaderNodeOutputMaterial")
    nt.links.new(tex.outputs["Color"], em.inputs["Color"]); nt.links.new(em.outputs["Emission"], out.inputs["Surface"])
    me.materials.append(m)
    o = bpy.data.objects.new("Sky", me); bpy.context.scene.collection.objects.link(o)

TEST_ISLAND = (-5.0, 5.0, -3.0, 3.0)

def report_visibility(island, centre, size, aspect=1920 / 1080):
    """What the game camera sees around the island: free screen margin on each side, and how far the
    frame reaches at each background layer."""
    hull = island_hull(island, centre)
    upx = 1080 / (2 * size)
    xs, ys = [p[0] for p in hull], [p[1] for p in hull]
    W2 = size * aspect
    print("[MAPCMP] ortho size %.2f, %.1f px per unit" % (size, upx))
    print("[MAPCMP] free margin around the island (screen units / px): left %.1f/%d right %.1f/%d top %.1f/%d bottom %.1f/%d" % (
        min(xs) + W2, (min(xs) + W2) * upx, W2 - max(xs), (W2 - max(xs)) * upx, size - max(ys), (size - max(ys)) * upx,
        min(ys) + size, (min(ys) + size) * upx))
    for y in (LAYER_HUG, LAYER_SEA, LAYER_DEEP):
        pts = [from_screen(sx, sy, y, centre) for sx in (-W2, W2) for sy in (-size, size)]
        print("[MAPCMP] frame at y %.1f covers x %.1f..%.1f, z %.1f..%.1f" % (y, min(p.x for p in pts), max(p.x for p in pts),
              min(p.z for p in pts), max(p.z for p in pts)))

def sky_game(out_alone, out_island, out_overview):
    centre = (0.0, 0.0, -0.4)
    size = game_ortho_size()
    items = background_layout(TEST_ISLAND, centre, size)
    report_visibility(TEST_ISLAND, centre, size)
    counts = {}
    for n, *_ in items:
        counts[n] = counts.get(n, 0) + 1
    print("[MAPCMP] background:", ", ".join("%s %d" % kv for kv in sorted(counts.items())))
    # M3b: two passes, like the Unity set-up we suggest - far background (sky + far group) under the fog
    # vignette, then the island with its near clouds on top (compose_map does the stacking).
    sc, cam = reset(game=True)
    place_layout(items, "far")
    game_camera(cam, centre, size)
    sky_backdrop(centre, size)
    render(out_alone.replace(".png", "_far.png"), 1920, 1080)
    for out, island in ((out_alone, False), (out_island, True)):
        sc, cam = reset(game=True)
        sc.render.film_transparent = True
        if island:
            test_layout(); enemy_on_road()
        place_layout(items, "near")
        game_camera(cam, centre, size)
        render(out.replace(".png", "_near.png"), 1920, 1080)
    # overview: same camera direction zoomed out x2.2 - shows the layout reaches past the frame
    sc, cam = reset(game=True)
    test_layout(); place_layout(items)
    game_camera(cam, centre, size * 2.2)
    sky_backdrop(centre, size * 2.2)
    render(out_overview, 1920, 1080)
    print("[MAPCMP] sky views")

def main():
    os.makedirs(RAW, exist_ok=True)
    if "--sky-game" in argv:
        sky_game(os.path.join(RAW, "sky_alone.png"), os.path.join(RAW, "sky_island.png"), os.path.join(RAW, "sky_overview.png"))
    if "--road-top" in argv:
        road_top(RAW)
    if "--road-game" in argv:
        road_game(os.path.join(RAW, "road_layout.png"), os.path.join(RAW, "road_pieces.png"))
    if opt("--cells"):
        render_cells(os.path.abspath(opt("--cells")))
    if "--rocks-game" in argv:
        rocks_game(os.path.join(RAW, "rocks_game.png"))
    if "--platform-demo" in argv:
        platform_demo(os.path.join(RAW, "platform_close.png"), os.path.join(RAW, "platform_game.png"))

if __name__ == "__main__":
    main()
