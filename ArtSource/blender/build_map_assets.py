"""
Kernel Siege - MAP ART builder (Blender 5.x)
============================================
New map pieces for the "floating island in a data sky" levels. Reuses the v2 asset script as a
read-only module (palette KS_*, primitives, finalize, FBX export, preview renderer) - that script,
the .blend files, exports_v2 and Assets/ are never modified.

Writes only to:
    ArtSource/exports_map/<Rocks|Road|Background|Levels>/*.fbx
    ArtSource/previews_map/*.png
    ArtSource/KernelSiege_Map.blend

Run:
    "D:\\unity\\blender.exe" -b --factory-startup --python build_map_assets.py [-- --no-render] [-- --only NAME]

Conventions (same as v2): 1 Blender unit = 1 Unity unit, a road tile is 1 x 1, origins on the
ground (z = 0), front = Unity +Z after finalize(), identical FBX export settings.
"""
import bpy, math, os, sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.dont_write_bytecode = True                     # no __pycache__ next to the scripts
import build_kernel_siege_assets_v2 as ks          # read-only reuse; its main() does not run on import
from mathutils import Vector, Matrix

PROJECT = os.path.abspath(os.path.join(HERE, "..", ".."))
OUT_ROOT = os.path.join(PROJECT, "ArtSource", "exports_map")
PREVIEW_DIR = os.path.join(PROJECT, "ArtSource", "previews_map")
BLEND_PATH = os.path.join(PROJECT, "ArtSource", "KernelSiege_Map.blend")

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
DO_RENDER = "--no-render" not in argv
ONLY = argv[argv.index("--only") + 1] if "--only" in argv else None
R = math.radians
P, E, ring_of = ks.P, ks.E, ks.ring_of

# --------------------------------------------------------------------------- palette (map additions)
def mat(name, color, metal=0.0, rough=0.5, emit=None, strength=0.0):
    """Same recipe as the v2 palette; registers into ks.MATS so ks.P can use it. Name -> KS_<name>."""
    m = bpy.data.materials.new("KS_" + name)
    try: m.use_nodes = True
    except Exception: pass
    b = m.node_tree.nodes.get("Principled BSDF")
    b.inputs["Base Color"].default_value = (*color, 1.0)
    b.inputs["Metallic"].default_value = metal
    b.inputs["Roughness"].default_value = rough
    if emit is not None:
        b.inputs["Emission Color"].default_value = (*emit, 1.0)
        b.inputs["Emission Strength"].default_value = strength
    m.diffuse_color = (*color, 1.0)
    ks.MATS[name] = m
    return m

def reset():
    ks.reset_scene()                                   # fresh scene + the full v2 palette
    # M1 rocks: cool dark slate grey, slightly lighter flat tops, dim cyan circuit veins (no purple)
    mat("Rock_Slate",    (0.068, 0.078, 0.098), 0.05, 0.80)   # darker than gameplay pieces
    mat("Rock_SlateTop", (0.112, 0.126, 0.150), 0.05, 0.72)
    mat("Rock_SlateDark",(0.042, 0.050, 0.066), 0.05, 0.84)
    mat("Rock_Slate2",   (0.060, 0.072, 0.094), 0.05, 0.82)   # m1b: close slate shades per column
    mat("Rock_Slate3",   (0.076, 0.084, 0.102), 0.05, 0.78)
    mat("Glow_Shard",    (0.00, 0.75, 1.00), 0.0, 0.1, emit=(0.00, 0.75, 1.00), strength=1.3)   # dim crystal shards
    mat("Glow_Vein",     (0.00, 0.70, 1.00), 0.0, 0.3, emit=(0.00, 0.70, 1.00), strength=1.6)   # calm, hue-safe cyan

# --------------------------------------------------------------------------- hex basalt helpers
SHADES = ("Rock_Slate", "Rock_Slate2", "Rock_Slate3")

