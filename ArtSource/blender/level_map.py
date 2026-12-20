"""
Kernel Siege MAP ART (M4) - Level 1 "Power On" (Episode 1 "Boot Sequence").
One level definition used for every render, the occlusion check, the size report and the JSON export.
Read-only on every model it imports; writes only <temp>/ks_map_raw/l1_* and ArtSource/maps/.

    blender -b --factory-startup --python level_map.py -- [--json] [--game] [--top] [--hero] [--occlusion] [--sizes]
    python compose_map.py            (turns the raw renders into ArtSource/previews_map/_Level1_*.png)

Coordinates (also written into the JSON): x = Unity +X, z = Unity +Z, 1 tile = 1 unit. Tile (x, z) is centred on
world (x, 0, z); the island cells are x 0..15, z 0..9, so the island rectangle is x -0.5..15.5, z -0.5..9.5.
Rotations are Unity yaw degrees about +Y (Quaternion.Euler(0, yaw, 0)).
"""
import bpy, json, math, os, random, sys
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.dont_write_bytecode = True
import compare_map as cm                       # helpers (camera, mapping, background placement); its main() does not run
from mathutils import Vector, Matrix

PROJECT = cm.PROJECT
JSON_PATH = os.path.join(PROJECT, "ArtSource", "maps", "level1_power_on.json")
RAW = cm.RAW
argv = cm.argv
R = math.radians
W_PX, H_PX = 1920, 1080

# ------------------------------------------------------------------ the level
GRID_W, GRID_H = 16, 10
ISLAND = (-0.5, 15.5, -0.5, 9.5)                                   # x0, x1, z0, z1
ROAD = ([(1, z) for z in range(7, 0, -1)] + [(1, 0)] + [(x, 0) for x in range(2, 6)] + [(6, 0)] +
        [(6, z) for z in range(1, 9)] + [(6, 9)] + [(x, 9) for x in range(7, 11)] + [(11, 9)] +
        [(11, z) for z in range(8, 1, -1)] + [(11, 1), (12, 1)])
SPOTS = [  # spot, rock, (x, z), role
    (1, "Rock_Pillar",  (3.5, 6.2),  "near the gate: column 1 and the gate"),
    (2, "Rock_Cluster", (3.5, 1.95), "inside the first curve: columns 1 and 2 and the bottom turn (strong)"),
    (3, "Rock_Mesa",    (8.8, 6.0),  "inside the second curve: columns 2 and 3 and the top turn (strongest)"),
    (4, "Rock_Pillar",  (8.5, 2.2),  "between columns 2 and 3, low"),
    (5, "Rock_Pillar",  (13.6, 8.0), "right of column 3, top"),
    (6, "Rock_Pillar",  (13.6, 5.55), "right of column 3, middle"),
    (7, "Rock_Pillar",  (13.6, 3.2), "near the vault: the end of column 3 and the last turn"),
]
DECOR = [  # model, (x, z), yaw, scale
    ("Rock_Broken",  (3.5, 8.95), 20, 1.0),
    ("Rock_Pebbles", (3.5, 4.15), 0, 1.0),
    ("Rock_Pebbles", (8.6, 3.95), 140, 1.0),
    ("Rock_Broken",  (8.6, 0.35), 200, 1.0),
    ("Rock_Pebbles", (0.0, 3.0), 90, 0.9),
    ("Rock_Pebbles", (15.0, 0.4), 60, 0.9),
]
PREVIEW_TOWERS = {1: "Tower_Sentinel", 2: "Tower_Finisher", 3: "Tower_Carousel", 4: "Tower_Guardian", 5: "Tower_Sniper", 7: "Tower_Sentinel"}
PREVIEW_ENEMIES = [(1, "Enemy_Swarm", 3), (2, "Enemy_Scout", 6), (3, "Enemy_Carrier", 10), (4, "Enemy_Swarm", 13),
                   (5, "Enemy_Tank", 17), (6, "Enemy_Scout", 21), (7, "Enemy_Boss", 26), (8, "Enemy_Carrier", 31)]
ENEMY_COLORS = ["4F81BD", "9BBB59", "C0504D", "F79646", "8064A2", "4BACC6", "E6C229", "E377C2",
                "17BECF", "BCBD22", "A0705A", "2CA02C", "FF7F0E", "6B8EF0", "D62728"]       # KsColors.Enemy(id), id 1..
