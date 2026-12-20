"""
Kernel Siege MAP ART (M5) - Level 1 "Power On" v2: a bigger 20 x 12 island with the wide M5 platforms (large
hex pads, tinted 'PadGlow'), a closer game camera (drag-to-pan feel) plus a full-map overview.
Reuses level_map.py (M4, not modified) by setting its level constants and build function, so the framing,
spawning and occlusion ray-cast code are exactly the M4 ones. Writes <temp>/ks_map_raw/l2_* and
ArtSource/maps/level1_power_on_v2.json (the M4 file level1_power_on.json is kept).

    blender -b --factory-startup --python level_map_v2.py -- [--pads] [--json] [--sizes] [--close] [--overview] [--top] [--occlusion]
"""
import bpy, json, math, os, sys
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.dont_write_bytecode = True
import level_map as lm
cm = lm.cm
from mathutils import Vector, Matrix

JSON_PATH = os.path.join(lm.PROJECT, "ArtSource", "maps", "level1_power_on_v2.json")
RAW, W_PX, H_PX = lm.RAW, lm.W_PX, lm.H_PX
TILE_Y = lm.TILE_Y

# ------------------------------------------------------------------ the v2 level (20 x 12)
lm.GRID_W, lm.GRID_H = 20, 12
lm.ISLAND = (-0.5, 19.5, -0.5, 11.5)
lm.ROAD = ([(1, z) for z in range(10, 0, -1)] + [(1, 0)] + [(x, 0) for x in range(2, 7)] + [(7, 0)] +
           [(7, z) for z in range(1, 11)] + [(7, 11)] + [(x, 11) for x in range(8, 13)] + [(13, 11)] +
           [(13, z) for z in range(10, 1, -1)] + [(13, 1), (14, 1), (15, 1)])
lm.SPOTS = [
    (1, "Platform_Pillar",  (4.0, 9.2),  "near the gate: column 1 and the gate"),
    (2, "Platform_Cluster", (4.0, 2.4),  "inside the first curve: columns 1 and 2 and the bottom turn (strong)"),
    (3, "Platform_Pillar",  (4.0, 5.8),  "between columns 1 and 2, middle"),
    (4, "Platform_Mesa",    (10.0, 7.8), "inside the second curve: columns 2 and 3 and the top turn (strongest)"),
    (5, "Platform_Pillar",  (10.0, 3.0), "between columns 2 and 3, low"),
    (6, "Platform_Pillar",  (16.5, 9.0), "right of column 3, top"),
    (7, "Platform_Cluster", (16.5, 4.4), "near the vault: the end of column 3 and the last run (strong)"),
]
lm.DECOR = [
    ("Rock_Pebbles", (10.0, 5.4), 0, 1.0),
    ("Rock_Broken",  (10.2, 0.3), 200, 1.0),
    ("Rock_Broken",  (18.9, 0.9), 30, 1.0),
    ("Rock_Pebbles", (16.5, 6.7), 60, 1.0),
    ("Rock_Pebbles", (0.0, 5.5), 90, 0.9),
    ("Rock_Pebbles", (19.0, 11.0), 30, 0.8),
    ("Rock_Broken",  (4.0, 11.1), 20, 0.9),
]
lm.PREVIEW_TOWERS = {1: "Tower_Sentinel", 2: "Tower_Finisher", 3: "Tower_Guardian", 4: "Tower_Carousel", 5: "Tower_Sniper", 7: "Tower_Sentinel"}
lm.PREVIEW_ENEMIES = [(1, "Enemy_Swarm", 3), (2, "Enemy_Scout", 7), (3, "Enemy_Carrier", 12), (4, "Enemy_Swarm", 16),
                      (5, "Enemy_Tank", 21), (6, "Enemy_Scout", 26), (7, "Enemy_Boss", 31), (8, "Enemy_Carrier", 38)]
lm.ROCK_TOP.update({"Platform_Pillar": 0.56, "Platform_Cluster": 0.78, "Platform_Mesa": 0.51})
lm.SLOT_H = 0.0                                                     # towers stand on the pad (no TowerSlot)