def column(parent, x, y, h, r, top=True, z0=0.0, tilt=(0.0, 0.0), turn=0.0):
    """One hex basalt column standing on z0 (r = corner radius). Optional lighter flat top cap.
    m1b: the side colour is one of three close slate shades, chosen from the position (repeatable)."""
    rot = (tilt[0], tilt[1], R(30) + turn)
    shade = SHADES[int(abs(x * 7.3 + y * 3.1 + h * 11.0) * 10) % 3]
    P("cyl", parent, shade, loc=(x, y, z0 + h / 2), rot=rot, size=(2 * r, 2 * r, h), segs=6, bevel=min(0.03, r * 0.12))
    if top and h > 0.08:
        up = Matrix.Rotation(tilt[0], 3, 'X') @ Matrix.Rotation(tilt[1], 3, 'Y') @ Vector((0, 0, h / 2 + 0.006))
        P("cyl", parent, "Rock_SlateTop", loc=(x + up.x, y + up.y, z0 + h / 2 + up.z), rot=rot,
          size=(2 * r * 0.94, 2 * r * 0.94, 0.012), segs=6, bevel=0)

def vein(parent, x, y, z, face_angle, apothem, z1, z2, jog=0.0, width=0.016):
    """Circuit-trace crack on a hex face: vertical line, a short sideways jog, vertical again, a via dot."""
    nx, ny = math.cos(face_angle), math.sin(face_angle)
    tx, ty = -ny, nx
    px, py = x + nx * (apothem + 0.004), y + ny * (apothem + 0.004)
    zm = (z1 + z2) / 2
    P("box", parent, "Glow_Vein", loc=(px, py, (z1 + zm) / 2), rot=(0, 0, face_angle), size=(0.008, width, zm - z1), bevel=0)
    if jog:
        P("box", parent, "Glow_Vein", loc=(px + tx * jog / 2, py + ty * jog / 2, zm), rot=(0, 0, face_angle), size=(0.008, abs(jog) + width, width), bevel=0)
    qx, qy = px + tx * jog, py + ty * jog
    P("box", parent, "Glow_Vein", loc=(qx, qy, (zm + z2) / 2), rot=(0, 0, face_angle), size=(0.008, width, z2 - zm), bevel=0)
    P("box", parent, "Glow_Vein", loc=(qx, qy, z2), rot=(0, 0, face_angle), size=(0.01, width * 2.2, width * 2.2), bevel=0)
    # m1b: circuit branch - a short sideways line from the lower half, ending in a small glowing dot
    side = -1 if jog > 0 else 1
    bz = z1 + (zm - z1) * 0.55
    bl = 0.06
    P("box", parent, "Glow_Vein", loc=(px + tx * side * bl / 2, py + ty * side * bl / 2, bz), rot=(0, 0, face_angle), size=(0.008, bl, width * 0.8), bevel=0)
    P("box", parent, "Glow_Vein", loc=(px + tx * side * bl, py + ty * side * bl, bz), rot=(0, 0, face_angle), size=(0.01, width * 1.8, width * 1.8), bevel=0)

def face(i):
    """Angle of the i-th side face of a hex column made with column(). Blender's hex has its corners at
    30, 90, ... deg; column() turns it by 30, so corners are at 0, 60, ... and FACES at 30, 90, ... deg."""
    return R(60 * i + 30)

APO = math.cos(R(30))      # apothem / corner radius

def bundle(parent, x, y, h, z0=0.0, core_r=0.74, n=12, ring_r=0.8, col_r=0.2, drops=(0, 0.14, 0, 0.07, 0, 0.2, 0, 0.1, 0, 0.16, 0, 0.05),
           veins=(1, 4, 8)):
    """Natural-looking basalt platform: a core column ringed by slimmer columns. Ring columns with drop 0
    reach the top (the flat top stays wide enough for a TowerSlot); the others step down to break the rim."""
    column(parent, x, y, h, core_r, z0=z0)
    for i in range(n):
        a = 2 * math.pi * i / n + R(7)
        cx, cy = x + math.cos(a) * ring_r, y + math.sin(a) * ring_r
        drop = drops[i % len(drops)]
        hh = h - drop
        # m1b: lower rim columns lean slightly outward (full-height ones stay straight: flat slot top)
        lean = R(4 + (i * 3) % 5) if drop > 0 else 0.0
        column(parent, cx, cy, hh, col_r, z0=z0, turn=a, tilt=(-math.sin(a) * lean, math.cos(a) * lean))
        if i in veins or (drop == 0 and i % 4 == 2):
            vein(parent, cx, cy, 0, a, col_r * 0.95, z0 + 0.05, z0 + hh - 0.06, 0.04 if i % 2 else -0.04, 0.012)
    if z0 == 0.0:
        shards(parent, x, y, ring_r + col_r + 0.06)