RING = {"Enemy_Tank": "FX_EnemyRing_Tank", "Enemy_Boss": "FX_EnemyRing_Boss"}
TILE_Y = cm.TILE_Y
REACH = 3.5                                     # indicator only: road tiles whose centre is within 3.5 units of a spot
PLAYBACK_FOCUS = (450 / W_PX, 310 / H_PX, 0.99, 1 - 108 / H_PX)   # KernelSiegeGame.SetFocus, View.Playback (x0, y0, x1, y1)

def road_data():
    L = len(ROAD) - 1
    dirs = [(ROAD[i + 1][0] - ROAD[i][0], ROAD[i + 1][1] - ROAD[i][1]) for i in range(L)] + [None]
    dirs[L] = dirs[L - 1]
    tiles = []
    for i, p in enumerate(ROAD):
        d_in = dirs[i - 1] if i else dirs[0]
        d_out = dirs[i]
        cross = d_in[1] * d_out[0] - d_in[0] * d_out[1]          # Unity Vector3.Cross(d_in, d_out).y
        piece = "PathTile_Straight" if cross == 0 else ("PathTile_Corner_R" if cross > 0 else "PathTile_Corner_L")
        tiles.append({"i": i, "x": p[0], "z": p[1], "dir_in": list(d_in), "dir_out": list(d_out), "piece": piece,
                      "yaw": round(cm.tile_yaw(d_in) % 360, 1)})
    gate = (ROAD[0][0] - dirs[0][0] * 1.15, ROAD[0][1] - dirs[0][1] * 1.15)
    vault = (ROAD[L][0] + dirs[L][0] * 1.55, ROAD[L][1] + dirs[L][1] * 1.55)
    gate_yaw = (math.degrees(math.atan2(dirs[0][0], dirs[0][1])) - 90) % 360
    return tiles, dirs, gate, gate_yaw, vault

def reach(spot_xz, tiles):
    return [t["i"] for t in tiles if math.hypot(t["x"] - spot_xz[0], t["z"] - spot_xz[1]) <= REACH]