# tower glow colours (exports_v2 palette, linear) - what Unity would tint PadGlow with
TOWER_RGB = {"Tower_Sentinel": (0.00, 0.06, 1.00), "Tower_Sniper": (0.00, 1.00, 0.04), "Tower_Finisher": (1.00, 0.05, 0.00),
             "Tower_Guardian": (1.00, 0.50, 0.00), "Tower_Carousel": (1.00, 0.92, 0.78)}
PAD_TINT_STRENGTH = 1.6
CLOSE_COVERAGE = 0.65                                               # share of the island inside the Focus area

def tint_pad(objs, tower):
    """Unity: MaterialPropertyBlock on PadGlow, _BaseColor = tower colour x 0.5, _EmissionColor = tower colour x 1.6."""
    for o in objs:
        if o.type == 'MESH' and o.name.split(".")[0] == "PadGlow":
            o.data = o.data.copy()
            m = o.data.materials[0].copy()
            b = m.node_tree.nodes.get("Principled BSDF")
            rgb = TOWER_RGB[tower]
            b.inputs["Base Color"].default_value = (*(c * 0.5 for c in rgb), 1)
            b.inputs["Emission Color"].default_value = (*rgb, 1)
            b.inputs["Emission Strength"].default_value = PAD_TINT_STRENGTH
            o.data.materials[0] = m

def platform(rock, pos, tower=None, yaw_to=None, role="occluder"):
    r = lm.spawn(rock, pos, 0, role=role)
    b = lm.anchor(r, "BuildAnchor")
    objs = list(r)
    if tower:
        yaw = math.degrees(math.atan2(yaw_to[0] - pos[0], yaw_to[1] - pos[2])) if yaw_to else 150.0
        objs += lm.spawn(tower, lm.blender_to_unity(b), yaw, role=role)
        tint_pad(r, tower)
    return r, b, objs

