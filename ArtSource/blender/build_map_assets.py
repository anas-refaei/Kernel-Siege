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
import bpy, bmesh, math, os, random, sys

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
    # M2 road: darker than the island ground (a dark data channel with cyan edges)
    mat("Road_Slab",     (0.024, 0.031, 0.047), 0.30, 0.50)
    mat("Road_Plate",    (0.040, 0.050, 0.070), 0.60, 0.36)
    # M2 island ground: cool slate, lighter than the road, a touch greener than the rocks
    mat("Ground_Slate",  (0.074, 0.090, 0.098), 0.05, 0.86)
    mat("Ground_Slate2", (0.084, 0.100, 0.108), 0.05, 0.84)
    mat("Ground_Slate3", (0.062, 0.076, 0.086), 0.05, 0.88)
    mat("Glow_GroundTrace", (0.00, 0.62, 0.80), 0.0, 0.4, emit=(0.00, 0.62, 0.80), strength=0.7)   # M2 (kept for reference)
    # M2b: less cyan - the road is the main cyan element; everything else only hints
    mat("Glow_RoadEdge",  (0.02, 0.24, 0.30), 0.0, 0.3, emit=(0.05, 0.85, 1.00), strength=0.36)  # borders well below the arrows (CyanDim 1.2), no clipping
    mat("Glow_GroundHint",(0.060, 0.095, 0.108), 0.0, 0.6, emit=(0.00, 0.55, 0.70), strength=0.09)  # ground traces + crack: a hint on the slate
    # M3 data sky: dark navy + muted teal, moonlit emissive rims, dim cyan data, faint far city (no purple)
    mat("Cloud_Body",    (0.007, 0.011, 0.022), 0.0, 1.0)
    mat("Cloud_Top",     (0.011, 0.022, 0.031), 0.0, 1.0, emit=(0.00, 0.20, 0.24), strength=0.08)
    mat("Cloud_Rim",     (0.010, 0.028, 0.036), 0.0, 1.0, emit=(0.00, 0.42, 0.48), strength=0.30)
    mat("Glow_Data",     (0.00, 0.40, 0.55), 0.0, 0.3, emit=(0.00, 0.70, 1.00), strength=0.85)
    mat("Glow_DataTail", (0.00, 0.40, 0.55), 0.0, 0.3, emit=(0.00, 0.70, 1.00), strength=0.55)
    mat("Glow_DataTail2",(0.00, 0.25, 0.35), 0.0, 0.3, emit=(0.00, 0.70, 1.00), strength=0.25)
    # M3b: soft cloud banks - body and top almost the same (low contrast), a thin teal rim, dimmer streaks
    mat("Cloud_Bank",    (0.008, 0.013, 0.026), 0.0, 1.0)
    mat("Cloud_BankTop", (0.010, 0.019, 0.032), 0.0, 1.0, emit=(0.00, 0.16, 0.20), strength=0.06)
    mat("Cloud_BankRim", (0.010, 0.024, 0.034), 0.0, 1.0, emit=(0.00, 0.40, 0.46), strength=0.20)
    mat("Glow_DataStreak", (0.00, 0.30, 0.42), 0.0, 0.3, emit=(0.00, 0.70, 1.00), strength=0.55)
    # M5 platform pads: dark metal pad, neutral white glow border that Unity tints with the tower colour
    mat("Pad_Plate",     (0.050, 0.060, 0.080), 0.60, 0.38)
    mat("Pad_Inset",     (0.032, 0.040, 0.056), 0.50, 0.45)
    mat("Glow_Pad",      (0.20, 0.21, 0.23), 0.0, 0.35, emit=(1.0, 1.0, 1.0), strength=0.18)  # empty pad: dim neutral
    # M6: sealed gate lock glyph (cool dim white - not a tower or enemy colour)
    mat("Glow_Sealed",   (0.35, 0.42, 0.46), 0.0, 0.35, emit=(0.70, 0.88, 0.95), strength=0.9)
    mat("Far_Body",      (0.008, 0.013, 0.024), 0.0, 0.95)
    mat("Far_Top",       (0.012, 0.020, 0.032), 0.0, 0.95)
    mat("Glow_FarLight", (0.00, 0.30, 0.40), 0.0, 0.3, emit=(0.00, 0.72, 0.95), strength=1.0)
    mat("Glow_CliffVein", (0.060, 0.085, 0.105), 0.0, 0.5, emit=(0.00, 0.60, 0.85), strength=0.14)  # cliff veins and the rim shards: a hint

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

def vein(parent, x, y, z, face_angle, apothem, z1, z2, jog=0.0, width=0.016, mat_name="Glow_Vein"):
    """Circuit-trace crack on a hex face: vertical line, a short sideways jog, vertical again, a via dot."""
    nx, ny = math.cos(face_angle), math.sin(face_angle)
    tx, ty = -ny, nx
    px, py = x + nx * (apothem + 0.004), y + ny * (apothem + 0.004)
    zm = (z1 + z2) / 2
    P("box", parent, mat_name, loc=(px, py, (z1 + zm) / 2), rot=(0, 0, face_angle), size=(0.008, width, zm - z1), bevel=0)
    if jog:
        P("box", parent, mat_name, loc=(px + tx * jog / 2, py + ty * jog / 2, zm), rot=(0, 0, face_angle), size=(0.008, abs(jog) + width, width), bevel=0)
    qx, qy = px + tx * jog, py + ty * jog
    P("box", parent, mat_name, loc=(qx, qy, (zm + z2) / 2), rot=(0, 0, face_angle), size=(0.008, width, z2 - zm), bevel=0)
    P("box", parent, mat_name, loc=(qx, qy, z2), rot=(0, 0, face_angle), size=(0.01, width * 2.2, width * 2.2), bevel=0)
    # m1b: circuit branch - a short sideways line from the lower half, ending in a small glowing dot
    side = -1 if jog > 0 else 1
    bz = z1 + (zm - z1) * 0.55
    bl = 0.06
    P("box", parent, mat_name, loc=(px + tx * side * bl / 2, py + ty * side * bl / 2, bz), rot=(0, 0, face_angle), size=(0.008, bl, width * 0.8), bevel=0)
    P("box", parent, mat_name, loc=(px + tx * side * bl, py + ty * side * bl, bz), rot=(0, 0, face_angle), size=(0.01, width * 1.8, width * 1.8), bevel=0)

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

