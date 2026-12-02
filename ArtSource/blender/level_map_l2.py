"""
Kernel Siege MAP ART (M6) - Level 2 "Kernel Core" (Episode 1 "Boot Sequence").
A 24 x 16 island with DataVault_Core in the centre, two open gates on opposite edges (left / right) with their own
winding roads converging on the core, and a sealed third gate (SpawnPortal_Sealed) on the far edge for Level 3.
Platforms (M5 wide pads) along the outer roads and around the core. Reuses level_map.py / level_map_v2.py
(not modified): spawning, framing, the closer camera, pad tinting and the occlusion ray casts.
Writes <temp>/ks_map_raw/l3_* and ArtSource/maps/level2_kernel_core.json.

    blender -b --factory-startup --python level_map_l2.py -- [--json] [--sizes] [--close] [--overview] [--top] [--occlusion]
"""
import bpy, json, math, os, sys
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.dont_write_bytecode = True
import level_map_v2 as v2                         # also sets up level_map (lm) with the v2 helpers
lm, cm = v2.lm, v2.cm
from mathutils import Vector, Matrix

JSON_PATH = os.path.join(lm.PROJECT, "ArtSource", "maps", "level2_kernel_core.json")
RAW, W_PX, H_PX, TILE_Y = lm.RAW, lm.W_PX, lm.H_PX, lm.TILE_Y

# ------------------------------------------------------------------ Level 2 definition (24 x 16)
lm.GRID_W, lm.GRID_H = 24, 16
lm.ISLAND = (-0.5, 23.5, -0.5, 15.5)
CORE = (11.5, 7.0)
CORE_OFFSET = 2.5                                  # core = last waypoint + dir * 2.5 (bigger than the vault's 1.55)
PATHS = {
    # gate A (left edge): in at z = 12, down x = 2, along z = 2, up x = 7, along z = 7 into the core from the left
    "A": [(1, 12), (2, 12)] + [(2, z) for z in range(11, 2, -1)] + [(2, 2)] + [(x, 2) for x in range(3, 7)] + [(7, 2)] +
         [(7, z) for z in range(3, 7)] + [(7, 7), (8, 7), (9, 7)],
    # gate B (right edge): in at z = 2, up x = 20, along z = 12, down x = 15, into the core from the right
    "B": [(21, 2), (20, 2)] + [(20, z) for z in range(3, 12)] + [(20, 12)] + [(x, 12) for x in range(19, 15, -1)] + [(15, 12)] +
         [(15, z) for z in range(11, 7, -1)] + [(15, 7), (14, 7)],
}
# the camera looks from +X/-Z: a gate on the right edge stands in FRONT of its first tile, so gate B is placed
# 1.95 behind it (not the board's 1.15) - far enough that it hides no road (checked by the ray casts)
GATE_DIST = {"A": 1.15, "B": 1.95}
SEALED = {"id": "C", "position": (11.5, 15.0), "dir": (0, -1), "opens": "Level 3"}
lm.SPOTS = [
    (1, "Platform_Pillar",  (4.5, 9.2),   "path A: near gate A, between its two columns"),
    (2, "Platform_Cluster", (4.5, 4.6),   "path A: inside its U-turn (both columns and the bottom row)"),
    (3, "Platform_Pillar",  (17.5, 3.4),  "path B: near gate B, between its two columns"),
    (4, "Platform_Cluster", (17.5, 8.3),  "path B: inside its U-turn (both columns, close to the top row)"),
    (5, "Platform_Mesa",    (9.4, 10.6),  "core NW: path A's last row and the core"),
    (6, "Platform_Mesa",    (12.6, 10.8), "core NE: path B's last column and the core"),
    (7, "Platform_Pillar",  (9.4, 3.6),   "core SW: path A's last column and row"),
    (8, "Platform_Pillar",  (13.6, 3.6),  "core SE: path B's last tile and the core"),
]
lm.DECOR = [
    ("Rock_Pebbles", (11.5, 13.0), 0, 1.0),
    ("Rock_Broken",  (5.0, 0.6), 200, 1.0),
    ("Rock_Broken",  (18.0, 14.2), 30, 1.0),
    ("Rock_Pebbles", (0.2, 7.0), 90, 0.9),
    ("Rock_Pebbles", (22.8, 9.0), 60, 0.9),
    ("Rock_Broken",  (11.5, 0.8), 120, 1.0),
    ("Rock_Pebbles", (5.0, 14.3), 30, 1.0),
]
PREVIEW_TOWERS = {1: "Tower_Sentinel", 2: "Tower_Finisher", 4: "Tower_Sentinel", 5: "Tower_Carousel", 6: "Tower_Guardian", 8: "Tower_Sniper"}
PREVIEW_ENEMIES = [("A", 1, "Enemy_Swarm", 3), ("A", 2, "Enemy_Scout", 8), ("A", 3, "Enemy_Tank", 14), ("A", 4, "Enemy_Carrier", 19),
                   ("B", 6, "Enemy_Swarm", 2), ("B", 7, "Enemy_Boss", 9), ("B", 8, "Enemy_Scout", 15), ("B", 9, "Enemy_Carrier", 20)]