def build_level_v2(towers=None, enemies=True):
    tiles, dirs, gate, gate_yaw, vault = lm.road_data()
    info = {"platforms": {}, "tallest": (0.0, None)}
    for model, (x, z), yaw in lm.ground_cells():
        lm.spawn(model, (x, 0, z), yaw, role="ground")
    for model, (x, z), yaw in lm.edge_pieces():
        lm.spawn(model, (x, 0, z), yaw, role="ground")
    for t in tiles:
        lm.spawn(t["piece"], (t["x"], TILE_Y, t["z"]), t["yaw"], role="road")
    lm.spawn("SpawnPortal", (gate[0], 0, gate[1]), gate_yaw, role="occluder")
    lm.spawn("DataVault", (vault[0], 0, vault[1]), 0, role="occluder")
    for spot, rock, (x, z), _ in lm.SPOTS:
        tw = (towers or {}).get(spot)
        near = min(tiles, key=lambda t: math.hypot(t["x"] - x, t["z"] - z))
        r, b, objs = platform(rock, (x, 0, z), tw, (near["x"], near["z"]))
        top = cm.bounds(objs)[1].z
        lo, hi = cm.bounds(r)
        info["platforms"][spot] = {"build_anchor_y": round(b.z, 3), "top": round(top, 3),
                                   "rock_bounds": [round(lo.x, 2), round(hi.x, 2), round(lo.y, 2), round(hi.y, 2)]}
        if top > info["tallest"][0]:
            info["tallest"] = (top, "spot %d %s + %s" % (spot, rock, tw or "empty pad"))
    for model, (x, z), yaw, scl in lm.DECOR:
        lm.spawn(model, (x, 0, z), yaw, scl, role="occluder")
    if enemies:
        for eid, kind, tile in lm.PREVIEW_ENEMIES:
            d = dirs[tile]
            side = (d[1], -d[0])
            lat, back = ((eid % 3) - 1) * 0.27, ((eid // 3) % 2) * 0.2
            px, pz = lm.ROAD[tile][0] + side[0] * lat - d[0] * back, lm.ROAD[tile][1] + side[1] * lat - d[1] * back
            yaw = math.degrees(math.atan2(d[0], d[1]))
            lm.tint_copy(lm.spawn(lm.RING.get(kind, "FX_EnemyRing"), (px, TILE_Y, pz), yaw, role="enemy"), lm.ENEMY_COLORS[(eid - 1) % 15])
            lm.spawn(kind, (px, TILE_Y, pz), yaw, role="enemy")
    bpy.context.view_layer.update()
    return info

lm.build_level = build_level_v2                                     # lm.occlusion / lm.level_camera now use the v2 level

def worst_tallest_v2():
    rock = max((s[1] for s in lm.SPOTS), key=lambda r: lm.ROCK_TOP[r])
    tower = max(lm.TOWER_H, key=lm.TOWER_H.get)
    return round(lm.ROCK_TOP[rock] + lm.TOWER_H[tower], 3), "%s pad + %s" % (rock, tower)

lm.worst_tallest = worst_tallest_v2

# ------------------------------------------------------------------ cameras
def island_samples(step=0.25):
    x0, x1, z0, z1 = lm.ISLAND
    nx, nz = int((x1 - x0) / step), int((z1 - z0) / step)
    return [Vector((x0 + (i + 0.5) * step, 0.0, z0 + (j + 0.5) * step)) for i in range(nx) for j in range(nz)]

def close_camera(target=CLOSE_COVERAGE, focus=lm.PLAYBACK_FOCUS, aspect=W_PX / H_PX):
    """Closer camera: island centre on the Focus centre, ortho size chosen so that `target` of the island's
    surface lies inside the Focus rectangle (the rest is reached by panning)."""
    x0, x1, z0, z1 = lm.ISLAND
    mid = Vector(((x0 + x1) / 2, 0.0, (z0 + z1) / 2))
    fcx, fcy = (focus[0] + focus[2]) / 2, (focus[1] + focus[3]) / 2
    pts = island_samples()
    def setup(size):
        ox, oy = (fcx - 0.5) * 2 * size * aspect, (fcy - 0.5) * 2 * size
        return mid - cm.CAM_R * ox - cm.CAM_U * oy
    def cover(size):
        c = setup(size)
        inside = 0
        for p in pts:
            px, py = lm.to_pixel(p, c, size)
            u, v = px / W_PX, 1 - py / H_PX
            inside += focus[0] <= u <= focus[2] and focus[1] <= v <= focus[3]
        return inside / len(pts)
    lo, hi = 3.0, 30.0
    for _ in range(30):
        m = (lo + hi) / 2
        if cover(m) < target: lo = m
        else: hi = m
    size = hi
    return size, setup(size), cover(size)

def background_items(info):
    size, centre, _ = lm.level_camera(info)                          # placed for the overview: covers any pan inside the island
    return cm.background_layout(lm.ISLAND, tuple(centre), size * 1.08, seed=17), size, centre

def render_level(cam_size, cam_centre, items, name):
    sc, cam = cm.reset(game=True)
    lm.TEMPLATES.clear(); lm.ROLE.clear()
    sc.render.film_transparent = True
    build_level_v2(lm.PREVIEW_TOWERS)
    lm.place_background(items, "near")
    cm.game_camera(cam, tuple(cam_centre), cam_size)
    cm.render(os.path.join(RAW, name + "_near.png"), W_PX, H_PX)
    sc, cam = cm.reset(game=True)
    lm.TEMPLATES.clear(); lm.ROLE.clear()
    lm.place_background(items, "far")
    cm.game_camera(cam, tuple(cam_centre), cam_size)
    cm.sky_backdrop(tuple(cam_centre), cam_size)
    cm.render(os.path.join(RAW, name + "_far.png"), W_PX, H_PX)

def level_info():
    sc, cam = cm.reset(game=True)
    lm.TEMPLATES.clear(); lm.ROLE.clear()
    return build_level_v2(lm.PREVIEW_TOWERS, enemies=False)

# ------------------------------------------------------------------ modes
def do_pads():
    """The 5 tower colours on their pads + one empty pad: game-camera row (close zoom) and a 3/4 close-up."""
    row = [("Platform_Pillar", "Tower_Sentinel"), ("Platform_Cluster", "Tower_Sniper"), ("Platform_Mesa", "Tower_Finisher"),
           ("Platform_Pillar", "Tower_Guardian"), ("Platform_Cluster", "Tower_Carousel"), ("Platform_Mesa", None)]
    size_close = close_camera()[0]
    for mode in ("game", "close"):
        sc, cam = cm.reset(game=True)
        lm.TEMPLATES.clear(); lm.ROLE.clear()
        sc.render.film_transparent = True
        for gx in range(-2, 22, 2):
            for gz in (-1, 1):
                lm.spawn(("GroundTile_A", "GroundTile_B", "GroundTile_C")[(gx // 2 + gz) % 3], (gx, 0, gz), 90 * ((gx + gz) % 4))
        for i, (rock, tower) in enumerate(row):
            platform(rock, (i * 3.6, 0, 0), tower, (i * 3.6 - 2.0, -2.0))
        if mode == "game":
            cm.game_camera(cam, (9.0, 0.5, 0.0), size_close)
            cm.render(os.path.join(RAW, "l2_pads_game.png"), W_PX, H_PX)
        else:
            cam.data.type = 'PERSP'; cam.data.lens = 40
            eye, look = cm.unity_to_blender(Vector((4.0, 5.2, -9.5))), cm.unity_to_blender(Vector((9.0, 0.6, 0.4)))
            cam.matrix_world = Matrix.Translation(eye) @ (look - eye).to_track_quat('-Z', 'Y').to_matrix().to_4x4()
            cm.render(os.path.join(RAW, "l2_pads_close.png"), W_PX, H_PX)
    print("[L2] pads rendered")

def do_close():
    info = level_info()
    items, _, _ = background_items(info)
    size, centre, cov = close_camera()
    render_level(size, centre, items, "l2_close")
    print("[L2] close camera: ortho size %.2f, %.0f%% of the island inside the Playback focus" % (size, cov * 100))

def do_overview():
    info = level_info()
    items, size, centre = background_items(info)
    render_level(size, centre, items, "l2_overview")
    print("[L2] overview: ortho size %.2f" % size)

def do_top():
    sc, cam = cm.reset(game=True)
    lm.TEMPLATES.clear(); lm.ROLE.clear()
    sc.render.film_transparent = True
    build_level_v2(lm.PREVIEW_TOWERS)
    cam.data.ortho_scale = 23.0                                      # x -2..21 -> 2300 px = 100 px per unit
    cam.matrix_world = Matrix.Translation((9.5, 5.5, 40.0))          # z -2..13 -> 1500 px
    cm.render(os.path.join(RAW, "l2_top.png"), 2300, 1500)

def do_occlusion():
    out = {"preview": lm.occlusion(lm.PREVIEW_TOWERS, "preview towers"),
           "worst": lm.occlusion({s[0]: "Tower_Guardian" for s in lm.SPOTS}, "Tower_Guardian (tallest) on all 7 platforms")}
    with open(os.path.join(RAW, "l2_occlusion.json"), "w") as fh:
        json.dump(out, fh)

def enemy_px(kind, size):
    sc = bpy.context.scene
    res = {}
    for yaw, lab in ((0, "walking +Z"), (90, "walking +X")):
        objs = lm.spawn(kind, (60, 0, 60), yaw)
        lo, hi = cm.bounds(objs)
        cs = [lm.blender_to_unity(Vector((x, y, z))) for x in (lo.x, hi.x) for y in (lo.y, hi.y) for z in (lo.z, hi.z)]
        sx = [c.dot(cm.CAM_R) for c in cs]
        res[lab] = round((max(sx) - min(sx)) * H_PX / (2 * size), 1)
        for o in objs:
            bpy.data.objects.remove(o)
    return res

def do_sizes():
    info = level_info()
    size_close, _, cov = close_camera()
    size_over = lm.level_camera(info)[0]
    rep = {"close_ortho_size": round(size_close, 3), "close_coverage": round(cov, 3), "overview_ortho_size": round(size_over, 3),
           "m4_ortho_size": 12.993, "today_ortho_size": round(cm.game_ortho_size(), 3), "tallest": info["tallest"],
           "worst_case_tallest": lm.worst_tallest()}
    for kind, w in (("Enemy_Scout", 0.58), ("Enemy_Swarm", 0.50)):
        rep[kind] = {"close_on_screen_px": enemy_px(kind, size_close), "overview_on_screen_px": enemy_px(kind, size_over),
                     "body_width_px_close": round(w * H_PX / (2 * size_close), 1)}
    with open(os.path.join(RAW, "l2_sizes.json"), "w") as fh:
        json.dump(rep, fh, indent=1)
    print("[L2] sizes", json.dumps(rep))

def do_json():
    info = level_info()
    size_over, centre_over, (blo, bhi) = lm.level_camera(info)
    size_close, centre_close, cov = close_camera()
    tiles, dirs, gate, gate_yaw, vault = lm.road_data()
    clear = {}
    for spot, rock, (x, z), _ in lm.SPOTS:
        bx0, bx1, bz0, bz1 = info["platforms"][spot]["rock_bounds"]
        clear[spot] = round(min(max(bx0 - (t["x"] + 0.5), (t["x"] - 0.5) - bx1, bz0 - (t["z"] + 0.5), (t["z"] - 0.5) - bz1) for t in tiles), 3)
    items = background_items(info)[0]
    r3 = lambda v: [round(c, 3) for c in v]
    x0, x1, z0, z1 = lm.ISLAND
    data = {
        "format": "kernel-siege-level/2",
        "level": {"episode": 1, "episode_name": "Boot Sequence", "level": 1, "name": "Power On", "id": "level1_power_on", "variant": "v2 (M5)"},
        "coordinates": {"x": "Unity +X", "z": "Unity +Z", "tile_size": 1.0, "tile_centre": "tile (x, z) is centred on world (x, 0, z)",
                        "rotation": "yaw = Unity degrees about +Y, Quaternion.Euler(0, yaw, 0)",
                        "models": "names are files in ArtSource/exports_map/<Road|Ground|Rocks|Background>/ or exports_v2/World/"},
        "grid": {"width": lm.GRID_W, "height": lm.GRID_H, "cells_x": [0, lm.GRID_W - 1], "cells_z": [0, lm.GRID_H - 1],
                 "island_rect": {"x_min": x0, "x_max": x1, "z_min": z0, "z_max": z1}},
        "road": {"length": len(tiles), "tile_y": TILE_Y,
                 "placement_rule": "yaw = LookRotation(dir_in) * Euler(0, 90, 0); dir_in = direction travelled INTO the tile "
                                   "(first tile: its own direction). Piece: Cross(dir_in, dir_out).y == 0 Straight, < 0 Corner_L, > 0 Corner_R.",
                 "enemy_lanes": "KernelSiegeBoard.EnemyPosition: side offset ((id % 3) - 1) * 0.27, back offset ((id / 3) % 2) * 0.2",
                 "waypoints": tiles},
        "gate": {"model": "SpawnPortal", "position": r3((gate[0], 0, gate[1])), "yaw": round(gate_yaw, 1),
                 "rule": "first waypoint - dir * 1.15, LookRotation(dir) * Euler(0, -90, 0)"},
        "vault": {"model": "DataVault", "position": r3((vault[0], 0, vault[1])), "yaw": 0, "rule": "last waypoint + dir * 1.55"},
        "platforms": [{"spot": spot, "rock": rock, "position": r3((x, 0, z)), "yaw": 0,
                       "build_anchor_y": info["platforms"][spot]["build_anchor_y"],
                       "tower": "tower origin on the platform's BuildAnchor (no TowerSlot); tint the child 'PadGlow' with the tower colour",
                       "role": role, "reach_tiles_within_3_5": lm.reach((x, z), tiles), "road_clearance": clear[spot]}
                      for spot, rock, (x, z), role in lm.SPOTS],
        "pad_tint": {"child": "PadGlow", "material": "KS_Glow_Pad", "empty": "leave the neutral material (dim white)",
                     "built": "MaterialPropertyBlock: _BaseColor = tower colour x 0.5, _EmissionColor = tower colour x %.1f" % PAD_TINT_STRENGTH,
                     "tower_colours_linear": {k: list(v) for k, v in TOWER_RGB.items()}},
        "decorations": [{"model": m, "position": r3((x, 0, z)), "yaw": yaw, "scale": s} for m, (x, z), yaw, s in lm.DECOR],
        "ground": [{"model": m, "position": r3((x, 0, z)), "yaw": yaw} for m, (x, z), yaw in lm.ground_cells()],
        "island_edges": [{"model": m, "position": r3((x, 0, z)), "yaw": yaw} for m, (x, z), yaw in lm.edge_pieces()],
        "camera": {
            "rotation": [48, -32, 0], "orthographic": True, "focus": "Playback (KernelSiegeGame.SetFocus)",
            "start": {"orthographic_size": round(size_close, 3), "look_at": r3(centre_close), "position": r3(centre_close - cm.CAM_F * 60),
                      "island_coverage_in_focus": round(cov, 3), "note": "closer start view, the player pans/zooms"},
            "overview": {"orthographic_size": round(size_over, 3), "look_at": r3(centre_over), "position": r3(centre_over - cm.CAM_F * 60),
                         "bounds_min": r3(blo), "bounds_max": r3(bhi), "note": "KernelSiegeBoard.Frame fit = the zoom-out limit"},
            "zoom_limits": {"min_orthographic_size": round(size_close * 0.75, 3), "max_orthographic_size": round(size_over, 3)},
            "pan_clamp": "keep the look-at so that the Focus rectangle never shows more than ~2 units beyond the island rectangle"},
        "background": {"sky_texture": "Background/Sky_DataNight.png", "fog_overlay": "Background/Fog_Vignette_Playback.png",
                       "layer_order": "sky + group 'far' -> fog overlay -> island, board and group 'near'",
                       "drift": {"direction": [1, 0, 0], "suggested_speed": 0.08},
                       "placed_for": {"look_at": r3(centre_over), "orthographic_size": round(size_over * 1.08, 3)},
                       "items": [{"model": n, "position": r3(p), "yaw": round(y, 1), "scale": round(s, 3), "group": g} for n, p, y, s, g in items]},
        "preview_only": {"towers": [{"spot": k, "model": v} for k, v in lm.PREVIEW_TOWERS.items()],
                         "enemies": [{"id": i, "model": k, "tile": t, "ring_color": "#" + lm.ENEMY_COLORS[(i - 1) % 15]} for i, k, t in lm.PREVIEW_ENEMIES]},
        "checks": {"tallest_point": round(info["tallest"][0], 3), "tallest_where": info["tallest"][1],
                   "worst_case_tallest": lm.worst_tallest()[0], "worst_case_where": lm.worst_tallest()[1], "road_clearance_min": min(clear.values())},
    }
    with open(JSON_PATH, "w", encoding="utf-8") as fh:
        json.dump(data, fh, indent=1)
    print("[L2] wrote", JSON_PATH, "road", len(tiles), "clearance", clear, "close size %.2f (%.0f%%) overview %.2f" % (size_close, cov * 100, size_over))

# M5b: enemies whose ring colour matches the nearby tower's pad (the case that used to clash)
RING_CHECK = [(7, "Enemy_Boss", 4),       # E7 yellow  - next to the Guardian (gold) on spot 3
              (1, "Enemy_Scout", 1),      # E1 blue    - Sentinel (blue) on spot 1
              (3, "Enemy_Tank", 13),      # E3 red     - Finisher (red-orange) on spot 2
              (4, "Enemy_Swarm", 12),     # E4 orange  - Finisher
              (15, "Enemy_Carrier", 8),   # E15 red    - Finisher
              (2, "Enemy_Carrier", 19),   # E2 green   - Sniper (green) on spot 5
              (12, "Enemy_Swarm", 20),    # E12 green  - Sniper
              (14, "Enemy_Scout", 39)]    # E14 blue   - Sentinel on spot 7

def do_rings():
    keep = lm.PREVIEW_ENEMIES
    lm.PREVIEW_ENEMIES = RING_CHECK
    info = level_info()
    items, _, _ = background_items(info)
    size, centre, cov = close_camera()
    render_level(size, centre, items, "l2b_rings")
    tiles, dirs, *_ = lm.road_data()
    pix = {}
    for eid, kind, tile in RING_CHECK:
        pix["%s_%d" % (kind, eid)] = lm.to_pixel(Vector((lm.ROAD[tile][0], 0.3, lm.ROAD[tile][1])), centre, size)
    with open(os.path.join(RAW, "l2b_rings.json"), "w") as fh:
        json.dump(pix, fh)
    lm.PREVIEW_ENEMIES = keep
    print("[L2] ring check rendered", pix["Enemy_Boss_7"])

def main():
    os.makedirs(RAW, exist_ok=True)
    for flag, fn in (("--json", do_json), ("--sizes", do_sizes), ("--pads", do_pads), ("--close", do_close), ("--overview", do_overview),
                     ("--top", do_top), ("--occlusion", do_occlusion), ("--rings", do_rings)):
        if flag in cm.argv:
            lm.TEMPLATES.clear(); lm.ROLE.clear()
            fn()

if __name__ == "__main__":
    main()