def shards(parent, x, y, radius, count=3, seed=0):
    """m1b: a few tiny dim cyan crystal shards at the base of a rock (never on the platform top)."""
    for k in range(count):
        a = R(35 + 120 * k + seed * 17)
        sx, sy = x + math.cos(a) * radius, y + math.sin(a) * radius
        for j, (dx, dy, s, lean) in enumerate(((0, 0, 0.09, 12), (0.06, 0.03, 0.06, -18), (-0.04, 0.05, 0.05, 25))):
            P("gem", parent, "Glow_Shard", loc=(sx + dx, sy + dy, s * 0.45), rot=(R(lean), R(lean * 0.5), a),
              size=(s * 0.45, s * 0.45, s), smooth=False, n=5)

PLATFORM_R = 0.92          # corner radius of a platform top: flats 1.59 > TowerSlot footprint 1.43

def slot_anchor(root, z):
    E("SlotAnchor", root, (0, 0, z))         # the TowerSlot origin goes here (its BuildAnchor is +0.255 above)

# --------------------------------------------------------------------------- M1 rocks
def rock_pillar():
    """Compact basalt pillar (about 2.0 wide) with a flat top for a TowerSlot. Top 0.55."""
    root = E("Rock_Pillar", mesh_name="Rock_Pillar_Mesh")
    h = 0.55
    bundle(root, 0, 0, h)
    vein(root, 0, 0, 0, face(1), 0.74 * APO, 0.08, 0.42, 0.09)
    slot_anchor(root, h + 0.012)
    return root

def rock_cluster():
    """Four basalt columns of different heights; the tallest has the flat top for a TowerSlot. Top 0.7."""
    root = E("Rock_Cluster", mesh_name="Rock_Cluster_Mesh")
    h = 0.7
    bundle(root, 0, 0, h, drops=(0, 0.2, 0, 0.1, 0, 0.26, 0, 0.12, 0, 0.18, 0, 0.08), veins=(2, 6, 9))
    for (a, d, hh, rr) in ((R(-20), 1.28, 0.48, 0.34), (R(60), 1.22, 0.3, 0.28), (R(160), 1.25, 0.4, 0.31), (R(230), 1.18, 0.22, 0.25)):
        x, y = math.cos(a) * d, math.sin(a) * d
        column(root, x, y, hh, rr, turn=a)
        vein(root, x, y, 0, a, rr * APO, 0.05, hh * 0.8, 0.0, 0.013)
    slot_anchor(root, h + 0.012)
    return root

def rock_mesa():
    """A stepped hex terrace - the big, important platform. Lower step 0.24, top 0.5."""
    root = E("Rock_Mesa", mesh_name="Rock_Mesa_Mesh")
    P("cyl", root, "Rock_SlateDark", loc=(0, 0, 0.12), rot=(0, 0, R(30)), size=(2.7, 2.7, 0.24), segs=6, bevel=0.04)
    P("cyl", root, "Rock_SlateTop", loc=(0, 0, 0.246), rot=(0, 0, R(30)), size=(2.56, 2.56, 0.012), segs=6, bevel=0)
    h = 0.5
    bundle(root, 0, 0, h - 0.24, z0=0.24, drops=(0, 0.08, 0, 0.04, 0, 0.1, 0, 0.06, 0, 0.09, 0, 0.03), veins=(0, 5, 10))
    for i in range(6):                                        # veins on the lower step
        vein(root, 0, 0, 0, face(i), 1.35 * APO, 0.04, 0.2, 0.08 if i % 2 else -0.08)
    for i, a, x, y in ring_of(3, 1.08, R(90)):               # short columns on the terrace corners
        column(root, x, y, 0.16, 0.2, z0=0.24, turn=a)
    slot_anchor(root, h + 0.012)
    return root