CORE_H = 3.74

def path_data(pid):
    """Waypoints of one path with piece + yaw (same rule as Level 1), its gate and its end at the core."""
    path = PATHS[pid]
    L = len(path) - 1
    dirs = [(path[i + 1][0] - path[i][0], path[i + 1][1] - path[i][1]) for i in range(L)] + [None]
    dirs[L] = dirs[L - 1]
    tiles = []
    for i, p in enumerate(path):
        d_in = dirs[i - 1] if i else dirs[0]
        d_out = dirs[i]
        cross = d_in[1] * d_out[0] - d_in[0] * d_out[1]
        piece = "PathTile_Straight" if cross == 0 else ("PathTile_Corner_R" if cross > 0 else "PathTile_Corner_L")
        tiles.append({"i": i, "x": p[0], "z": p[1], "dir_in": list(d_in), "dir_out": list(d_out), "piece": piece,
                      "yaw": round(cm.tile_yaw(d_in) % 360, 1)})
    gd = GATE_DIST[pid]
    gate = (path[0][0] - dirs[0][0] * gd, path[0][1] - dirs[0][1] * gd)
    gate_yaw = (math.degrees(math.atan2(dirs[0][0], dirs[0][1])) - 90) % 360
    end = (path[L][0] + dirs[L][0] * CORE_OFFSET, path[L][1] + dirs[L][1] * CORE_OFFSET)
    return tiles, dirs, gate, gate_yaw, end

def sealed_yaw():
    d = SEALED["dir"]
    return (math.degrees(math.atan2(d[0], d[1])) - 90) % 360