def shards(parent, x, y, radius, count=3, seed=0, mat_name="Glow_Shard"):
    """m1b: a few tiny dim cyan crystal shards at the base of a rock (never on the platform top)."""
    for k in range(count):
        a = R(35 + 120 * k + seed * 17)
        sx, sy = x + math.cos(a) * radius, y + math.sin(a) * radius
        for j, (dx, dy, s, lean) in enumerate(((0, 0, 0.09, 12), (0.06, 0.03, 0.06, -18), (-0.04, 0.05, 0.05, 25))):
            P("gem", parent, mat_name, loc=(sx + dx, sy + dy, s * 0.45), rot=(R(lean), R(lean * 0.5), a),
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

# --------------------------------------------------------------------------- M2 helpers
# Modelling frame (before finalize() turns the model 180 deg): Unity local (x, z) = (-x, -y) here.
#   here +X = Unity -X (road exit / arrow)      here -X = Unity +X (road entry)
#   here +Y = Unity -Z (left of travel)         here -Y = Unity +Z (right of travel, model front)
def mesh_part(parent, mat_name, verts, faces, bevel=0.0):
    """A custom mesh part (same finishing as ks.P: sharp edges > 35 deg, optional angle-limited bevel)."""
    bm = bmesh.new()
    vs = [bm.verts.new(v) for v in verts]
    for f in faces:
        bm.faces.new([vs[i] for i in f])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    for f in bm.faces:
        f.smooth = True
    for e in bm.edges:
        if e.is_manifold and e.calc_face_angle(0.0) > R(35):
            e.smooth = False
    me = bpy.data.meshes.new(parent.name + "_part")
    bm.to_mesh(me); bm.free()
    me.materials.append(ks.MATS[mat_name])
    o = bpy.data.objects.new(parent.name + "_part", me)
    ks.CURRENT_COLL.objects.link(o)
    o.parent = parent
    if bevel:
        b = o.modifiers.new("Bevel", 'BEVEL')
        b.width = bevel; b.segments = 2; b.limit_method = 'ANGLE'; b.angle_limit = R(35)
        b.harden_normals = True; b.miter_outer = 'MITER_ARC'
    return o

def arc_band(parent, mat_name, cx, cy, r0, r1, a0, a1, z0, z1, segs=16, bevel=0.0):
    """Solid curved band: ring sector between radii r0..r1 and angles a0..a1 (radians), z0..z1.
    r0 = 0 gives a pie slice. Built from quads/triangles only (no concave n-gons for Unity)."""
    n = max(2, segs)
    angs = [a0 + (a1 - a0) * i / n for i in range(n + 1)]
    verts, faces = [], []
    def ring(r, z):
        if r <= 1e-6:
            verts.append((cx, cy, z)); return [len(verts) - 1] * (n + 1)
        out = []
        for a in angs:
            verts.append((cx + r * math.cos(a), cy + r * math.sin(a), z)); out.append(len(verts) - 1)
        return out
    ib, ob, it, ot = ring(r0, z0), ring(r1, z0), ring(r0, z1), ring(r1, z1)
    def quad(a, b, c, d):
        f = [a, b, c, d]
        f = [v for i, v in enumerate(f) if v not in f[:i]]
        if len(f) >= 3:
            faces.append(f)
    for i in range(n):
        quad(it[i], ot[i], ot[i + 1], it[i + 1])          # top
        quad(ib[i + 1], ob[i + 1], ob[i], ib[i])          # bottom
        quad(ob[i], ob[i + 1], ot[i + 1], ot[i])          # outer side
        if r0 > 1e-6:
            quad(ib[i + 1], ib[i], it[i], it[i + 1])      # inner side
    quad(ib[0], ob[0], ot[0], it[0])                      # end caps
    quad(ob[n], ib[n], it[n], ot[n])
    return mesh_part(parent, mat_name, verts, faces, bevel)

def chevron(parent, cx, cy, heading, s=1.0, mat_name="Glow_CyanDim", z=0.0):
    """The PathTile direction chevron ('>' pointing along heading). heading 0 = here +X = Unity -X.
    chevron(root, 0.02, 0, 0) reproduces today's PathTile chevron exactly."""
    for k in (-1, 1):
        ox, oy = 0.0, k * 0.06 * s
        x = cx + ox * math.cos(heading) - oy * math.sin(heading)
        y = cy + ox * math.sin(heading) + oy * math.cos(heading)
        P("box", parent, mat_name, loc=(x, y, z), rot=(0, 0, heading + k * R(-45)), size=(0.16 * s, 0.035 * s, 0.01), bevel=0)

STRIP_W, STRIP_Z = 0.025, (-0.013, -0.001)          # cyan edge strips of today's PathTile (centre 0.44 from the middle)

def road_slab_square(root):
    P("box", root, "Road_Slab", loc=(0, 0, -0.085), size=(0.97, 0.97, 0.15), bevel=0.02)
    P("box", root, "Road_Plate", loc=(0, 0, -0.01), size=(0.8, 0.8, 0.02), bevel=0.006)

def edge_strip(root, y, x0=-0.43, x1=0.43):
    P("box", root, "Glow_RoadEdge", loc=((x0 + x1) / 2, y, -0.007), size=(x1 - x0, STRIP_W, 0.012), bevel=0)

def strip_arc(root, cx, cy, r, a0, a1, segs=12):
    arc_band(root, "Glow_RoadEdge", cx, cy, r - STRIP_W / 2, r + STRIP_W / 2, a0, a1, *STRIP_Z, segs=segs)

# --------------------------------------------------------------------------- M2 road pieces (1 x 1, top at 0)
def path_straight():
    """Today's PathTile design (slab, inset plate, two cyan edge strips, chevron) in the darker road
    materials. Rotation 0: enters from Unity +X, leaves through Unity -X (arrow = local -X)."""
    root = E("PathTile_Straight", mesh_name="PathTile_Straight_Mesh")
    road_slab_square(root)
    for s in (-1, 1):
        edge_strip(root, s * 0.44)
    chevron(root, 0.02, 0, 0)
    return root

def path_corner(side):
    """90 deg curve. Rotation 0: enters from Unity +X (travelling -X) and turns LEFT (leaves through
    Unity -Z) for side='L', RIGHT (leaves through Unity +Z) for side='R'. The slab follows the curve;
    the outer corner of the tile is left open (the ground shows there, like beside a straight tile)."""
    m = 1 if side == "L" else -1
    root = E("PathTile_Corner_" + side, mesh_name="PathTile_Corner_%s_Mesh" % side)
    cx, cy = -0.5, 0.5 * m                                  # turn centre: inner corner of the tile
    a0, a1 = (R(-90), 0.0) if m > 0 else (0.0, R(90))       # entry edge -> exit edge
    arc_band(root, "Road_Slab", cx, cy, 0.0, 0.985, a0, a1, -0.16, -0.01, segs=20, bevel=0.02)
    d = math.atan(0.1 / 0.5)                                # plate stops ~0.1 short of the tile edge, as on the straight
    arc_band(root, "Road_Plate", cx, cy, 0.1, 0.9, a0 + d, a1 - d, -0.02, 0.0, segs=18, bevel=0.006)
    dd = math.atan(0.07 / 0.94)
    strip_arc(root, cx, cy, 0.94, a0 + dd, a1 - dd, segs=18)        # outer edge strip
    strip_arc(root, cx, cy, 0.06, a0, a1, segs=6)                   # inner edge strip (a small quarter round)
    for deg in (-64, -26):                                          # two chevrons on the centre line, along the curve
        th = R(deg) * m
        chevron(root, cx + 0.5 * math.cos(th), cy + 0.5 * math.sin(th), th + R(90) * m, s=0.85)
    return root

def path_merge(side):
    """T-junction: the main road runs straight through (Unity +X -> -X at rotation 0) and a branch joins
    from the LEFT (enters through Unity -Z) for side='L', from the RIGHT (Unity +Z) for side='R'."""
    m = 1 if side == "L" else -1
    root = E("PathTile_Merge_" + side, mesh_name="PathTile_Merge_%s_Mesh" % side)
    road_slab_square(root)
    edge_strip(root, -0.44 * m)                                     # far side: unbroken strip
    strip_arc(root, -0.5, 0.5 * m, 0.06, *sorted((R(-90) * m, 0.0)), segs=6)        # branch mouth corners
    strip_arc(root, 0.5, 0.5 * m, 0.06, *sorted((R(180) * m, R(270) * m)), segs=6)
    chevron(root, -0.2, -0.02 * m, 0)                               # main flow
    th = R(205) * m                                                 # branch flow, curving into the main direction
    chevron(root, 0.5 + 0.5 * math.cos(th), 0.5 * m + 0.5 * math.sin(th), th + R(90) * m, s=0.9)
    return root

# --------------------------------------------------------------------------- M2 ground (2 x 2, top at 0)
def ground_base(root):
    P("box", root, "Ground_Slate", loc=(0, 0, -0.2), size=(1.98, 1.98, 0.4), bevel=0.03)

def trace(root, pts, w=0.016):
    """Faint circuit trace along a polyline on the ground, with a small via dot at the end."""
    for (x0, y0), (x1, y1) in zip(pts, pts[1:]):
        L = math.hypot(x1 - x0, y1 - y0)
        P("box", root, "Glow_GroundHint", loc=((x0 + x1) / 2, (y0 + y1) / 2, 0.002), rot=(0, 0, math.atan2(y1 - y0, x1 - x0)),
          size=(L + w, w, 0.005), bevel=0)
    x, y = pts[-1]
    P("cyl", root, "Ground_Slate3", loc=(x, y, 0.003), size=(0.075, 0.075, 0.008), segs=12, bevel=0)
    P("cyl", root, "Glow_GroundHint", loc=(x, y, 0.006), size=(0.032, 0.032, 0.006), segs=10, bevel=0)

def paver(root, x, y, r, shade, turn=0.0):
    """Flat hex basalt top set into the ground (barely raised)."""
    P("cyl", root, shade, loc=(x, y, 0.003), rot=(0, 0, R(30) + turn), size=(2 * r, 2 * r, 0.008), segs=6, bevel=0)

def ground_a():
    """Plain ground with faint circuit traces (today's GroundTile layout)."""
    root = E("GroundTile_A", mesh_name="GroundTile_A_Mesh")
    ground_base(root)
    trace(root, [(-0.8, 0.3), (-0.2, 0.3), (-0.2, -0.3)])
    trace(root, [(0.45, -0.25), (0.45, -0.75)])
    trace(root, [(-0.05, -0.25), (0.45, -0.25)])
    paver(root, 0.55, 0.55, 0.16, "Ground_Slate2"); paver(root, 0.78, 0.4, 0.1, "Ground_Slate3")
    return root

def ground_b():
    """A patch of flat hex basalt tops in one corner, one short trace."""
    root = E("GroundTile_B", mesh_name="GroundTile_B_Mesh")
    ground_base(root)
    rr = 0.17
    for i, (q, k) in enumerate(((0, 0), (1, 0), (0, 1), (1, 1), (2, 0), (-1, 1), (0, 2))):
        x = 0.25 + (q + k * 0.5) * rr * 1.78
        y = 0.25 + k * rr * 1.54
        if max(abs(x), abs(y)) < 0.9:
            paver(root, x, y, rr * (0.92 - 0.06 * (i % 2)), ("Ground_Slate2", "Ground_Slate3")[i % 2], turn=-R(30))   # pointy-top grid
    trace(root, [(-0.75, -0.55), (-0.3, -0.55), (-0.3, -0.15)])
    return root

def ground_c():
    """A thin crack with a dim vein, a few tiny stones and one trace."""
    root = E("GroundTile_C", mesh_name="GroundTile_C_Mesh")
    ground_base(root)
    pts = [(-0.85, -0.2), (-0.5, -0.05), (-0.3, -0.25), (0.05, -0.12), (0.3, -0.4)]
    for (x0, y0), (x1, y1) in zip(pts, pts[1:]):
        L, a = math.hypot(x1 - x0, y1 - y0), math.atan2(y1 - y0, x1 - x0)
        P("box", root, "Rock_SlateDark", loc=((x0 + x1) / 2, (y0 + y1) / 2, 0.001), rot=(0, 0, a), size=(L + 0.03, 0.035, 0.006), bevel=0)
        P("box", root, "Glow_GroundHint", loc=((x0 + x1) / 2, (y0 + y1) / 2, 0.0045), rot=(0, 0, a), size=(L, 0.008, 0.002), bevel=0)
    for x, y, h, r in ((0.5, 0.45, 0.05, 0.07), (0.62, 0.32, 0.035, 0.05), (0.38, 0.6, 0.03, 0.045)):
        column(root, x, y, h, r, top=False)
    trace(root, [(0.2, 0.8), (-0.4, 0.8), (-0.4, 0.45)])
    return root

# --------------------------------------------------------------------------- M2 island edge (hex cliff)
def hang(parent, x, y, top, bottom, r, rim_vein=None):
    """A basalt column hanging from 'top' down to 'bottom' (bottom < top), with a short tapered tip."""
    h = top - bottom
    column(parent, x, y, h, r, z0=bottom)
    tip = min(0.35, r * 1.4)
    P("cone", parent, "Rock_SlateDark", loc=(x, y, bottom - tip / 2), rot=(math.pi, 0, R(30)), size=(2 * r * 0.98, 2 * r * 0.98, tip),
      segs=6, r2=0.25, bevel=0, smooth=False)
    if rim_vein is not None:
        vein(parent, x, y, 0, face(4), r * APO, bottom + 0.12, top - 0.08, rim_vein, 0.014, "Glow_CliffVein")

def cliff_rows(root, rng, x0, x1):
    """Rows of hanging columns along an edge running along X (outside = here -Y, i.e. Unity +Z).
    Outer row: tops at the ground line, short; the rows further in hang deeper (underside of the island)."""
    rows = (  # y, top, bottom range, radius range, spacing
        (-0.30, -0.012, (0.55, 1.15), (0.19, 0.24), 0.42),
        (-0.04, -0.020, (1.05, 1.75), (0.20, 0.25), 0.44),
        ( 0.26, -0.40,  (1.65, 2.45), (0.21, 0.27), 0.46),
        ( 0.58, -0.40,  (2.20, 3.00), (0.22, 0.28), 0.50),
    )
    for j, (y, top, (b0, b1), (r0, r1), step) in enumerate(rows):
        x = x0 + (step / 2 if j % 2 else 0.0) + 0.21
        while x <= x1 - 0.18:
            r = rng.uniform(r0, r1)
            t = top + (rng.choice((0.0, 0.0, 0.0, 0.07, 0.12)) if j == 0 else 0.0)   # a few rim columns stand a little proud
            yy = y + rng.uniform(-0.05, 0.05)
            v = rng.choice((0.05, -0.05)) if j == 0 and rng.random() < 0.45 else None
            hang(root, x, yy, t, -rng.uniform(b0, b1), r, v)
            x += step * rng.uniform(0.92, 1.08)

def edge_straight(name, seed):
    """IslandEdge_Straight[_B]: 2 units of island border. Origin = middle of the edge line, on the ground
    surface (y = 0). Rotation 0: the island is on the Unity -Z side, the cliff faces Unity +Z (outward)."""
    root = E(name, mesh_name=name + "_Mesh")
    rng = random.Random(seed)
    cliff_rows(root, rng, -1.0, 1.0)
    if seed % 2:
        shards(root, -0.35, -0.42, 0.0, count=1, seed=seed, mat_name="Glow_CliffVein")   # one faint crystal cluster on the rim
    return root

def edge_corner():
    """IslandEdge_Corner: outer corner of the island. Origin = the island's corner point on the ground
    surface. Rotation 0: island towards Unity -X/-Z, cliff faces Unity +X and +Z (the island's +X/+Z corner)."""
    root = E("IslandEdge_Corner", mesh_name="IslandEdge_Corner_Mesh")
    hang(root, -0.27, -0.27, -0.012, -1.25, 0.25, 0.05)
    hang(root, -0.06, -0.34, 0.06, -0.8, 0.17)
    hang(root, -0.34, -0.06, -0.012, -0.95, 0.18, -0.05)
    hang(root, -0.02, -0.02, -0.006, -1.9, 0.24)
    hang(root, 0.3, 0.3, -0.40, -2.9, 0.27)
    hang(root, 0.05, 0.42, -0.40, -2.5, 0.22)
    hang(root, 0.42, 0.05, -0.40, -2.6, 0.22)
    return root

# --------------------------------------------------------------------------- M5 wide platforms with a tintable pad
def _ring(bm, r0, r1, z0, z1, n=6, turn=R(30)):
    """Closed n-gon ring band (r0..r1 corner radius, z0..z1) added to a bmesh."""
    vs = {}
    for k, (r, z) in enumerate(((r0, z0), (r1, z0), (r1, z1), (r0, z1))):
        vs[k] = [bm.verts.new((r * math.cos(turn + 2 * math.pi * i / n), r * math.sin(turn + 2 * math.pi * i / n), z)) for i in range(n)]
    for i in range(n):
        j = (i + 1) % n
        for a, b in ((0, 1), (1, 2), (2, 3), (3, 0)):
            bm.faces.new((vs[a][i], vs[a][j], vs[b][j], vs[b][i]))

def pad(root, h, r):
    """Large hex pad on a platform top: dark plate (top h + 0.06), darker inset, and ONE separate child object
    'PadGlow' (border band, inner ring, six corner ticks) with KS_Glow_Pad - neutral white, Unity tints it."""
    P("cyl", root, "Pad_Plate", loc=(0, 0, h + 0.03), rot=(0, 0, R(30)), size=(2 * r, 2 * r, 0.06), segs=6, bevel=0.02)
    P("cyl", root, "Pad_Inset", loc=(0, 0, h + 0.061), rot=(0, 0, R(30)), size=(1.5 * r, 1.5 * r, 0.004), segs=6, bevel=0)
    top = h + 0.06
    bm = bmesh.new()
    _ring(bm, r * 0.90, r * 0.975, top, top + 0.012)                 # border band near the pad edge
    _ring(bm, r * 0.755, r * 0.78, top, top + 0.008)                 # thin inner ring (around the tower base)
    for i in range(6):                                               # corner ticks pointing at the corners
        a = R(30) + 2 * math.pi * i / 6
        m = Matrix.Translation((math.cos(a) * r * 0.84, math.sin(a) * r * 0.84, top + 0.005)) @ Matrix.Rotation(a, 4, 'Z') @ Matrix.Diagonal((r * 0.09, 0.035, 0.01, 1))
        res = bmesh.ops.create_cube(bm, size=1.0)
        bmesh.ops.transform(bm, matrix=m, verts=res["verts"])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    for f in bm.faces:
        f.smooth = False
    me = bpy.data.meshes.new("PadGlow")
    bm.to_mesh(me); bm.free()
    me.materials.append(ks.MATS["Glow_Pad"])
    o = bpy.data.objects.new("PadGlow", me)
    ks.CURRENT_COLL.objects.link(o)
    o.parent = root
    ks.NO_JOIN.add(o)                                                # stays its own object (pivot at its centre)
    E("BuildAnchor", root, (0, 0, top))                              # tower origin (no TowerSlot needed)
    return top

def platform_pillar():
    """Wide basalt pillar (~2.7) with a large hex pad (corner radius 1.25: 2.17 across the flats vs 1.43 tower base)."""
    root = E("Platform_Pillar", mesh_name="Platform_Pillar_Mesh")
    h = 0.5
    bundle(root, 0, 0, h, core_r=1.15, n=16, ring_r=1.12, col_r=0.23,
           drops=(0, 0.12, 0.05, 0.2, 0, 0.08, 0.16, 0.04), veins=(2, 7, 12))
    pad(root, h, 1.25)
    return root

def platform_cluster():
    """The big one (~3.0): wide pillar + three lower outer columns, pad corner radius 1.3. Top 0.78."""
    root = E("Platform_Cluster", mesh_name="Platform_Cluster_Mesh")
    h = 0.72
    bundle(root, 0, 0, h, core_r=1.2, n=18, ring_r=1.16, col_r=0.24,
           drops=(0, 0.18, 0.08, 0.26, 0, 0.12, 0.22, 0.05, 0.15), veins=(3, 9, 14))
    for a, d, hh, rr in ((R(200), 1.2, 0.42, 0.3), (R(290), 1.18, 0.3, 0.26), (R(20), 1.22, 0.36, 0.28)):
        x, y = math.cos(a) * d, math.sin(a) * d
        column(root, x, y, hh, rr, turn=a)
    pad(root, h, 1.3)
    return root

def platform_mesa():
    """Stepped hex terrace (~3.0): low wide step, then a pillar with the pad. Top 0.51."""
    root = E("Platform_Mesa", mesh_name="Platform_Mesa_Mesh")
    P("cyl", root, "Rock_SlateDark", loc=(0, 0, 0.1), rot=(0, 0, R(30)), size=(3.0, 3.0, 0.2), segs=6, bevel=0.04)
    P("cyl", root, "Rock_SlateTop", loc=(0, 0, 0.206), rot=(0, 0, R(30)), size=(2.88, 2.88, 0.012), segs=6, bevel=0)
    for i in range(6):
        vein(root, 0, 0, 0, face(i), 1.5 * APO, 0.03, 0.17, 0.08 if i % 2 else -0.08)
    h = 0.45
    bundle(root, 0, 0, h - 0.2, z0=0.2, core_r=1.12, n=16, ring_r=1.08, col_r=0.2,
           drops=(0, 0.06, 0, 0.1, 0.03, 0, 0.08, 0.04), veins=(1, 8))
    pad(root, h, 1.25)
    return root

# --------------------------------------------------------------------------- M5b dashed enemy rings
def dashed_ring(name, mesh_name, outer, n, width=0.026, fill=0.55):
    """A thin ring of n separate dashes (round, unlike the solid hex pads) in the neutral KS_EnemyRing
    material (white + white emission, tinted per enemy in Unity). Same names and diameters as the v2
    rings (0.26 / 0.90 / 1.50), origin at the ground centre, flat."""
    root = E(name, mesh_name=mesh_name)
    r = outer / 2 - width / 2
    step = 2 * math.pi / n
    for i in range(n):
        a0 = i * step + step * (1 - fill) / 2
        arc_band(root, "EnemyRing", 0, 0, r - width / 2, r + width / 2, a0, a0 + step * fill, 0.004, 0.012, segs=3)
    return root

# --------------------------------------------------------------------------- M6 Kernel Core structures
def data_vault_core():
    """Level 2 core: the v2 DataVault (built read-only by its own function) scaled x1.5, on a wide plinth with a
    cyan seam, six data-crystal pylons and a floating beacon. Keeps every child name the game uses
    (CoreCrystal, CoreRing, CrystalSlots/Crystal_01..20, CrystalCounterAnchor). Origin on the ground."""
    root = ks.world_vault()
    root.name = "DataVault_Core"
    ks.JOIN_NAMES[root] = "DataVaultCore_Mesh"
    ks.scale_group(root, 1.5)
    P("cyl", root, "Hull_Dark", loc=(0, 0, 0.09), rot=(0, 0, R(22.5)), size=(3.6, 3.6, 0.18), segs=8, bevel=0.04, taper=(0.95, 0.95))
    P("torus", root, "Glow_Cyan", loc=(0, 0, 0.185), R=1.62, r=0.022, segs=64, rseg=6)
    for i, a, x, y in ring_of(6, 1.58, R(30)):
        P("cyl", root, "Hull_Mid", loc=(x, y, 0.24), rot=(0, 0, a), size=(0.34, 0.34, 0.12), segs=6, bevel=0.01)
        P("gem", root, "Crystal", loc=(x, y, 0.62), rot=(-math.sin(a) * R(10), math.cos(a) * R(10), a), size=(0.2, 0.2, 0.8), smooth=False, n=6)
    P("torus", root, "Glow_Cyan", loc=(0, 0, 3.15), R=0.5, r=0.022, segs=48, rseg=6)
    P("gem", root, "Crystal", loc=(0, 0, 3.5), size=(0.24, 0.24, 0.48), smooth=False, n=6)
    for o in ks.descendants(root):
        if o.name == "CrystalCounterAnchor":
            o.location = (0, 0, 4.0)
    return root

def spawn_portal_sealed():
    """The closed third gate (opens in Level 3): same frame and size as SpawnPortal (so the same placement
    rule works), no portal field - a door of dark plates with bars and a dim lock glyph instead.
    The door is the child 'SealDoor' (hide or slide it when the gate opens). SpawnPoint kept."""
    root = E("SpawnPortal_Sealed", mesh_name="PortalSealed_Mesh")
    for s_ in (-1, 1):                                   # pillars as SpawnPortal (path runs along X here)
        P("box", root, "Hull_Dark", loc=(0, s_ * 1.2, 0.85), size=(0.45, 0.32, 1.7), taper=(0.6, 0.7), bevel=0.03)
        P("cone", root, "Hull_Mid", loc=(0, s_ * 1.2, 1.85), size=(0.18, 0.18, 0.4), r2=0.0, segs=8, bevel=0)
        P("box", root, "Hull_Mid", loc=(0, s_ * 1.2, 0.08), size=(0.6, 0.5, 0.16), bevel=0.03)
    P("torus", root, "Hull_Mid", loc=(0, 0, 0.55), rot=(0, R(90), 0), R=1.08, r=0.08, segs=48, rseg=12)
    for i, a, y, z in ring_of(8, 1.08, R(22.5)):
        if z > -0.45:
            P("box", root, "Trim", loc=(0, y, 0.55 + z), rot=(a, 0, 0), size=(0.22, 0.12, 0.12), bevel=0.02)
    door = E("SealDoor", root, (0, 0, 0.55), mesh_name="SealDoor_Mesh")
    P("cyl", door, "Hull_Dark", rot=(0, R(90), 0), size=(1.98, 1.98, 0.1), segs=48, bevel=0.01)
    for z in (-0.42, 0.0, 0.42):
        w = 2 * math.sqrt(max(0.0, 0.99 ** 2 - z * z)) * 0.92
        P("box", door, "Hull_Mid", loc=(0, 0, z), size=(0.16, w, 0.1), bevel=0.01)
    for sx in (-1, 1):                                   # lock glyph on both faces
        P("torus", door, "Glow_Sealed", loc=(sx * 0.09, 0, 0), rot=(0, R(90), 0), R=0.2, r=0.028, segs=32, rseg=6)
        P("box", door, "Glow_Sealed", loc=(sx * 0.09, 0, -0.27), size=(0.02, 0.06, 0.18), bevel=0)
    E("SpawnPoint", root, (-0.4, 0, 0))
    return root

# --------------------------------------------------------------------------- M3 data sky
CLOUD_MATS = ("Cloud_Body", "Cloud_Top", "Cloud_Rim")

def cloud_blob(parent, x, y, z, sx, sy, sz, subd=2, seed=0):
    """One low-poly rounded puff: a faceted icosphere, flatter underneath. Faces get a material by how
    much they face up: moonlit top (Cloud_Top), glowing upper rim (Cloud_Rim), dark navy body."""
    rng = random.Random(seed)
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=subd, radius=0.5)
    for v in bm.verts:
        v.co += Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-1, 1))) * 0.035
        if v.co.z < 0:
            v.co.z *= 0.45                                    # flat-ish underside
    bmesh.ops.transform(bm, matrix=Matrix.Translation((x, y, z)) @ Matrix.Diagonal((sx, sy, sz, 1.0)), verts=bm.verts)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    for f in bm.faces:
        f.smooth = False
        nz = f.normal.z
        f.material_index = 1 if nz > 0.62 else 2 if nz > 0.18 else 0
    me = bpy.data.meshes.new(parent.name + "_part")
    bm.to_mesh(me); bm.free()
    for m in CLOUD_MATS:
        me.materials.append(ks.MATS[m])
    o = bpy.data.objects.new(parent.name + "_part", me)
    ks.CURRENT_COLL.objects.link(o)
    o.parent = parent
    return o