def rock_broken():
    """Decoration: a cracked, tilted column; the crack glows."""
    root = E("Rock_Broken", mesh_name="Rock_Broken_Mesh")
    column(root, 0, 0, 0.32, 0.3)
    P("cyl", root, "Glow_Vein", loc=(0, 0, 0.326), rot=(0, 0, R(30)), size=(0.5, 0.5, 0.012), segs=6, bevel=0)   # glowing break
    column(root, 0.22, 0.08, 0.55, 0.27, z0=0.15, tilt=(R(8), R(38)), top=True)                                 # fallen piece
    column(root, -0.42, -0.25, 0.1, 0.12)
    column(root, 0.55, -0.32, 0.07, 0.09, tilt=(R(15), R(-10)))
    vein(root, 0, 0, 0, face(2), 0.3 * APO, 0.04, 0.28, 0.05, 0.013)
    return root

def rock_pebbles():
    """Decoration: small scattered hex stones."""
    root = E("Rock_Pebbles", mesh_name="Rock_Pebbles_Mesh")
    stones = ((0, 0, 0.11, 0.14, 0), (0.3, 0.12, 0.07, 0.1, 10), (-0.26, 0.2, 0.09, 0.08, -8), (0.12, -0.3, 0.06, 0.09, 4),
              (-0.36, -0.18, 0.05, 0.07, 12), (0.42, -0.14, 0.04, 0.06, -15), (-0.05, 0.38, 0.05, 0.07, 6))
    for x, y, h, r, t in stones:
        column(root, x, y, h, r, tilt=(R(t), R(t * 0.6)), turn=R(t * 3))
    P("box", root, "Glow_Vein", loc=(0.0, 0.0, 0.112), size=(0.012, 0.12, 0.004), bevel=0)
    P("box", root, "Glow_Vein", loc=(0.3, 0.12, 0.072), rot=(0, 0, R(40)), size=(0.012, 0.08, 0.004), bevel=0)
    return root

# --------------------------------------------------------------------------- registry and main
MAP_ASSETS = [
    ("Rock_Pillar",  rock_pillar,  "Rocks"),
    ("Rock_Cluster", rock_cluster, "Rocks"),
    ("Rock_Mesa",    rock_mesa,    "Rocks"),
    ("Rock_Broken",  rock_broken,  "Rocks"),
    ("Rock_Pebbles", rock_pebbles, "Rocks"),
]
if ONLY:
    MAP_ASSETS = [a for a in MAP_ASSETS if ONLY.lower() in a[0].lower()]

def build(name, fn, sub):
    ks.new_collection(sub + "_" + name)
    root = fn()
    ks.finalize(root)
    return root

def main():
    os.makedirs(PREVIEW_DIR, exist_ok=True)
    n = 0
    for name, fn, sub in MAP_ASSETS:
        reset()
        root = build(name, fn, sub)
        p = ks.export_fbx(root, os.path.join(OUT_ROOT, sub))
        lo, hi = ks.world_bounds(ks.descendants(root))
        anchor = [o for o in ks.descendants(root) if o.name == "SlotAnchor"]
        print("[MAP] exported", os.path.relpath(p, OUT_ROOT), "height %.3f" % hi.z, "footprint %.2f x %.2f" % (hi.x - lo.x, hi.y - lo.y),
              ("SlotAnchor z %.3f" % anchor[0].location.z) if anchor else "")
        n += 1
        if DO_RENDER:
            _, floor, cam = ks.setup_render()
            ks.render_asset(root, cam, floor, os.path.join(PREVIEW_DIR, root.name + ".png"))
    if not ONLY:
        reset()
        x = 0.0
        for name, fn, sub in MAP_ASSETS:
            root = build(name, fn, sub)
            lo, hi = ks.world_bounds(ks.descendants(root))
            w = max(hi.x - lo.x, 0.6)
            root.location = (x + w / 2, 0, 0)
            x += w + 1.0
        os.makedirs(os.path.dirname(BLEND_PATH), exist_ok=True)
        bpy.ops.wm.save_as_mainfile(filepath=BLEND_PATH, compress=True)
        print("[MAP] saved", BLEND_PATH)
    print("[MAP] DONE", n, "FBX files")

if __name__ == "__main__":
    main()