def build_level_l2(towers=None, enemies=True):
    info = {"platforms": {}, "tallest": (CORE_H, "DataVault_Core")}
    for model, (x, z), yaw in lm.ground_cells():
        lm.spawn(model, (x, 0, z), yaw, role="ground")
    for model, (x, z), yaw in lm.edge_pieces():
        lm.spawn(model, (x, 0, z), yaw, role="ground")
    data = {}
    for pid in PATHS:
        tiles, dirs, gate, gate_yaw, end = data[pid] = path_data(pid)
        for t in tiles:
            lm.spawn(t["piece"], (t["x"], TILE_Y, t["z"]), t["yaw"], role="road")
        lm.spawn("SpawnPortal", (gate[0], 0, gate[1]), gate_yaw, role="occluder")
    lm.spawn("SpawnPortal_Sealed", (SEALED["position"][0], 0, SEALED["position"][1]), sealed_yaw(), role="occluder")
    lm.spawn("DataVault_Core", (CORE[0], 0, CORE[1]), 0, role="occluder")
    all_tiles = [t for pid in PATHS for t in data[pid][0]]
    for spot, rock, (x, z), _ in lm.SPOTS:
        tw = (towers or {}).get(spot)
        near = min(all_tiles, key=lambda t: math.hypot(t["x"] - x, t["z"] - z))
        r, b, objs = v2.platform(rock, (x, 0, z), tw, (near["x"], near["z"]))
        top = cm.bounds(objs)[1].z
        lo, hi = cm.bounds(r)
        info["platforms"][spot] = {"build_anchor_y": round(b.z, 3), "top": round(top, 3),
                                   "rock_bounds": [round(lo.x, 2), round(hi.x, 2), round(lo.y, 2), round(hi.y, 2)]}
        if top > info["tallest"][0]:
            info["tallest"] = (top, "spot %d %s + %s" % (spot, rock, tw or "empty pad"))
    for model, (x, z), yaw, scl in lm.DECOR:
        lm.spawn(model, (x, 0, z), yaw, scl, role="occluder")
    if enemies:
        for pid, eid, kind, tile in PREVIEW_ENEMIES:
            path, dirs = PATHS[pid], data[pid][1]
            d = dirs[tile]; side = (d[1], -d[0])
            lat, back = ((eid % 3) - 1) * 0.27, ((eid // 3) % 2) * 0.2
            px, pz = path[tile][0] + side[0] * lat - d[0] * back, path[tile][1] + side[1] * lat - d[1] * back
            yaw = math.degrees(math.atan2(d[0], d[1]))
            lm.tint_copy(lm.spawn(lm.RING.get(kind, "FX_EnemyRing"), (px, TILE_Y, pz), yaw, role="enemy"), lm.ENEMY_COLORS[(eid - 1) % 15])
            lm.spawn(kind, (px, TILE_Y, pz), yaw, role="enemy")
    bpy.context.view_layer.update()
    return info

lm.build_level = build_level_l2                  # lm.occlusion / lm.level_camera use Level 2

def fresh():
    sc, cam = cm.reset(game=True)
    lm.TEMPLATES.clear(); lm.ROLE.clear()
    return sc, cam

def level_info():
    fresh()
    return build_level_l2(PREVIEW_TOWERS, enemies=False)

def render_level(size, centre, items, name):
    sc, cam = fresh()
    sc.render.film_transparent = True
    build_level_l2(PREVIEW_TOWERS)
    lm.place_background(items, "near")
    cm.game_camera(cam, tuple(centre), size)
    cm.render(os.path.join(RAW, name + "_near.png"), W_PX, H_PX)
    sc, cam = fresh()
    lm.place_background(items, "far")
    cm.game_camera(cam, tuple(centre), size)
    cm.sky_backdrop(tuple(centre), size)
    cm.render(os.path.join(RAW, name + "_far.png"), W_PX, H_PX)

# ------------------------------------------------------------------ modes
def do_close():
    info = level_info()
    items = v2.background_items(info)[0]
    size, centre, cov = v2.close_camera()
    render_level(size, centre, items, "l3_close")
    print("[L3] close camera: ortho size %.2f, %.0f%% of the island inside the focus" % (size, cov * 100))

def do_overview():
    info = level_info()
    items, size, centre = v2.background_items(info)
    render_level(size, centre, items, "l3_overview")
    print("[L3] overview: ortho size %.2f, tallest %.2f (%s)" % (size, *info["tallest"]))

def do_top():
    sc, cam = fresh()
    sc.render.film_transparent = True
    build_level_l2(PREVIEW_TOWERS)
    cam.data.ortho_scale = 27.0                                       # x -2..25 -> 2700 px (100 px / unit)
    cam.matrix_world = Matrix.Translation((11.5, 7.5, 40.0))          # z -2..17 -> 1900 px
    cm.render(os.path.join(RAW, "l3_top.png"), 2700, 1900)

def do_occlusion():
    out = {}
    for key, towers, label in (("preview", PREVIEW_TOWERS, "preview towers"),
                               ("worst", {s[0]: "Tower_Guardian" for s in lm.SPOTS}, "Tower_Guardian (tallest) on all 8 platforms")):
        res = []
        for pid in PATHS:
            lm.ROAD = PATHS[pid]                                      # lm.occlusion walks lm.road_data() = this path
            r = lm.occlusion(towers, "%s, path %s" % (label, pid))
            for t in r["tiles"]:
                t["path"] = pid
            res += r["tiles"]
        out[key] = {"label": label, "tiles": res}
    with open(os.path.join(RAW, "l3_occlusion.json"), "w") as fh:
        json.dump(out, fh)

def do_sizes():
    info = level_info()
    size_close, _, cov = v2.close_camera()
    size_over = lm.level_camera(info)[0]
    rep = {"close_ortho_size": round(size_close, 3), "close_coverage": round(cov, 3), "overview_ortho_size": round(size_over, 3),
           "tallest": info["tallest"]}
    for kind in ("Enemy_Scout", "Enemy_Swarm"):
        rep[kind] = {"close_on_screen_px": v2.enemy_px(kind, size_close), "overview_on_screen_px": v2.enemy_px(kind, size_over)}
    with open(os.path.join(RAW, "l3_sizes.json"), "w") as fh:
        json.dump(rep, fh, indent=1)
    print("[L3] sizes", json.dumps(rep))

def do_json():
    info = level_info()
    size_over, centre_over, (blo, bhi) = lm.level_camera(info)
    size_close, centre_close, cov = v2.close_camera()
    data = {pid: path_data(pid) for pid in PATHS}
    all_tiles = [(pid, t) for pid in PATHS for t in data[pid][0]]
    clear = {}
    for spot, rock, (x, z), _ in lm.SPOTS:
        bx0, bx1, bz0, bz1 = info["platforms"][spot]["rock_bounds"]
        clear[spot] = round(min(max(bx0 - (t["x"] + 0.5), (t["x"] - 0.5) - bx1, bz0 - (t["z"] + 0.5), (t["z"] - 0.5) - bz1) for _, t in all_tiles), 3)
    items = v2.background_items(info)[0]
    r3 = lambda v: [round(c, 3) for c in v]
    x0, x1, z0, z1 = lm.ISLAND
    reach = lambda x, z: {pid: [t["i"] for t in data[pid][0] if math.hypot(t["x"] - x, t["z"] - z) <= lm.REACH] for pid in PATHS}
    out = {
        "format": "kernel-siege-level/3",
        "level": {"episode": 1, "episode_name": "Boot Sequence", "level": 2, "name": "Kernel Core", "id": "level2_kernel_core"},
        "coordinates": {"x": "Unity +X", "z": "Unity +Z", "tile_size": 1.0, "tile_centre": "tile (x, z) is centred on world (x, 0, z)",
                        "rotation": "yaw = Unity degrees about +Y, Quaternion.Euler(0, yaw, 0)",
                        "models": "names are files in ArtSource/exports_map/<Road|Ground|Rocks|Structures|FX|Background>/ or exports_v2/World/"},
        "grid": {"width": lm.GRID_W, "height": lm.GRID_H, "cells_x": [0, lm.GRID_W - 1], "cells_z": [0, lm.GRID_H - 1],
                 "island_rect": {"x_min": x0, "x_max": x1, "z_min": z0, "z_max": z1}},
        "road_rules": {"tile_y": TILE_Y,
                       "placement_rule": "yaw = LookRotation(dir_in) * Euler(0, 90, 0); Cross(dir_in, dir_out).y: 0 Straight, < 0 Corner_L, > 0 Corner_R",
                       "enemy_lanes": "KernelSiegeBoard.EnemyPosition per path: side ((id % 3) - 1) * 0.27, back ((id / 3) % 2) * 0.2"},
        "paths": [{"id": pid, "gate": pid, "length": len(data[pid][0]), "ends_at": "core", "waypoints": data[pid][0]} for pid in PATHS],
        "gates": [{"id": pid, "model": "SpawnPortal", "state": "open", "path": pid, "position": r3((data[pid][2][0], 0, data[pid][2][1])),
                   "yaw": round(data[pid][3], 1), "distance_to_first_tile": GATE_DIST[pid],
                   "rule": "first waypoint - dir * distance, LookRotation(dir) * Euler(0, -90, 0)"} for pid in PATHS] + [
                  {"id": SEALED["id"], "model": "SpawnPortal_Sealed", "state": "sealed", "opens": SEALED["opens"], "path": None,
                   "position": r3((SEALED["position"][0], 0, SEALED["position"][1])), "yaw": round(sealed_yaw(), 1),
                   "open_by": "hide the child 'SealDoor' and swap in SpawnPortal (or its PortalField) when the gate opens",
                   "future_path": "Level 3 adds a road from here (entering towards -Z) to the core's north side"}],
        "core": {"model": "DataVault_Core", "position": r3((CORE[0], 0, CORE[1])), "yaw": 0, "height": CORE_H,
                 "rule": "every path ends 2.5 before the core centre (last waypoint + dir * 2.5)",
                 "children": "CoreCrystal, CoreRing, CrystalSlots/Crystal_01..20, CrystalCounterAnchor (as DataVault)"},
        "platforms": [{"spot": spot, "rock": rock, "position": r3((x, 0, z)), "yaw": 0,
                       "build_anchor_y": info["platforms"][spot]["build_anchor_y"],
                       "tower": "tower origin on the platform's BuildAnchor; tint 'PadGlow' with the tower colour",
                       "role": role, "reach_tiles_within_3_5": reach(x, z), "road_clearance": clear[spot]}
                      for spot, rock, (x, z), role in lm.SPOTS],
        "pad_tint": {"child": "PadGlow", "built": "_BaseColor = tower colour x 0.5, _EmissionColor = tower colour x %.1f" % v2.PAD_TINT_STRENGTH,
                     "tower_colours_linear": {k: list(c) for k, c in v2.TOWER_RGB.items()}},
        "decorations": [{"model": m, "position": r3((x, 0, z)), "yaw": yaw, "scale": s} for m, (x, z), yaw, s in lm.DECOR],
        "ground": [{"model": m, "position": r3((x, 0, z)), "yaw": yaw} for m, (x, z), yaw in lm.ground_cells()],
        "island_edges": [{"model": m, "position": r3((x, 0, z)), "yaw": yaw} for m, (x, z), yaw in lm.edge_pieces()],
        "camera": {"rotation": [48, -32, 0], "orthographic": True, "focus": "Playback",
                   "start": {"orthographic_size": round(size_close, 3), "look_at": r3(centre_close), "position": r3(centre_close - cm.CAM_F * 60),
                             "island_coverage_in_focus": round(cov, 3)},
                   "overview": {"orthographic_size": round(size_over, 3), "look_at": r3(centre_over), "position": r3(centre_over - cm.CAM_F * 60),
                                "bounds_min": r3(blo), "bounds_max": r3(bhi)},
                   "zoom_limits": {"min_orthographic_size": round(size_close * 0.75, 3), "max_orthographic_size": round(size_over, 3)},
                   "pan_clamp": "keep the look-at so the Focus rectangle never shows more than ~2 units beyond the island rectangle"},
        "background": {"sky_texture": "Background/Sky_DataNight.png", "fog_overlay": "Background/Fog_Vignette_Playback.png",
                       "layer_order": "sky + group 'far' -> fog overlay -> island, board and group 'near'",
                       "drift": {"direction": [1, 0, 0], "suggested_speed": 0.08},
                       "placed_for": {"look_at": r3(centre_over), "orthographic_size": round(size_over * 1.08, 3)},
                       "items": [{"model": n, "position": r3(p), "yaw": round(y, 1), "scale": round(s, 3), "group": g} for n, p, y, s, g in items]},
        "preview_only": {"towers": [{"spot": k, "model": v} for k, v in PREVIEW_TOWERS.items()],
                         "enemies": [{"path": pid, "id": i, "model": k, "tile": t, "ring_color": "#" + lm.ENEMY_COLORS[(i - 1) % 15]}
                                     for pid, i, k, t in PREVIEW_ENEMIES]},
        "checks": {"tallest_point": round(info["tallest"][0], 3), "tallest_where": info["tallest"][1], "road_clearance_min": min(clear.values())},
    }
    with open(JSON_PATH, "w", encoding="utf-8") as fh:
        json.dump(out, fh, indent=1)
    print("[L3] wrote", JSON_PATH, {pid: len(data[pid][0]) for pid in PATHS}, "clearance", clear,
          "gates", {pid: r3(data[pid][2]) for pid in PATHS}, "ends", {pid: r3(data[pid][4]) for pid in PATHS})

def main():
    os.makedirs(RAW, exist_ok=True)
    for flag, fn in (("--json", do_json), ("--sizes", do_sizes), ("--close", do_close), ("--overview", do_overview),
                     ("--top", do_top), ("--occlusion", do_occlusion)):
        if flag in cm.argv:
            fn()

if __name__ == "__main__":
    main()