BANK_MATS = ("Cloud_Bank", "Cloud_BankTop", "Cloud_BankRim")

def bank_puff(parent, x, y, z, sx, sy, sz, seed):
    """M3b: a soft, flat puff - smooth-shaded icosphere, gently flattened underneath. Thin glowing rim
    only on the steep upper sides (the moonlit edge), tops barely lighter than the body."""
    rng = random.Random(seed)
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=2, radius=0.5)
    for v in bm.verts:
        v.co += Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-0.5, 0.5))) * 0.02
        if v.co.z < 0:
            v.co.z *= 0.35
    bmesh.ops.transform(bm, matrix=Matrix.Translation((x, y, z)) @ Matrix.Diagonal((sx, sy, sz, 1.0)), verts=bm.verts)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    for f in bm.faces:
        f.smooth = True
        nz = f.normal.z
        f.material_index = 1 if nz > 0.55 else 2 if nz > 0.12 else 0
    me = bpy.data.meshes.new(parent.name + "_part")
    bm.to_mesh(me); bm.free()
    for m in BANK_MATS:
        me.materials.append(ks.MATS[m])
    o = bpy.data.objects.new(parent.name + "_part", me)
    ks.CURRENT_COLL.objects.link(o)
    o.parent = parent

def cloud_bank(name, length, width, height, puffs, seed):
    """M3b cloud: a wide, flat bank of overlapping soft puffs (taller in the middle, thin at the ends) so
    banks blend into each other. Origin at the centre (Unity drifts and turns it in place)."""
    root = E(name, mesh_name=name + "_Mesh")
    rng = random.Random(seed)
    for i in range(puffs):
        t = (i + 0.5) / puffs * 2 - 1
        bulge = math.sqrt(max(0.0, 1 - t * t))
        sx = length * rng.uniform(0.30, 0.42)
        sy = width * rng.uniform(0.6, 0.9) * (0.5 + 0.5 * bulge)
        sz = height * rng.uniform(0.7, 1.0) * (0.45 + 0.55 * bulge)
        bank_puff(root, t * length * 0.36, rng.uniform(-0.15, 0.15) * width, sz * 0.1, sx, sy, sz, seed * 31 + i)
    for i in range(max(2, puffs // 3)):                       # low secondary puffs widen the bank sideways
        bank_puff(root, rng.uniform(-0.3, 0.3) * length, rng.choice((-1, 1)) * width * rng.uniform(0.25, 0.4), -height * 0.05,
                  length * 0.3, width * 0.45, height * 0.45, seed * 57 + i)
    return root

def cloud(name, length, width, height, puffs, seed):
    """A cloud = overlapping puffs along an elliptical footprint. Origin at the cloud's centre
    (Unity drifts and turns it in place)."""
    root = E(name, mesh_name=name + "_Mesh")
    rng = random.Random(seed)
    for i in range(puffs):
        t = (i + 0.5) / puffs * 2 - 1                         # -1 .. 1 along the length
        bulge = math.sqrt(max(0.0, 1 - t * t))
        sx = length * rng.uniform(0.28, 0.40)
        sy = width * rng.uniform(0.55, 0.85) * (0.55 + 0.45 * bulge)
        sz = height * rng.uniform(0.65, 1.0) * (0.6 + 0.4 * bulge)
        cloud_blob(root, t * length * 0.36, rng.uniform(-0.12, 0.12) * width, sz * 0.12, sx, sy, sz, seed=seed * 31 + i)
    for i in range(max(1, puffs // 3)):                       # a few smaller puffs on top break the outline
        cloud_blob(root, rng.uniform(-0.25, 0.25) * length, rng.uniform(-0.15, 0.15) * width, height * 0.38,
                   length * 0.2, width * 0.35, height * 0.55, subd=1, seed=seed * 57 + i)
    return root

def fx_data_mote():
    """Small dim cyan data dot (0.12). Origin at its centre."""
    root = E("FX_DataMote", mesh_name="FX_DataMote_Mesh")
    P("ico", root, "Glow_Data", size=(0.12, 0.12, 0.12), subd=1, smooth=False)
    return root

def fx_data_streak():
    """Short line of data (0.75 long): bright head at the FRONT (Unity +Z), fading tail behind.
    Origin at the head, so LookRotation(drift direction) aims it."""
    root = E("FX_DataStreak", mesh_name="FX_DataStreak_Mesh")
    for i, (mname, w) in enumerate((("Glow_DataStreak", 0.04), ("Glow_DataTail", 0.03), ("Glow_DataTail2", 0.022))):
        P("box", root, mname, loc=(0, 0.04 + 0.25 * i + 0.125 - 0.04, 0), size=(w, 0.25, w), bevel=0)   # here -Y = front
    P("ico", root, "Glow_DataStreak", loc=(0, 0.0, 0), size=(0.07, 0.07, 0.07), subd=1, smooth=False)
    return root

def bg_far_island():
    """Faint distant floating island (about 6 x 4, 5 deep): flat top, hanging hex columns, two tiny
    pylons with cyan lights. Low detail, low contrast. Origin at the centre of its top surface."""
    root = E("BG_FarIsland", mesh_name="BG_FarIsland_Mesh")
    P("cyl", root, "Far_Top", loc=(0, 0, -0.2), rot=(0, 0, R(10)), size=(6.0, 4.0, 0.4), segs=7, bevel=0, smooth=False)
    rng = random.Random(5)
    for i in range(16):
        a = rng.uniform(0, 2 * math.pi); d = math.sqrt(rng.random())
        x, y = math.cos(a) * d * 2.5, math.sin(a) * d * 1.6
        depth = 1.2 + (1 - d) * 3.6 + rng.uniform(-0.4, 0.4)
        r = rng.uniform(0.35, 0.6)
        P("cyl", root, "Far_Body", loc=(x, y, -0.4 - depth / 2), rot=(0, 0, R(30)), size=(2 * r, 2 * r, depth), segs=6, bevel=0, smooth=False)
        P("cone", root, "Far_Body", loc=(x, y, -0.4 - depth - 0.3), rot=(math.pi, 0, R(30)), size=(2 * r, 2 * r, 0.6), segs=6, r2=0.2, bevel=0, smooth=False)
    for x, y, h in ((-1.2, 0.4, 1.6), (1.4, -0.5, 1.1)):
        P("box", root, "Far_Body", loc=(x, y, h / 2), size=(0.22, 0.22, h), bevel=0, smooth=False)
        P("ico", root, "Glow_FarLight", loc=(x, y, h + 0.08), size=(0.14, 0.14, 0.14), subd=1, smooth=False)
    return root

def bg_server_spire():
    """Tall slim 'server spire' of the distant computer city (about 10.6 high): hex foot, tapering
    shaft, two rings, a few tiny lit window dots and a beacon. Origin at the foot (ground)."""
    root = E("BG_ServerSpire", mesh_name="BG_ServerSpire_Mesh")
    P("cyl", root, "Far_Body", loc=(0, 0, 0.5), rot=(0, 0, R(30)), size=(1.3, 1.3, 1.0), segs=6, bevel=0, smooth=False, taper=(0.8, 0.8))
    P("box", root, "Far_Body", loc=(0, 0, 5.2), size=(0.6, 0.6, 8.4), bevel=0, smooth=False, taper=(0.45, 0.45))
    for z, w in ((3.6, 0.82), (7.0, 0.6)):
        P("cyl", root, "Far_Top", loc=(0, 0, z), size=(w, w, 0.12), segs=8, bevel=0, smooth=False)
    P("cone", root, "Far_Body", loc=(0, 0, 9.9), size=(0.3, 0.3, 0.9), segs=4, r2=0.1, bevel=0, smooth=False)
    rng = random.Random(9)
    for z in [1.6 + 0.62 * k for k in range(12)]:
        half = 0.3 * (1 - (z - 1.0) / 8.4 * 0.55)
        for side in (-1, 1):
            if rng.random() < 0.55:
                P("box", root, "Glow_FarLight", loc=(side * rng.uniform(-0.12, 0.12), -half - 0.005, z) if side > 0 else (-half - 0.005, rng.uniform(-0.12, 0.12), z),
                  size=(0.07, 0.02, 0.07) if side > 0 else (0.02, 0.07, 0.07), bevel=0, smooth=False)
    P("ico", root, "Glow_FarLight", loc=(0, 0, 10.45), size=(0.16, 0.16, 0.16), subd=1, smooth=False)
    return root

# --------------------------------------------------------------------------- registry and main
MAP_ASSETS = [
    ("Rock_Pillar",  rock_pillar,  "Rocks"),
    ("Rock_Cluster", rock_cluster, "Rocks"),
    ("Rock_Mesa",    rock_mesa,    "Rocks"),
    ("Rock_Broken",  rock_broken,  "Rocks"),
    ("Rock_Pebbles", rock_pebbles, "Rocks"),
    # M2
    ("PathTile_Straight", path_straight,               "Road"),
    ("PathTile_Corner_L", lambda: path_corner("L"),    "Road"),
    ("PathTile_Corner_R", lambda: path_corner("R"),    "Road"),
    ("PathTile_Merge_L",  lambda: path_merge("L"),     "Road"),
    ("PathTile_Merge_R",  lambda: path_merge("R"),     "Road"),
    ("GroundTile_A",      ground_a,                    "Ground"),
    ("GroundTile_B",      ground_b,                    "Ground"),
    ("GroundTile_C",      ground_c,                    "Ground"),
    ("IslandEdge_Straight",   lambda: edge_straight("IslandEdge_Straight", 4),   "Ground"),
    ("IslandEdge_Straight_B", lambda: edge_straight("IslandEdge_Straight_B", 11), "Ground"),
    ("IslandEdge_Corner",     edge_corner,         "Ground"),
    # M5
    ("Platform_Pillar",  platform_pillar,  "Rocks"),
    ("Platform_Cluster", platform_cluster, "Rocks"),
    ("Platform_Mesa",    platform_mesa,    "Rocks"),
    # M5b: dashed rings (replace the v2 solid rings by name; the v2 files are not touched)
    ("FX_EnemyRing",      lambda: dashed_ring("FX_EnemyRing", "EnemyRing_Mesh", 0.26, 8, width=0.026, fill=0.5), "FX"),
    ("FX_EnemyRing_Tank", lambda: dashed_ring("FX_EnemyRing_Tank", "EnemyRing_Tank_Mesh", 0.90, 18), "FX"),
    ("FX_EnemyRing_Boss", lambda: dashed_ring("FX_EnemyRing_Boss", "EnemyRing_Boss_Mesh", 1.50, 28), "FX"),
    # M6
    ("DataVault_Core",     data_vault_core,     "Structures"),
    ("SpawnPortal_Sealed", spawn_portal_sealed, "Structures"),
    # M3
    ("Cloud_Large",    lambda: cloud_bank("Cloud_Large", 12.0, 6.0, 1.1, 9, 3),  "Background"),   # M3b banks
    ("Cloud_Medium",   lambda: cloud_bank("Cloud_Medium", 7.0, 4.0, 0.8, 6, 7),  "Background"),
    ("Cloud_Small",    lambda: cloud_bank("Cloud_Small", 3.6, 2.2, 0.55, 4, 12), "Background"),
    ("FX_DataMote",    fx_data_mote,     "Background"),
    ("FX_DataStreak",  fx_data_streak,   "Background"),
    ("BG_FarIsland",   bg_far_island,    "Background"),
    ("BG_ServerSpire", bg_server_spire,  "Background"),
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