def ground_cells():
    rng = random.Random(21)
    return [(rng.choice(("GroundTile_A", "GroundTile_A", "GroundTile_B", "GroundTile_C")), (0.5 + 2 * i, 0.5 + 2 * j), 90 * rng.randrange(4))
            for i in range(GRID_W // 2) for j in range(GRID_H // 2)]

def edge_pieces():
    out = []
    for i in range(GRID_W // 2):
        x = 0.5 + 2 * i
        out.append((("IslandEdge_Straight", "IslandEdge_Straight_B")[i % 2], (x, ISLAND[3]), 0))
        out.append((("IslandEdge_Straight_B", "IslandEdge_Straight")[i % 2], (x, ISLAND[2]), 180))
    for j in range(GRID_H // 2):
        z = 0.5 + 2 * j
        out.append((("IslandEdge_Straight", "IslandEdge_Straight_B")[j % 2], (ISLAND[1], z), 90))
        out.append((("IslandEdge_Straight_B", "IslandEdge_Straight")[j % 2], (ISLAND[0], z), 270))
    for (x, z), yaw in (((ISLAND[1], ISLAND[3]), 0), ((ISLAND[1], ISLAND[2]), 90), ((ISLAND[0], ISLAND[2]), 180), ((ISLAND[0], ISLAND[3]), 270)):
        out.append(("IslandEdge_Corner", (x, z), yaw))
    return out

# ------------------------------------------------------------------ spawning (import each model once per scene, then copy)
TEMPLATES, ROLE = {}, {}

def _templates_coll():
    sc = bpy.context.scene
    c = bpy.data.collections.get("_Templates")
    if c is None:
        c = bpy.data.collections.new("_Templates"); sc.collection.children.link(c)
        bpy.context.view_layer.layer_collection.children["_Templates"].exclude = True
    return c

def spawn(name, pos, yaw=0.0, scale=1.0, role="level"):
    """Place a model at a Unity position with a Unity yaw. Returns the new objects (role kept for ray casts)."""
    sc = bpy.context.scene
    if name not in TEMPLATES:
        before = set(bpy.data.objects)
        bpy.ops.import_scene.fbx(filepath=cm.find(name))
        new = [o for o in bpy.data.objects if o not in before]
        tc = _templates_coll()
        for o in new:
            for c in list(o.users_collection):
                c.objects.unlink(o)
            tc.objects.link(o)
        TEMPLATES[name] = new
    src = TEMPLATES[name]
    m = {}
    for o in src:
        n = o.copy()
        sc.collection.objects.link(n)
        m[o] = n
        ROLE[n.name] = role
    for o, n in m.items():
        if o.parent in m:
            n.parent = m[o.parent]
            n.matrix_parent_inverse = o.matrix_parent_inverse.copy()
    M = Matrix.Translation(cm.unity_to_blender(Vector(pos))) @ Matrix.Rotation(cm.unity_yaw_to_blender(yaw), 4, 'Z') @ Matrix.Scale(scale, 4)
    for o, n in m.items():
        if o.parent not in m:
            n.matrix_world = M @ o.matrix_world
    return list(m.values())

def tint_copy(objs, hexv):
    """Tint a neutral ring like Unity's MaterialPropertyBlock would - on a private material copy."""
    rgb = cm.srgb(hexv)
    for o in objs:
        if o.type == 'MESH':
            for i, mt in enumerate(o.data.materials):
                if mt is None:
                    continue
                o.data = o.data.copy()
                c = mt.copy()
                b = c.node_tree.nodes.get("Principled BSDF")
                b.inputs["Base Color"].default_value = (*rgb, 1); b.inputs["Emission Color"].default_value = (*rgb, 1)
                b.inputs["Emission Strength"].default_value = 2.0
                o.data.materials[i] = c

def anchor(objs, name):
    bpy.context.view_layer.update()
    o = next((o for o in objs if o.name.split(".")[0] == name), None)
    return o.matrix_world.translation.copy() if o else None

def blender_to_unity(v):
    return Vector((v.x, v.z, v.y))

def build_level(towers=None, enemies=True):
    """Everything on the island. towers: {spot: tower model}. Returns info for reports."""
    tiles, dirs, gate, gate_yaw, vault = road_data()
    info = {"platforms": {}, "tallest": (0.0, None)}
    for model, (x, z), yaw in ground_cells():
        spawn(model, (x, 0, z), yaw, role="ground")
    for model, (x, z), yaw in edge_pieces():
        spawn(model, (x, 0, z), yaw, role="ground")
    for t in tiles:
        spawn(t["piece"], (t["x"], TILE_Y, t["z"]), t["yaw"], role="road")
    spawn("SpawnPortal", (gate[0], 0, gate[1]), gate_yaw, role="occluder")
    spawn("DataVault", (vault[0], 0, vault[1]), 0, role="occluder")
    for spot, rock, (x, z), _ in SPOTS:
        r = spawn(rock, (x, 0, z), 0, role="occluder")
        a = anchor(r, "SlotAnchor")
        s = spawn("TowerSlot", blender_to_unity(a), 0, role="occluder")
        b = anchor(s, "BuildAnchor")
        top = cm.bounds(r + s)[1].z
        tw = (towers or {}).get(spot)
        if tw:
            near = min(tiles, key=lambda t: math.hypot(t["x"] - x, t["z"] - z))
            yaw = math.degrees(math.atan2(near["x"] - x, near["z"] - z))
            objs = spawn(tw, blender_to_unity(b), yaw, role="occluder")
            top = cm.bounds(objs)[1].z
        lo, hi = cm.bounds(r)
        info["platforms"][spot] = {"slot_anchor_y": round(a.z, 3), "build_anchor_y": round(b.z, 3), "top": round(top, 3),
                                   "rock_bounds": [round(lo.x, 2), round(hi.x, 2), round(lo.y, 2), round(hi.y, 2)]}
        if top > info["tallest"][0]:
            info["tallest"] = (top, "spot %d %s + %s" % (spot, rock, tw or "TowerSlot"))
    for model, (x, z), yaw, scl in DECOR:
        spawn(model, (x, 0, z), yaw, scl, role="occluder")
    if enemies:
        L = len(ROAD) - 1
        for eid, kind, tile in PREVIEW_ENEMIES:
            d = dirs[tile]
            side = (d[1], -d[0])                                   # Vector3.Cross(up, dir)
            lat, back = ((eid % 3) - 1) * 0.27, ((eid // 3) % 2) * 0.2
            px, pz = ROAD[tile][0] + side[0] * lat - d[0] * back, ROAD[tile][1] + side[1] * lat - d[1] * back
            yaw = math.degrees(math.atan2(d[0], d[1]))
            tint_copy(spawn(RING.get(kind, "FX_EnemyRing"), (px, TILE_Y, pz), yaw, role="enemy"), ENEMY_COLORS[(eid - 1) % 15])
            spawn(kind, (px, TILE_Y, pz), yaw, role="enemy")
    bpy.context.view_layer.update()
    return info

def place_background(items, group=None):
    for name, pos, yaw, scale, g in items:
        if group is None or g == group:
            spawn(name, pos, yaw, scale, role="background")

# ------------------------------------------------------------------ camera framing (KernelSiegeBoard.Frame)
def frame(tallest, focus=PLAYBACK_FOCUS, aspect=W_PX / H_PX, y_min=-1.0):
    """Bounds = island rectangle x y_min..tallest (real heights: the tallest tower on a rock); then exactly
    KernelSiegeBoard.Frame: fit into the Focus region, 1.06 margin, centre shifted for the Focus offset."""
    x0, x1, z0, z1 = ISLAND
    lo, hi = Vector((x0, y_min, z0)), Vector((x1, tallest, z1))
    corners = [Vector((lo.x if i & 1 == 0 else hi.x, lo.y if i & 2 == 0 else hi.y, lo.z if i & 4 == 0 else hi.z)) for i in range(8)]
    X = [c.dot(cm.CAM_R) for c in corners]; Y = [c.dot(cm.CAM_U) for c in corners]
    fw, fh = focus[2] - focus[0], focus[3] - focus[1]
    fcx, fcy = (focus[0] + focus[2]) / 2, (focus[1] + focus[3]) / 2
    size = max((max(Y) - min(Y)) / (2 * fh), (max(X) - min(X)) / (2 * fw * aspect)) * 1.06
    ox, oy = (fcx - 0.5) * 2 * size * aspect, (fcy - 0.5) * 2 * size
    bc = (lo + hi) / 2
    centre = cm.CAM_R * ((min(X) + max(X)) / 2 - ox) + cm.CAM_U * ((min(Y) + max(Y)) / 2 - oy) + cm.CAM_F * bc.dot(cm.CAM_F)
    return size, centre, (lo, hi)

def to_pixel(p, centre, size):
    upx = H_PX / (2 * size)
    sx, sy = cm.to_screen(p, centre)
    return W_PX / 2 + sx * upx, H_PX / 2 - sy * upx

# ------------------------------------------------------------------ modes
TOWER_H = {"Tower_Sentinel": 1.71, "Tower_Sniper": 1.74, "Tower_Finisher": 1.42, "Tower_Guardian": 1.81, "Tower_Carousel": 1.72}
SLOT_H = 0.255                                                   # TowerSlot BuildAnchor above the slot origin
ROCK_TOP = {"Rock_Pillar": 0.562, "Rock_Cluster": 0.712, "Rock_Mesa": 0.512}

def worst_tallest():
    """Tallest possible point on this level: the highest platform used + the slot + the tallest tower
    (measured model heights; Guardian's crown is the tallest, 1.81 - the M1 note only compared 3 pairs)."""
    rock = max((s[1] for s in SPOTS), key=lambda r: ROCK_TOP[r])
    tower = max(TOWER_H, key=TOWER_H.get)
    return round(ROCK_TOP[rock] + SLOT_H + TOWER_H[tower], 3), "%s + TowerSlot + %s" % (rock, tower)

def level_camera(info):
    return frame(max(info["tallest"][0], 0.0))

def do_game():
    sc, cam = cm.reset(game=True)
    info = build_level(PREVIEW_TOWERS)
    size, centre, _ = level_camera(info)
    items = cm.background_layout(ISLAND, tuple(centre), size, seed=11)
    place_background(items, "near")
    sc.render.film_transparent = True
    cm.game_camera(cam, tuple(centre), size)
    cm.render(os.path.join(RAW, "l1_game_near.png"), W_PX, H_PX)
    sc, cam = cm.reset(game=True)
    TEMPLATES.clear()
    place_background(items, "far")
    cm.game_camera(cam, tuple(centre), size)
    cm.sky_backdrop(tuple(centre), size)
    cm.render(os.path.join(RAW, "l1_game_far.png"), W_PX, H_PX)
    print("[L1] game camera: ortho size %.2f (today's board %.2f), tallest %.3f (%s)" % (size, cm.game_ortho_size(), *info["tallest"]))

def do_top():
    sc, cam = cm.reset(game=True)
    sc.render.film_transparent = True
    build_level(PREVIEW_TOWERS)
    cam.data.ortho_scale = 19.0                                  # x -2..17 -> 1900 px = 100 px per unit
    cam.matrix_world = Matrix.Translation((7.5, 4.5, 40.0))      # Blender top view: right = Unity +X, up = Unity +Z
    cm.render(os.path.join(RAW, "l1_top.png"), 1900, 1300)       # z -2..11

def do_hero():
    sc, cam = cm.reset(game=True)
    sc.render.film_transparent = True
    info = build_level(PREVIEW_TOWERS)
    size, centre, _ = level_camera(info)
    place_background(cm.background_layout(ISLAND, tuple(centre), size, seed=11))
    cam.data.type = 'PERSP'; cam.data.lens = 30; cam.data.clip_end = 400
    eye, look = cm.unity_to_blender(Vector((-4.6, 3.3, -3.6))), cm.unity_to_blender(Vector((2.6, 0.5, 4.2)))
    cam.matrix_world = Matrix.Translation(eye) @ (look - eye).to_track_quat('-Z', 'Y').to_matrix().to_4x4()
    cm.render(os.path.join(RAW, "l1_hero.png"), W_PX, H_PX)

def occlusion(towers, label):
    """Ray-cast from points on every road tile towards the game camera. A sample is hidden if the ray hits a
    rock, slot, tower, decoration, gate or vault first (enemies, ground, road and background are ignored)."""
    sc, cam = cm.reset(game=True)
    TEMPLATES.clear(); ROLE.clear()
    info = build_level(towers, enemies=False)
    size, centre, _ = level_camera(info)
    dg = bpy.context.evaluated_depsgraph_get()
    up = -cm.unity_to_blender(cm.CAM_F)
    tiles, dirs, *_ = road_data()
    res = []
    for t in tiles:
        d = dirs[t["i"]]; side = (d[1], -d[0])
        pts, lanes = [], []
        for a in range(7):
            for b in range(7):
                pts.append((t["x"] - 0.42 + a * 0.14, t["z"] - 0.42 + b * 0.14))
        for lat in (-0.27, 0.0, 0.27):
            for k in (-0.35, -0.175, 0.0, 0.175, 0.35):
                lanes.append((t["x"] + side[0] * lat + d[0] * k, t["z"] + side[1] * lat + d[1] * k))
        def hidden(xz):
            o = cm.unity_to_blender(Vector((xz[0], TILE_Y + 0.03, xz[1])))
            hit, loc, nrm, idx, obj, mtx = sc.ray_cast(dg, o, up)
            while hit and ROLE.get(obj.name) in ("road", "ground", "enemy", "background", None):
                o = loc + up * 0.002
                hit, loc, nrm, idx, obj, mtx = sc.ray_cast(dg, o, up)
            return (obj.name.split(".")[0] if hit else None)
        hs = [hidden(p) for p in pts]; hl = [hidden(p) for p in lanes]
        by = sorted({h for h in hs + hl if h})
        res.append({"i": t["i"], "x": t["x"], "z": t["z"], "hidden_pct": round(100 * sum(1 for h in hs if h) / len(hs), 1),
                    "lane_hidden": sum(1 for h in hl if h), "by": by,
                    "samples": [[*to_pixel(Vector((p[0], TILE_Y, p[1])), centre, size), bool(h)] for p, h in zip(pts, hs)]})
    worst = max(res, key=lambda r: r["hidden_pct"])
    print("[L1] occlusion %s: worst tile #%d (%d,%d) %.1f%% hidden by %s, lane samples hidden: %d, tiles with any hidden sample: %d" % (
        label, worst["i"], worst["x"], worst["z"], worst["hidden_pct"], worst["by"], sum(r["lane_hidden"] for r in res),
        sum(1 for r in res if r["hidden_pct"] > 0)))
    return {"label": label, "ortho_size": size, "tallest": info["tallest"], "tiles": res}

def do_occlusion():
    out = {"preview": occlusion(PREVIEW_TOWERS, "preview towers"),
           "worst": occlusion({s[0]: "Tower_Guardian" for s in SPOTS}, "Tower_Guardian (tallest) on all 7 platforms")}
    with open(os.path.join(RAW, "l1_occlusion.json"), "w") as fh:
        json.dump(out, fh)

def do_sizes():
    sc, cam = cm.reset(game=True)
    info = build_level(PREVIEW_TOWERS, enemies=False)
    size, centre, _ = level_camera(info)
    full = frame(info["tallest"][0], focus=(0.05, 0.05, 0.95, 0.95))[0]
    rep = {"ortho_size": round(size, 3), "today_ortho_size": round(cm.game_ortho_size(), 3), "ratio": round(size / cm.game_ortho_size(), 3),
           "ortho_size_full_screen_focus": round(full, 3), "tallest": info["tallest"], "worst_case_tallest": worst_tallest()}
    for kind in ("Enemy_Scout", "Enemy_Swarm"):
        for yaw, lab in ((0, "walking +Z (up-right on screen)"), (180, "walking -Z (down-left)"), (90, "walking +X (down-right)")):
            objs = spawn(kind, (40, 0, 40), yaw)
            lo, hi = cm.bounds(objs)
            cs = [blender_to_unity(Vector((x, y, z))) for x in (lo.x, hi.x) for y in (lo.y, hi.y) for z in (lo.z, hi.z)]
            sx = [c.dot(cm.CAM_R) for c in cs]
            w_now = (max(sx) - min(sx)) * H_PX / (2 * size)
            rep.setdefault(kind, {})[lab] = {"px_level1": round(w_now, 1), "px_today": round(w_now * size / cm.game_ortho_size(), 1)}
            for o in objs:
                bpy.data.objects.remove(o)
        rep[kind]["body_width_units"] = {"Enemy_Scout": 0.58, "Enemy_Swarm": 0.50}[kind]
        rep[kind]["body_width_px_level1"] = round(rep[kind]["body_width_units"] * H_PX / (2 * size), 1)
    with open(os.path.join(RAW, "l1_sizes.json"), "w") as fh:
        json.dump(rep, fh, indent=1)
    print("[L1] sizes", json.dumps(rep))

def do_json():
    sc, cam = cm.reset(game=True)
    info = build_level(PREVIEW_TOWERS, enemies=False)
    size, centre, (blo, bhi) = level_camera(info)
    tiles, dirs, gate, gate_yaw, vault = road_data()
    # rock clearance to the road (>= 0.1 wanted)
    clear = {}
    for spot, rock, (x, z), _ in SPOTS:
        bx0, bx1, bz0, bz1 = info["platforms"][spot]["rock_bounds"]
        dmin = min(max(bx0 - (t["x"] + 0.5), (t["x"] - 0.5) - bx1, bz0 - (t["z"] + 0.5), (t["z"] - 0.5) - bz1) for t in tiles)
        clear[spot] = round(dmin, 3)
    items = cm.background_layout(ISLAND, tuple(centre), size, seed=11)
    r3 = lambda v: [round(c, 3) for c in v]
    data = {
        "format": "kernel-siege-level/1",
        "level": {"episode": 1, "episode_name": "Boot Sequence", "level": 1, "name": "Power On", "id": "level1_power_on"},
        "coordinates": {
            "x": "Unity +X", "z": "Unity +Z", "tile_size": 1.0,
            "tile_centre": "tile (x, z) is centred on world (x, 0, z)",
            "rotation": "yaw = Unity degrees about +Y, Quaternion.Euler(0, yaw, 0)",
            "models": "names are files in ArtSource/exports_map/<Road|Ground|Rocks|Background>/ or exports_v2/World/"},
        "grid": {"width": GRID_W, "height": GRID_H, "cells_x": [0, GRID_W - 1], "cells_z": [0, GRID_H - 1],
                 "island_rect": {"x_min": ISLAND[0], "x_max": ISLAND[1], "z_min": ISLAND[2], "z_max": ISLAND[3]}},
        "road": {
            "length": len(tiles), "tile_y": TILE_Y,
            "placement_rule": "yaw = LookRotation(dir_in) * Euler(0, 90, 0); dir_in = direction travelled INTO the tile "
                              "(first tile: its own direction). Piece: Cross(dir_in, dir_out).y == 0 Straight, < 0 Corner_L, > 0 Corner_R. "
                              "Note: today's board turns tiles with dirs[i] (the direction OUT of the tile) - same for straights, "
                              "corners need dir_in.",
            "enemy_lanes": "KernelSiegeBoard.EnemyPosition: side offset ((id % 3) - 1) * 0.27, back offset ((id / 3) % 2) * 0.2",
            "waypoints": tiles},
        "gate": {"model": "SpawnPortal", "position": r3((gate[0], 0, gate[1])), "yaw": round(gate_yaw, 1),
                 "rule": "first waypoint - dir * 1.15, LookRotation(dir) * Euler(0, -90, 0) (as KernelSiegeBoard)"},
        "vault": {"model": "DataVault", "position": r3((vault[0], 0, vault[1])), "yaw": 0,
                  "rule": "last waypoint + dir * 1.55, no rotation (as KernelSiegeBoard)"},
        "platforms": [{"spot": spot, "rock": rock, "position": r3((x, 0, z)), "yaw": 0,
                       "slot_anchor_y": info["platforms"][spot]["slot_anchor_y"], "build_anchor_y": info["platforms"][spot]["build_anchor_y"],
                       "slot": "TowerSlot origin on the rock's SlotAnchor; tower origin on the slot's BuildAnchor",
                       "role": role, "reach_tiles_within_3_5": reach((x, z), tiles), "road_clearance": clear[spot]}
                      for spot, rock, (x, z), role in SPOTS],
        "decorations": [{"model": m, "position": r3((x, 0, z)), "yaw": yaw, "scale": s} for m, (x, z), yaw, s in DECOR],
        "ground": [{"model": m, "position": r3((x, 0, z)), "yaw": yaw} for m, (x, z), yaw in ground_cells()],
        "island_edges": [{"model": m, "position": r3((x, 0, z)), "yaw": yaw} for m, (x, z), yaw in edge_pieces()],
        "camera": {"rotation": [48, -32, 0], "orthographic": True, "orthographic_size": round(size, 3),
                   "look_at": r3(centre), "position": r3(centre - cm.CAM_F * 60),
                   "framing": "KernelSiegeBoard.Frame with the Playback focus; bounds = island rect, y -1.0 .. tallest point",
                   "bounds_min": r3(blo), "bounds_max": r3(bhi), "today_board_orthographic_size": round(cm.game_ortho_size(), 3)},
        "background": {
            "sky_texture": "Background/Sky_DataNight.png", "fog_overlay": "Background/Fog_Vignette_Playback.png",
            "fog_note": "Fog_Vignette.png is centred on the screen; _Playback is centred on the Playback focus where the island sits",
            "layer_order": "sky + group 'far' -> fog overlay -> island, board and group 'near'",
            "drift": {"direction": [1, 0, 0], "suggested_speed": 0.08, "note": "clouds/particles drift slowly; wrap at the frame + 3 units"},
            "placed_for": {"look_at": r3(centre), "orthographic_size": round(size, 3)},
            "items": [{"model": n, "position": r3(p), "yaw": round(y, 1), "scale": round(s, 3), "group": g} for n, p, y, s, g in items]},
        "preview_only": {
            "note": "towers and enemies used for the renders only - the player builds towers, the waves come from the game",
            "towers": [{"spot": k, "model": v} for k, v in PREVIEW_TOWERS.items()],
            "enemies": [{"id": i, "model": k, "tile": t, "ring_color": "#" + ENEMY_COLORS[(i - 1) % 15]} for i, k, t in PREVIEW_ENEMIES]},
        "checks": {"tallest_point": round(info["tallest"][0], 3), "tallest_where": info["tallest"][1],
                   "worst_case_tallest": worst_tallest()[0], "worst_case_where": worst_tallest()[1],
                   "road_clearance_min": min(clear.values())},
    }
    os.makedirs(os.path.dirname(JSON_PATH), exist_ok=True)
    with open(JSON_PATH, "w", encoding="utf-8") as fh:
        json.dump(data, fh, indent=1)
    print("[L1] wrote", JSON_PATH, "road", len(tiles), "tiles; rock clearance", clear, "; background items", len(items))

def main():
    os.makedirs(RAW, exist_ok=True)
    for flag, fn in (("--json", do_json), ("--sizes", do_sizes), ("--game", do_game), ("--top", do_top), ("--hero", do_hero), ("--occlusion", do_occlusion)):
        if flag in argv:
            TEMPLATES.clear(); ROLE.clear()
            fn()

if __name__ == "__main__":
    main()
