"""
Kernel Siege - procedural 3D asset builder for Blender 5.x  (ART V2)
====================================================================

V2 COPY of build_kernel_siege_assets.py. Writes ONLY to v2 locations:
    ArtSource/exports_v2/<Towers|Enemies|World|Items|FX>/*.fbx
    ArtSource/previews_v2/*.png
    ArtSource/KernelSiege_Assets_v2.blend
The original script, .blend and Assets/Art/Models FBX files are never touched.
See ArtSource/CHANGELOG_v2.md for what changed and how to swap v2 into Unity.

Builds every 3D model the proposal needs (towers, enemies, vault, board pieces,
FX meshes), saves an editable .blend, renders preview PNGs and exports one FBX
per asset into the Unity project.

Run (from any folder):
    "D:\\unity\\blender.exe" -b --factory-startup --python build_kernel_siege_assets.py
Options after "--":
    --no-render     skip preview renders (faster)
    --only NAME     build/export only assets whose name contains NAME

Conventions (match the Unity scene code):
  * 1 Blender unit = 1 Unity unit (1 path tile = 1 x 1).
  * Parts are modelled facing Blender -Y; finalize() bakes a 180 deg turn so the
    exported front is Blender +Y. Exported Z-up (axis_forward='Y', axis_up='Z') and
    imported with Unity's "Bake Axis Conversion" (set by
    Assets/Editor/KernelSiege/KernelSiegeModelPostprocessor.cs) the front is Unity +Z
    and every node has rotation (0,0,0), so Quaternion.LookRotation aims turrets correctly.
  * Origins sit on the ground (z = 0) except PathTile/GroundTile whose TOP is z = 0.
  * Named empties are exported as plain Transforms for the C# views:
      Towers : TurretPivot, MuzzlePoint (+ Gyro / BarrelSpin for spin animation)
      Enemies: VisualRoot, HealthBarAnchor, LabelAnchor (+ TurretPivot, Crystals)
      Vault  : CoreCrystal, CoreRing, CrystalSlots/Crystal_01..20, CrystalCounterAnchor
      Slot   : BuildAnchor        Portal: SpawnPoint, PortalField
"""

import bpy, bmesh, math, os, sys, random
from mathutils import Vector, Matrix, Euler

# --------------------------------------------------------------------------
# Paths / options
# --------------------------------------------------------------------------
HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.abspath(os.path.join(HERE, "..", ".."))
FBX_ROOT = os.path.join(PROJECT, "ArtSource", "exports_v2")          # v2: outside Assets, Unity does not import
PREVIEW_DIR = os.path.join(PROJECT, "ArtSource", "previews_v2")
BLEND_PATH = os.path.join(PROJECT, "ArtSource", "KernelSiege_Assets_v2.blend")

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
DO_RENDER = "--no-render" not in argv
ONLY = argv[argv.index("--only") + 1] if "--only" in argv else None
AXIS_FWD = argv[argv.index("--fwd") + 1] if "--fwd" in argv else 'Y'
AXIS_UP = argv[argv.index("--up") + 1] if "--up" in argv else 'Z'

R = math.radians
random.seed(7)

# --------------------------------------------------------------------------
# Scene reset
# --------------------------------------------------------------------------
MATS = {}
JOIN_NAMES = {}
NO_JOIN = set()
SCENE = None

def reset_scene():
    """Fresh empty scene + palette. Called per asset so object names stay clean (no .001)."""
    global SCENE
    for m in list(MATS): MATS.pop(m)
    JOIN_NAMES.clear(); NO_JOIN.clear()
    random.seed(7)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    SCENE = bpy.context.scene
    SCENE.unit_settings.system = 'METRIC'
    SCENE.unit_settings.scale_length = 1.0

    # --------------------------------------------------------------------------
    # Materials (one shared palette -> consistent style across all assets)
    # --------------------------------------------------------------------------

    def make_mat(name, color, metal=0.0, rough=0.5, emit=None, strength=0.0, coat=0.0):
        m = bpy.data.materials.new("KS_" + name)
        try:
            m.use_nodes = True
        except Exception:
            pass
        b = m.node_tree.nodes.get("Principled BSDF")
        b.inputs["Base Color"].default_value = (*color, 1.0)
        b.inputs["Metallic"].default_value = metal
        b.inputs["Roughness"].default_value = rough
        if coat:
            b.inputs["Coat Weight"].default_value = coat
            b.inputs["Coat Roughness"].default_value = 0.08
        if emit is not None:
            b.inputs["Emission Color"].default_value = (*emit, 1.0)
            b.inputs["Emission Strength"].default_value = strength
        m.diffuse_color = (*color, 1.0)
        m.metallic = metal
        m.roughness = rough
        MATS[name] = m
        return m

    def glow(name, c, s=3.0):
        make_mat(name, c, 0.0, 0.3, emit=c, strength=s)

    # structure
    make_mat("Hull_Dark",  (0.040, 0.050, 0.075), 0.85, 0.32)
    make_mat("Hull_Mid",   (0.150, 0.180, 0.240), 0.80, 0.30)
    make_mat("Hull_Light", (0.620, 0.660, 0.720), 0.65, 0.28)
    make_mat("Trim",       (0.012, 0.012, 0.016), 0.40, 0.55)
    make_mat("Ground",     (0.022, 0.032, 0.055), 0.10, 0.85)
    make_mat("Path",       (0.065, 0.095, 0.140), 0.45, 0.45)
    make_mat("Rock",       (0.050, 0.060, 0.090), 0.05, 0.80)
    glow("Glow_Cyan",  (0.05, 0.85, 1.00), 3.0)
    glow("Glow_CyanDim", (0.05, 0.85, 1.00), 1.2)
    glow("Glow_White", (0.80, 0.95, 1.00), 4.0)
    make_mat("Crystal", (0.10, 0.90, 1.00), 0.0, 0.05, emit=(0.10, 0.90, 1.00), strength=1.8, coat=1.0)

    # tower identities (colour + silhouette; never colour alone)
    # v2: paint and glow are separate. Glow colours are SATURATED (weak channels near 0) so that a
    # bright emission keeps its hue instead of clipping towards white/yellow (that is what made the
    # v1 Finisher glow look peach, like the gold Guardian). Finisher = clear red-orange.
    TOWER_PAINT = {   # colour, metallic
        "Sentinel": ((0.10, 0.38, 1.00), 0.55),   # FCFS     blue
        "Sniper":   ((0.16, 0.85, 0.26), 0.50),   # SJF      green
        "Finisher": ((0.92, 0.12, 0.03), 0.25),   # SRTF     red-orange (less metallic -> no brown)
        "Guardian": ((1.00, 0.72, 0.12), 0.55),   # Priority gold
    }
    TOWER_GLOW = {    # glow colour, normal strength, bright strength (seams, antenna tips, gyro)
        # rule: weak channel x strength <= ~0.3, otherwise the colour clips to cyan / yellow / white
        "Sentinel": ((0.00, 0.06, 1.00), 3.5, 5.0),   # -> blue        (not cyan)
        "Sniper":   ((0.00, 1.00, 0.04), 3.0, 5.0),   # -> green       (not mint)
        "Finisher": ((1.00, 0.05, 0.00), 3.5, 5.0),   # -> red-orange  (not yellow)
        "Guardian": ((1.00, 0.50, 0.00), 2.2, 3.2),   # -> gold/yellow
        "Carousel": ((1.00, 0.92, 0.78), 3.0, 4.0),   # -> warm ivory white (step 9; the only free colour)
    }
    for k, (c, metal) in TOWER_PAINT.items():
        make_mat("Paint_" + k, c, metal, 0.30, coat=0.6)
    for k, (c, s, sb) in TOWER_GLOW.items():
        glow("Glow_" + k, c, s)
        glow("Glow_" + k + "_Bright", c, sb)       # name contains "Glow": dims when the tower is idle
        glow("Glow_Core_" + k, c, sb)              # <Tower>_Core (step 2); "Glow" -> dimmed when idle
        glow("Glow_Proj_" + k, c, sb + 1.0)        # step 4: per-tower projectile (hue-safe, extra bright)
    make_mat("Hull_Step", (0.36, 0.40, 0.48), 0.6, 0.32)  # lighter upper base step (reads at game size)
    # step 9: Carousel / bomb materials (no purple)
    make_mat("Panel_White",  (0.86, 0.87, 0.90), 0.15, 0.32, coat=0.4)
    make_mat("Wood_Warm",    (0.50, 0.28, 0.12), 0.00, 0.65)
    make_mat("Metal_Silver", (0.86, 0.88, 0.92), 0.35, 0.26, coat=0.5)   # partly metallic: stays bright on the dark board
    make_mat("Gunmetal",     (0.10, 0.11, 0.13), 0.90, 0.30)
    glow("Glow_Carousel_Spark", (1.00, 0.92, 0.78), 8.0)     # step 9b: brighter fuse spark (ivory, hue-safe)
    # step 5: neutral enemy ring - white base + white emission, Unity tints both per enemy (no baked colour)
    make_mat("EnemyRing", (0.92, 0.92, 0.92), 0.0, 0.5, emit=(0.92, 0.92, 0.92), strength=1.5)

    # aliens: glossy dark carapace + per-type glow
    make_mat("Alien_Shell", (0.180, 0.050, 0.270), 0.35, 0.22, coat=1.0)
    make_mat("Alien_Skin",  (0.050, 0.025, 0.080), 0.20, 0.45)
    make_mat("Alien_Bone",  (0.700, 0.660, 0.580), 0.10, 0.40)
    # v2 step 6: lighter purple for enemy top surfaces (reads against the dark board), magenta rim glow
    make_mat("Alien_ShellLight", (0.46, 0.15, 0.68), 0.30, 0.24, coat=1.0)
    glow("Glow_EnemyRim", (1.00, 0.04, 0.80), 3.5)          # -> saturated magenta
    # type accents, hue-safe (weak channel x strength <= ~0.3): v1 acid green / orange / red clipped to yellow/pink
    ENEMY_GLOW = {
        "Scout":   (1.00, 0.10, 0.20),    # salmon pink  (step 6b: enemy family, not the Sniper green)
        "Swarm":   (1.00, 0.80, 0.00),    # yellow
        "Carrier": (1.00, 0.00, 0.60),    # magenta
        "Tank":    (1.00, 0.80, 0.00),    # enemy yellow (step 6b: not the Finisher red-orange)
        "Boss":    (1.00, 0.02, 0.06),    # red
    }
    for k, c in ENEMY_GLOW.items():
        glow("Glow_" + k, c, 3.5)
    glow("Glow_Portal", (0.85, 0.10, 1.00), 3.0)
    glow("Glow_PortalField", (0.55, 0.05, 0.90), 1.5)

# --------------------------------------------------------------------------
# Geometry helpers
# --------------------------------------------------------------------------
CURRENT_COLL = None

def new_collection(name):
    global CURRENT_COLL
    c = bpy.data.collections.new(name)
    SCENE.collection.children.link(c)
    CURRENT_COLL = c
    return c

def E(name, parent=None, loc=(0, 0, 0), mesh_name=None, size=0.1):
    """Empty (exported as a Transform)."""
    o = bpy.data.objects.new(name, None)
    o.empty_display_type = 'PLAIN_AXES'
    o.empty_display_size = size
    CURRENT_COLL.objects.link(o)
    o.parent = parent
    o.location = loc
    JOIN_NAMES[o] = mesh_name or (name + "_Mesh")
    return o

def _torus(bm, R_, r_, seg=32, rseg=12):
    rings = []
    for i in range(seg):
        a = 2 * math.pi * i / seg
        ring = []
        for j in range(rseg):
            b = 2 * math.pi * j / rseg
            x = (R_ + r_ * math.cos(b)) * math.cos(a)
            y = (R_ + r_ * math.cos(b)) * math.sin(a)
            z = r_ * math.sin(b)
            ring.append(bm.verts.new((x, y, z)))
        rings.append(ring)
    for i in range(seg):
        for j in range(rseg):
            a, b = rings[i][j], rings[(i + 1) % seg][j]
            c, d = rings[(i + 1) % seg][(j + 1) % rseg], rings[i][(j + 1) % rseg]
            bm.faces.new((a, b, c, d))

def _gem(bm, n=6, top=0.5, bottom=-0.5, ring_z=-0.1, ring2_z=0.15, r2=0.8):
    """Faceted crystal fitting a unit box (radius 0.5)."""
    lo = bm.verts.new((0, 0, bottom))
    hi = bm.verts.new((0, 0, top))
    r1 = [bm.verts.new((0.5 * math.cos(2 * math.pi * i / n), 0.5 * math.sin(2 * math.pi * i / n), ring_z)) for i in range(n)]
    off = math.pi / n
    r2v = [bm.verts.new((0.5 * r2 * math.cos(2 * math.pi * i / n + off), 0.5 * r2 * math.sin(2 * math.pi * i / n + off), ring2_z)) for i in range(n)]
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((lo, r1[j], r1[i]))
        bm.faces.new((r1[i], r1[j], r2v[i]))
        bm.faces.new((r1[j], r2v[j], r2v[i]))
        bm.faces.new((r2v[i], r2v[j], hi))

def P(kind, parent, mat, loc=(0, 0, 0), rot=(0, 0, 0), size=(1, 1, 1),
      bevel=0.015, seg=2, segs=16, smooth=True, taper=None, shift=None,
      r2=0.0, name=None, join=True, jitter=0.0, **kw):
    """Create a primitive part.
    kind : box | cyl | cone | sphere | ico | torus | gem
    size : full dimensions (x, y, z) of the unit primitive
    taper: (tx, ty) scale of top (z>0) vertices -> wedges / tapered armour
    shift: (dx, dy) offset of top vertices -> sloped / swept shapes
    """
    bm = bmesh.new()
    if kind == "box":
        bmesh.ops.create_cube(bm, size=1.0)
    elif kind == "cyl":
        bmesh.ops.create_cone(bm, cap_ends=True, segments=segs, radius1=0.5, radius2=0.5, depth=1.0)
    elif kind == "cone":
        bmesh.ops.create_cone(bm, cap_ends=True, segments=segs, radius1=0.5, radius2=0.5 * r2, depth=1.0)
    elif kind == "sphere":
        bmesh.ops.create_uvsphere(bm, u_segments=segs, v_segments=max(6, segs // 2), radius=0.5)
    elif kind == "ico":
        bmesh.ops.create_icosphere(bm, subdivisions=kw.get("subd", 2), radius=0.5)
    elif kind == "torus":
        _torus(bm, kw.get("R", 0.5), kw.get("r", 0.05), segs, kw.get("rseg", 10))
    elif kind == "gem":
        _gem(bm, n=kw.get("n", 6))
    else:
        raise ValueError(kind)

    if taper or shift:
        for v in bm.verts:
            if v.co.z > 1e-4:
                if taper:
                    v.co.x *= taper[0]; v.co.y *= taper[1]
                if shift:
                    v.co.x += shift[0]; v.co.y += shift[1]
    if jitter:
        for v in bm.verts:
            v.co += Vector((random.uniform(-1, 1), random.uniform(-1, 1), random.uniform(-1, 1))) * jitter

    M = Matrix.Translation(Vector(loc)) @ Euler(tuple(rot)).to_matrix().to_4x4() @ Matrix.Diagonal((*size, 1.0))
    bmesh.ops.transform(bm, matrix=M, verts=bm.verts)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)

    for f in bm.faces:
        f.smooth = smooth
    if smooth:
        for e in bm.edges:
            if e.is_manifold and e.calc_face_angle(0.0) > R(35):
                e.smooth = False

    nm = name or (parent.name + "_part")
    me = bpy.data.meshes.new(nm)
    bm.to_mesh(me)
    bm.free()
    me.materials.append(MATS[mat])
    o = bpy.data.objects.new(nm, me)
    CURRENT_COLL.objects.link(o)
    o.parent = parent

    if bevel and smooth and kind not in ("sphere", "torus", "gem"):
        b = o.modifiers.new("Bevel", 'BEVEL')
        b.width = bevel
        b.segments = seg
        b.limit_method = 'ANGLE'
        b.angle_limit = R(35)
        b.harden_normals = True
        b.miter_outer = 'MITER_ARC'
    if not join:
        NO_JOIN.add(o)
    return o

def ring_of(n, radius, start=0.0):
    for i in range(n):
        a = start + 2 * math.pi * i / n
        yield i, a, math.cos(a) * radius, math.sin(a) * radius

# --------------------------------------------------------------------------
# Finalise: apply modifiers and join parts per parent empty
# --------------------------------------------------------------------------
def descendants(o):
    out = [o]
    for c in o.children:
        out += descendants(c)
    return out

def bake_modifiers(o):
    dg = bpy.context.evaluated_depsgraph_get()
    ev = o.evaluated_get(dg)
    me = bpy.data.meshes.new_from_object(ev, preserve_all_data_layers=True, depsgraph=dg)
    old = o.data
    o.modifiers.clear()
    o.data = me
    me.name = old.name
    if old.users == 0:
        bpy.data.meshes.remove(old)

def finalize(root):
    empties = [o for o in descendants(root) if o.type == 'EMPTY']
    for emp in empties:
        parts = [c for c in emp.children if c.type == 'MESH' and c not in NO_JOIN]
        for c in [c for c in emp.children if c.type == 'MESH']:
            bake_modifiers(c)
        if not parts:
            continue
        for o in bpy.context.view_layer.objects:
            o.select_set(False)
        for p in parts:
            p.select_set(True)
        bpy.context.view_layer.objects.active = parts[0]
        if len(parts) > 1:
            bpy.ops.object.join()
        j = bpy.context.view_layer.objects.active
        j.name = JOIN_NAMES.get(emp, emp.name + "_Mesh")
        j.data.name = j.name
    # v2: separate objects (cores, pips, crystals) get their pivot at their own centre, so Unity can
    # pulse/scale/hide one in place. The geometry does not move.
    for o in descendants(root):
        if o.type == 'MESH' and o in NO_JOIN and len(o.data.vertices):
            vs = [v.co for v in o.data.vertices]
            c = Vector((sum(v.x for v in vs), sum(v.y for v in vs), sum(v.z for v in vs))) / len(vs)
            o.data.transform(Matrix.Translation(-c))
            o.location = o.location + c
    # Turn the finished model 180 deg so its front (modelled at -Y) ends up at +Y,
    # which Unity imports as +Z (forward). Baked into vertices/locations: no node rotations.
    flip = Matrix.Rotation(math.pi, 4, 'Z')
    for o in descendants(root):
        if o is not root:
            o.location = flip @ o.location
        if o.type == 'MESH':
            o.data.transform(flip)
    for o in bpy.context.view_layer.objects:
        o.select_set(False)

# ---- v2 tower helpers -----------------------------------------------------
def scale_group(pivot, s):
    """Uniformly scale everything under an empty about the empty's origin.
    Used to make turrets read better from the far isometric game camera; the pivot itself
    (rotation point) does not move, and child empties (MuzzlePoint, BarrelSpin) scale with it."""
    m = Matrix.Scale(s, 4)
    for o in descendants(pivot):
        if o is pivot:
            continue
        o.location = o.location * s
        if o.type == 'MESH':
            o.data.transform(m)

def antenna(parent, x, y, z, h, bright, tip=0.07):
    P("cyl", parent, "Trim", loc=(x, y, z + h / 2), size=(0.03, 0.03, h), segs=6, bevel=0)
    P("cyl", parent, "Hull_Mid", loc=(x, y, z + 0.015), size=(0.07, 0.07, 0.03), segs=8, bevel=0.004)
    P("sphere", parent, bright, loc=(x, y, z + h + 0.02), size=(tip, tip, tip), segs=12)

def vent(parent, x, y, z, length, n=3, step=0.045):
    for i in range(n):
        P("box", parent, "Trim", loc=(x, y + (i - (n - 1) / 2) * step, z), size=(length, 0.02, 0.014), bevel=0)

# --------------------------------------------------------------------------
# TOWERS  (each tower = one CPU; identical footprint, different silhouette)
# v2 (bold pass): tall stepped hex base with a light upper step and a thick bright seam,
# one strong silhouette per tower (Sentinel wide/boxy, Sniper tall/thin, Finisher big gatling,
# Guardian big crown), bright saturated glow on seams and antenna tips.
# --------------------------------------------------------------------------
BASE_TOP = 0.45

def tower_base(root, key, column_top):
    bright = "Glow_" + key + "_Bright"
    base = E("Base", root, mesh_name="Base_Mesh")
    # step 1: wide dark hex plinth (corner radius 0.71 -> inside the 1.5 tower slot)
    P("cyl", base, "Hull_Dark", loc=(0, 0, 0.07), size=(1.42, 1.42, 0.14), segs=6, bevel=0.03)
    # thick bright seam between the steps (sticks out past the upper step -> a coloured ring from above)
    P("cyl", base, bright, loc=(0, 0, 0.17), size=(1.36, 1.36, 0.06), segs=6, bevel=0.01)
    # step 2: taller, lighter hex step
    P("cyl", base, "Hull_Step", loc=(0, 0, 0.31), size=(1.1, 1.1, 0.22), segs=6, bevel=0.03, taper=(0.9, 0.9))
    P("cyl", base, "Trim", loc=(0, 0, 0.435), size=(0.94, 0.94, 0.03), segs=6, bevel=0.008)
    # buttresses
    for i, a, x, y in ring_of(3, 0.32, R(90)):
        P("box", base, "Hull_Dark", loc=(x, y, BASE_TOP + 0.13), rot=(0, 0, a),
          size=(0.3, 0.15, 0.26), taper=(0.35, 0.8), bevel=0.02)
        P("box", base, bright, loc=(x * 1.04, y * 1.04, BASE_TOP + 0.09), rot=(0, 0, a), size=(0.16, 0.16, 0.025), bevel=0)
    # column
    h = max(0.06, column_top - BASE_TOP)
    P("cyl", base, "Hull_Mid", loc=(0, 0, BASE_TOP + h / 2), size=(0.42, 0.42, h), segs=20, bevel=0.02)
    P("cyl", base, "Trim", loc=(0, 0, column_top - 0.03), size=(0.5, 0.5, 0.06), segs=20, bevel=0.015)
    return base

def tower_sentinel():
    """FCFS - WIDE and BOXY: a heavy armoured block with widely spaced twin cannons."""
    k = "Sentinel"; paint = "Paint_" + k; g = "Glow_" + k; gb = g + "_Bright"
    root = E("Tower_Sentinel", mesh_name="Base_Mesh")
    tower_base(root, k, 0.78)
    pv = E("TurretPivot", root, (0, 0, 0.8), mesh_name="Turret")
    P("box", pv, paint, loc=(0, 0.04, 0.22), size=(0.94, 0.86, 0.44), taper=(0.93, 0.9), bevel=0.05, seg=3)
    for s in (-1, 1):   # side armour blocks make the outline wide and square
        P("box", pv, "Hull_Dark", loc=(s * 0.53, 0.06, 0.2), size=(0.14, 0.76, 0.38), taper=(0.8, 0.9), bevel=0.025)
        P("box", pv, gb, loc=(s * 0.605, 0.06, 0.22), size=(0.012, 0.5, 0.06), bevel=0)
    P("box", pv, "Hull_Dark", loc=(0, -0.42, 0.21), size=(0.74, 0.14, 0.32), taper=(0.92, 0.75), bevel=0.03)
    for s in (-1, 1):   # twin cannons, wide apart
        x = s * 0.21
        P("cyl", pv, "Hull_Mid", loc=(x, -0.74, 0.21), rot=(R(90), 0, 0), size=(0.16, 0.16, 0.62), segs=16, bevel=0.012)
        P("cyl", pv, "Trim", loc=(x, -1.02, 0.21), rot=(R(90), 0, 0), size=(0.21, 0.21, 0.14), segs=8, bevel=0.014)
        P("cyl", pv, g, loc=(x, -0.6, 0.21), rot=(R(90), 0, 0), size=(0.175, 0.175, 0.035), segs=16, bevel=0)
        P("cyl", pv, gb, loc=(x, -1.093, 0.21), rot=(R(90), 0, 0), size=(0.1, 0.1, 0.012), segs=12, bevel=0)
    for i in range(4):  # FIFO queue lights on the back
        P("box", pv, gb if i == 0 else "Glow_CyanDim", loc=(-0.27 + i * 0.18, 0.47, 0.3), size=(0.12, 0.03, 0.09), bevel=0.008)
    P("box", pv, "Hull_Dark", loc=(0, 0.1, 0.45), size=(0.46, 0.4, 0.05), bevel=0.012)          # core frame
    P("box", pv, "Glow_Core_" + k, loc=(0, 0.1, 0.47), size=(0.36, 0.3, 0.05), bevel=0.01,
      name="Sentinel_Core", join=False)                                                        # step 2 core
    P("sphere", pv, "Glow_Cyan", loc=(0, -0.26, 0.44), size=(0.13, 0.13, 0.09), segs=16)
    vent(pv, 0.0, -0.02, 0.442, 0.3)
    antenna(pv, -0.32, 0.32, 0.44, 0.32, gb)
    antenna(pv, 0.32, 0.32, 0.44, 0.2, gb, tip=0.06)
    E("MuzzlePoint", pv, (0, -1.1, 0.21))
    scale_group(pv, 1.12)
    return root

def tower_sniper():
    """SJF - TALL and THIN: a needle mast with a slim rail gun on top."""
    k = "Sniper"; paint = "Paint_" + k; g = "Glow_" + k; gb = g + "_Bright"
    root = E("Tower_Sniper", mesh_name="Base_Mesh")
    base = tower_base(root, k, BASE_TOP + 0.06)
    top = 1.42
    P("cyl", base, "Hull_Dark", loc=(0, 0, (BASE_TOP + top) / 2), size=(0.15, 0.15, top - BASE_TOP), segs=12, bevel=0.01, taper=(0.75, 0.75))
    for z in (0.72, 1.26):
        P("cyl", base, gb, loc=(0, 0, z), size=(0.2, 0.2, 0.03), segs=16, bevel=0)
    P("cyl", base, "Glow_Core_" + k, loc=(0, 0, 0.99), size=(0.28, 0.28, 0.48), segs=16, bevel=0.012,
      name="Sniper_Core", join=False)                                                          # step 2 core: fat energy cell
    for i, a, x, y in ring_of(3, 0.19, R(90)):          # cage struts outside the core cell
        P("box", base, "Hull_Mid", loc=(x, y, 0.85), rot=(0, 0, a), size=(0.045, 0.05, 0.8), taper=(0.5, 0.5), bevel=0.008)
    pv = E("TurretPivot", root, (0, 0, top), mesh_name="Turret")
    P("cyl", pv, "Trim", loc=(0, 0, -0.01), size=(0.24, 0.24, 0.06), segs=16, bevel=0.01)
    P("box", pv, paint, loc=(0, 0.08, 0.11), size=(0.26, 0.6, 0.22), taper=(0.7, 0.85), bevel=0.05, seg=3)
    P("box", pv, "Hull_Dark", loc=(0, 0.42, 0.11), size=(0.24, 0.2, 0.2), taper=(0.85, 0.85), bevel=0.03)
    for s in (-1, 1):   # long slim rail
        P("box", pv, "Hull_Mid", loc=(s * 0.05, -0.86, 0.11), size=(0.045, 1.3, 0.08), bevel=0.01)
    P("box", pv, gb, loc=(0, -0.86, 0.11), size=(0.045, 1.24, 0.035), bevel=0)
    P("box", pv, "Trim", loc=(0, -1.5, 0.11), size=(0.18, 0.09, 0.13), bevel=0.015)
    P("box", pv, "Trim", loc=(0, -0.3, 0.11), size=(0.17, 0.09, 0.13), bevel=0.012)
    P("cyl", pv, "Trim", loc=(0, -0.1, 0.24), rot=(R(90), 0, 0), size=(0.1, 0.1, 0.34), segs=12, bevel=0.008)
    P("sphere", pv, gb, loc=(0, -0.27, 0.24), size=(0.08, 0.035, 0.08), segs=12)
    for s in (-1, 1):
        P("box", pv, paint, loc=(s * 0.17, 0.32, 0.12), rot=(0, 0, s * R(-12)), size=(0.035, 0.32, 0.11), taper=(1, 0.5), shift=(0, 0.06), bevel=0.01)
    antenna(pv, 0.07, 0.46, 0.2, 0.04, gb, tip=0.045)     # short stub: model height <= 1.75 (in game <= 2.0)
    E("MuzzlePoint", pv, (0, -1.55, 0.11))
    scale_group(pv, 1.1)
    return root

def tower_finisher():
    """SRTF - BIG GATLING: a red-orange ball turret with an oversized rotating barrel cluster."""
    k = "Finisher"; paint = "Paint_" + k; g = "Glow_" + k; gb = g + "_Bright"
    root = E("Tower_Finisher", mesh_name="Base_Mesh")
    base = tower_base(root, k, 0.72)
    gy = E("Gyro", root, (0, 0, 0.6), mesh_name="Gyro_Mesh")      # spins in Unity (preemption)
    P("torus", gy, gb, size=(1, 1, 1), R=0.42, r=0.03, segs=40, rseg=8)
    P("torus", gy, "Hull_Mid", rot=(R(20), 0, 0), R=0.49, r=0.02, segs=40, rseg=8)
    for i, a, x, y in ring_of(4, 0.42):
        P("sphere", gy, "Hull_Light", loc=(x, y, 0), size=(0.08, 0.08, 0.08), segs=12)
    pv = E("TurretPivot", root, (0, 0, 0.78), mesh_name="Turret")
    P("sphere", pv, paint, loc=(0, 0.08, 0.2), size=(0.58, 0.62, 0.46), segs=28)
    P("cyl", pv, "Trim", loc=(0, 0.06, 0.03), size=(0.5, 0.5, 0.07), segs=24, bevel=0.012)
    for s in (-1, 1):
        P("cyl", pv, "Hull_Dark", loc=(s * 0.31, 0.08, 0.2), rot=(0, R(90), 0), size=(0.26, 0.26, 0.13), segs=20, bevel=0.015)
        P("cyl", pv, gb, loc=(s * 0.38, 0.08, 0.2), rot=(0, R(90), 0), size=(0.15, 0.15, 0.015), segs=20, bevel=0)
    P("cyl", pv, "Hull_Dark", loc=(0, 0.12, 0.405), size=(0.38, 0.38, 0.05), segs=24, bevel=0.01)      # reactor frame
    P("cyl", pv, "Glow_Core_" + k, loc=(0, 0.12, 0.43), size=(0.3, 0.3, 0.06), segs=24, bevel=0.01,
      name="Finisher_Core", join=False)                                                      # step 2 core: reactor on top
    for s in (-1, 1):
        antenna(pv, s * 0.13, 0.32, 0.33, 0.2, gb, tip=0.06)
    # oversized gatling
    P("cyl", pv, "Hull_Dark", loc=(0, -0.3, 0.2), rot=(R(90), 0, 0), size=(0.46, 0.46, 0.24), segs=24, bevel=0.025)
    sp = E("BarrelSpin", pv, (0, -0.42, 0.2), mesh_name="Barrels")
    for i, a, x, z in ring_of(6, 0.135):
        P("cyl", sp, "Hull_Mid", loc=(x, -0.39, z), rot=(R(90), 0, 0), size=(0.095, 0.095, 0.8), segs=10, bevel=0.007)
    P("cyl", sp, "Trim", loc=(0, -0.12, 0), rot=(R(90), 0, 0), size=(0.42, 0.42, 0.05), segs=24, bevel=0.01)
    P("cyl", sp, "Trim", loc=(0, -0.7, 0), rot=(R(90), 0, 0), size=(0.4, 0.4, 0.05), segs=24, bevel=0.01)
    P("cyl", sp, gb, loc=(0, -0.76, 0), rot=(R(90), 0, 0), size=(0.11, 0.11, 0.07), segs=12, bevel=0)
    E("MuzzlePoint", pv, (0, -1.22, 0.2))
    scale_group(pv, 1.1)
    return root

def tower_guardian():
    """Priority - BIG CROWN: a gold shield dome under a tall three-fin crown and crystal."""
    k = "Guardian"; paint = "Paint_" + k; g = "Glow_" + k; gb = g + "_Bright"
    root = E("Tower_Guardian", mesh_name="Base_Mesh")
    base = tower_base(root, k, 0.72)
    for i, a, x, y in ring_of(4, 0.56, R(45)):
        P("box", base, "Hull_Light", loc=(x, y, 0.58), rot=(0, 0, a), size=(0.1, 0.22, 0.44), taper=(0.6, 0.5), shift=(-x * 0.12, -y * 0.12), bevel=0.015)
        P("box", base, gb, loc=(x * 1.07, y * 1.07, 0.56), rot=(0, 0, a), size=(0.02, 0.05, 0.26), bevel=0)
    pv = E("TurretPivot", root, (0, 0, 0.76), mesh_name="Turret")
    P("torus", pv, "Hull_Dark", loc=(0, 0, 0.05), R=0.36, r=0.06, segs=32, rseg=10)
    P("sphere", pv, paint, loc=(0, 0, 0.08), size=(0.74, 0.74, 0.6), segs=32)
    P("torus", pv, gb, loc=(0, 0, 0.16), R=0.37, r=0.02, segs=40, rseg=6)
    P("box", pv, "Hull_Light", loc=(0, -0.37, 0.16), rot=(R(-12), 0, 0), size=(0.58, 0.07, 0.36), taper=(0.75, 1), bevel=0.025)
    P("box", pv, gb, loc=(0, -0.41, 0.2), rot=(R(-12), 0, 0), size=(0.36, 0.012, 0.035), bevel=0)
    P("cyl", pv, "Hull_Mid", loc=(0, -0.57, 0.24), rot=(R(90), 0, 0), size=(0.2, 0.2, 0.42), segs=16, bevel=0.014)
    P("cone", pv, "Trim", loc=(0, -0.82, 0.24), rot=(R(90), 0, 0), size=(0.25, 0.25, 0.13), r2=0.55, segs=16, bevel=0.01)
    P("sphere", pv, gb, loc=(0, -0.87, 0.24), size=(0.12, 0.12, 0.12), segs=16)
    # big crown: three tall gold fins + a large crystal with a bright halo
    for i, a, x, y in ring_of(3, 0.2, R(90)):
        P("box", pv, paint, loc=(x * 1.1, y * 1.1 + 0.08, 0.6), rot=(0, 0, a), size=(0.1, 0.22, 0.56), taper=(0.35, 0.25), shift=(x * 0.18, y * 0.18), bevel=0.012)
        P("sphere", pv, gb, loc=(x * 1.28, y * 1.28 + 0.08, 0.885), size=(0.065, 0.065, 0.065), segs=10)   # on the fin tip
    P("sphere", pv, "Glow_Core_" + k, loc=(0, 0.08, 0.43), size=(0.3, 0.3, 0.3), segs=20,
      name="Guardian_Core", join=False)                                                        # step 2 core
    P("gem", pv, "Crystal", loc=(0, 0.08, 0.72), size=(0.22, 0.22, 0.46), smooth=False)
    P("torus", pv, gb, loc=(0, 0.08, 0.66), R=0.2, r=0.018, segs=32, rseg=6)
    E("MuzzlePoint", pv, (0, -0.93, 0.24))
    scale_group(pv, 1.1)
    return root

def bomb(parent, loc, d, spark=True, glow_band=False):
    """Round bomb: dark gunmetal casing, a metal band (glowing ivory on live bombs), fuse cap and spark."""
    x, y, z = loc
    P("sphere", parent, "Gunmetal", loc=loc, size=(d, d, d), segs=20)
    P("torus", parent, "Glow_Carousel" if glow_band else "Metal_Silver", loc=loc, R=d * 0.5, r=d * (0.08 if glow_band else 0.065), segs=28, rseg=6)
    P("cyl", parent, "Metal_Silver", loc=(x, y, z + d * 0.5), size=(d * 0.3, d * 0.3, d * 0.16), segs=10, bevel=0.004)
    if spark:
        P("cyl", parent, "Trim", loc=(x, y, z + d * 0.62), size=(d * 0.06, d * 0.06, d * 0.12), segs=6, bevel=0)    # fuse
        P("ico", parent, "Glow_Carousel_Spark", loc=(x, y, z + d * 0.74), size=(d * 0.3, d * 0.3, d * 0.3), subd=1, smooth=False)

def tower_carousel():
    """Round Robin - THE BOMBER: a squat white-and-wood carousel drum on the shared stepped base,
    a ring of big bombs on a turning deck (the circular ready queue), five quantum pips and a small
    bombardier robot throwing a bomb. Seam/core colour: warm ivory (no other tower, enemy or UI uses it)."""
    k = "Carousel"; g = "Glow_" + k; gb = g + "_Bright"
    root = E("Tower_Carousel", mesh_name="Base_Mesh")
    base = tower_base(root, k, BASE_TOP + 0.06)
    oct_ = (0, 0, R(22.5))                      # octagon with one face pointing to the front
    # drum: white panels, silver rims, warm wooden slats
    P("cyl", base, "Panel_White", loc=(0, 0, 0.62), rot=oct_, size=(0.92, 0.92, 0.28), segs=8, bevel=0.025)
    P("cyl", base, "Metal_Silver", loc=(0, 0, 0.495), rot=oct_, size=(0.99, 0.99, 0.05), segs=8, bevel=0.01)
    P("cyl", base, "Metal_Silver", loc=(0, 0, 0.765), rot=oct_, size=(0.99, 0.99, 0.05), segs=8, bevel=0.01)
    apothem = 0.46 * math.cos(R(22.5))
    for i, a, x, y in ring_of(8, 1.0, 0.0):
        if abs(a - R(270)) < 0.01:             # front face: pip panel instead of slats
            continue
        for o in (-0.085, 0.0, 0.085):
            tx, ty = -math.sin(a) * o, math.cos(a) * o
            P("box", base, "Wood_Warm", loc=(x * (apothem + 0.012) + tx, y * (apothem + 0.012) + ty, 0.675), rot=(0, 0, a),
              size=(0.024, 0.07, 0.15), bevel=0.004)
    # glowing core band around the drum (visible from every side)
    P("cyl", base, "Glow_Core_" + k, loc=(0, 0, 0.555), rot=oct_, size=(0.955, 0.955, 0.05), segs=8, bevel=0.006,
      name="Carousel_Core", join=False)
    # time-quantum pips on the front face
    P("box", base, "Trim", loc=(0, -(apothem + 0.008), 0.675), size=(0.32, 0.02, 0.11), bevel=0.01)
    for i in range(5):
        P("sphere", base, gb, loc=(-0.12 + i * 0.06, -(apothem + 0.025), 0.675), size=(0.045, 0.03, 0.045), segs=10,
          name="Pip_%d" % (i + 1), join=False)

    pv = E("TurretPivot", root, (0, 0, 0.795), mesh_name="Turret")
    P("cyl", pv, "Metal_Silver", loc=(0, 0, 0.03), size=(0.9, 0.9, 0.06), segs=32, bevel=0.012)
    P("cyl", pv, "Wood_Warm", loc=(0, 0, 0.068), size=(0.82, 0.82, 0.02), segs=32, bevel=0.004)      # wooden deck
    # bomb rack: 4 big bombs in a ring (the circular ready queue)
    for i, a, x, y in ring_of(4, 0.31, R(45)):
        P("torus", pv, "Metal_Silver", loc=(x, y, 0.09), R=0.085, r=0.016, segs=20, rseg=6)
        bomb(pv, (x, y, 0.175), 0.19, spark=False)
    # the bombardier IS the launcher (step 9b): a cute, chunky robot facing the front (-Y) -
    # big head, two big glowing eyes, chunky body, big throwing arm and a big bomb
    bx, by = 0.0, 0.03
    for s in (-1, 1):
        P("box", pv, "Gunmetal", loc=(bx + s * 0.07, by - 0.015, 0.1), size=(0.09, 0.12, 0.06), bevel=0.018)   # feet
        P("cyl", pv, "Panel_White", loc=(bx + s * 0.07, by, 0.15), size=(0.08, 0.08, 0.07), segs=10, bevel=0.008)
    P("box", pv, "Panel_White", loc=(bx, by, 0.27), size=(0.3, 0.22, 0.2), taper=(0.9, 0.88), bevel=0.06, seg=3)  # body
    P("box", pv, "Metal_Silver", loc=(bx, by, 0.185), size=(0.31, 0.23, 0.04), bevel=0.012)                       # belt
    P("box", pv, gb, loc=(bx, by - 0.113, 0.28), size=(0.09, 0.012, 0.05), bevel=0)                               # chest light
    P("box", pv, "Wood_Warm", loc=(bx, by + 0.13, 0.28), size=(0.18, 0.06, 0.16), bevel=0.015)                    # backpack
    P("sphere", pv, "Panel_White", loc=(bx, by, 0.5), size=(0.28, 0.26, 0.24), segs=20)                           # big head
    P("box", pv, "Trim", loc=(bx, by - 0.108, 0.505), size=(0.19, 0.03, 0.09), bevel=0.02)                        # face plate
    for s in (-1, 1):
        P("sphere", pv, gb, loc=(bx + s * 0.045, by - 0.125, 0.51), size=(0.055, 0.03, 0.055), segs=12)          # eyes
        P("cyl", pv, "Metal_Silver", loc=(bx + s * 0.14, by, 0.51), rot=(0, R(90), 0), size=(0.06, 0.06, 0.03), segs=10)
    P("cyl", pv, "Trim", loc=(bx, by, 0.66), size=(0.015, 0.015, 0.06), segs=6, bevel=0)
    P("sphere", pv, gb, loc=(bx, by, 0.695), size=(0.04, 0.04, 0.04), segs=8)                                   # antenna bulb
    # left arm (robot's left = +X when facing -Y), resting forward
    P("sphere", pv, "Metal_Silver", loc=(bx + 0.17, by, 0.33), size=(0.1, 0.1, 0.1), segs=10)
    for a_, b_, w in ((Vector((bx + 0.17, by, 0.33)), Vector((bx + 0.2, by - 0.05, 0.23)), 0.08),):
        d = b_ - a_
        P("cyl", pv, "Panel_White", loc=(a_ + b_) / 2, rot=d.to_track_quat('Z', 'Y').to_euler(), size=(w, w, d.length), segs=8, bevel=0.006)
    P("sphere", pv, "Panel_White", loc=(bx + 0.2, by - 0.05, 0.22), size=(0.09, 0.09, 0.09), segs=10)
    # throwing arm on his RIGHT (robot's right = -X when facing -Y): separate child, pivot at the shoulder
    arm = E("ThrowArm", pv, (bx - 0.17, by, 0.33), mesh_name="ThrowArm_Mesh")
    P("sphere", arm, "Metal_Silver", size=(0.11, 0.11, 0.11), segs=12)                                          # shoulder pad
    for a_, b_, w in ((Vector((0, 0, 0)), Vector((-0.05, 0.03, 0.13)), 0.085), (Vector((-0.05, 0.03, 0.13)), Vector((-0.07, 0.05, 0.24)), 0.08)):
        d = b_ - a_
        P("cyl", arm, "Panel_White", loc=(a_ + b_) / 2, rot=d.to_track_quat('Z', 'Y').to_euler(), size=(w, w, d.length), segs=8, bevel=0.006)
    P("sphere", arm, "Panel_White", loc=(-0.07, 0.05, 0.25), size=(0.1, 0.1, 0.1), segs=10)                     # hand
    bomb(arm, (-0.07, 0.05, 0.38), 0.24, glow_band=True)                                                        # the live bomb
    E("MuzzlePoint", arm, (-0.07, 0.05, 0.38))                                                                  # at the held bomb
    return root

def fx_enemy_ring():
    """Neutral ring under an enemy, tinted per enemy in Unity. 0.26 across: enemies on one tile stand
    0.27 apart (KernelSiegeBoard.EnemyPosition), so neighbouring rings never overlap. Origin: ground centre."""
    root = E("FX_EnemyRing", mesh_name="EnemyRing_Mesh")
    P("torus", root, "EnemyRing", loc=(0, 0, 0.008), size=(1, 1, 0.35), R=0.112, r=0.018, segs=48, rseg=8)
    return root

def _ring(name, outer):
    """Same thin band (0.036) for every enemy ring; only the diameter changes."""
    root = E(name, mesh_name=name.replace("FX_", "") + "_Mesh")
    P("torus", root, "EnemyRing", loc=(0, 0, 0.008), size=(1, 1, 0.35), R=outer / 2 - 0.018, r=0.018, segs=72, rseg=8)
    return root

def fx_enemy_ring_tank():
    """Step 5b: ring for the Tank (0.82 wide), 0.90 across - visible around the hull."""
    return _ring("FX_EnemyRing_Tank", 0.90)

def fx_enemy_ring_boss():
    """Step 5b: ring for the Boss (1.45 wide), 1.50 across - visible under the body, inside the feet."""
    return _ring("FX_EnemyRing_Boss", 1.50)

# ---- step 4: per-tower projectiles (front = -Y before the flip -> Unity +Z; origin at the centre,
#      so KernelSiegeBoard/BoltFx can fly them muzzle -> target with LookRotation, like FX_Bolt)
def fx_bolt_sentinel():
    """FCFS: two parallel blue bolts (the twin cannons)."""
    root = E("FX_Bolt_Sentinel", mesh_name="Bolt_Sentinel_Mesh")
    for s in (-1, 1):
        P("sphere", root, "Glow_Proj_Sentinel", loc=(s * 0.1, 0, 0), size=(0.09, 0.38, 0.09), segs=14)
        P("sphere", root, "Glow_White", loc=(s * 0.1, -0.05, 0), size=(0.045, 0.26, 0.045), segs=10)
    return root

def fx_beam_sniper():
    """SJF: a thin green beam segment with a bright tip."""
    root = E("FX_Beam_Sniper", mesh_name="Beam_Sniper_Mesh")
    P("cyl", root, "Glow_Proj_Sniper", rot=(R(90), 0, 0), size=(0.05, 0.05, 0.9), segs=10, bevel=0)
    P("cone", root, "Glow_Proj_Sniper", loc=(0, -0.5, 0), rot=(R(90), 0, 0), size=(0.05, 0.05, 0.1), r2=0.0, segs=10, bevel=0)
    P("sphere", root, "Glow_White", loc=(0, -0.47, 0), size=(0.08, 0.08, 0.08), segs=12)
    return root

def fx_tracer_finisher():
    """SRTF: a small red-orange tracer - hot head, tapering tail."""
    root = E("FX_Tracer_Finisher", mesh_name="Tracer_Finisher_Mesh")
    P("sphere", root, "Glow_Proj_Finisher", loc=(0, -0.12, 0), size=(0.1, 0.12, 0.1), segs=14)
    P("sphere", root, "Glow_White", loc=(0, -0.155, 0), size=(0.05, 0.05, 0.05), segs=10)
    P("cone", root, "Glow_Proj_Finisher", loc=(0, 0.06, 0), rot=(R(-90), 0, 0), size=(0.08, 0.08, 0.3), r2=0.0, segs=12, bevel=0)
    return root

def fx_shard_guardian():
    """Priority: a faceted gold crystal shard (the crown's crystal, in gold) with two trailing chips."""
    root = E("FX_Shard_Guardian", mesh_name="Shard_Guardian_Mesh")
    P("gem", root, "Glow_Proj_Guardian", rot=(R(90), 0, 0), size=(0.13, 0.13, 0.36), smooth=False, n=6)
    for s in (-1, 1):
        P("gem", root, "Glow_Proj_Guardian", loc=(s * 0.07, 0.2, 0.0), rot=(R(90), 0, s * R(10)), size=(0.05, 0.05, 0.12), smooth=False, n=5)
    return root

def fx_bomb():
    """Carousel projectile: a big round gunmetal bomb, white band, ivory fuse spark. Hits ONE enemy, no splash."""
    root = E("FX_Bomb", mesh_name="Bomb_Mesh")
    bomb(root, (0, 0, 0), 0.3, glow_band=True)          # step 9b: glowing ivory band + bright spark, visible in flight
    return root

# --------------------------------------------------------------------------
# ENEMIES  (alien processes; front = -Y; HP = burst, crystals = priority)
# --------------------------------------------------------------------------
def enemy_root(name, hover, bar_z):
    root = E(name, mesh_name="Shadow")
    vr = E("VisualRoot", root, (0, 0, hover), mesh_name="Body")
    E("HealthBarAnchor", root, (0, 0, bar_z))
    E("LabelAnchor", root, (0, 0, bar_z + 0.15))
    return root, vr

def crystals(parent, loc, count, size, radius, halo=None, halo_r=0.0):
    """Crystals group (shown when priority > 0) with every crystal as its own child Crystal_1..N."""
    cr = E("Crystals", parent, loc, mesh_name="CrystalHalo")
    if halo:
        P("torus", cr, halo, R=halo_r, r=0.014, segs=32, rseg=6)
    for i, a, x, y in ring_of(count, radius if count > 1 else 0.0, R(90)):
        P("gem", cr, "Crystal", loc=(x, y, 0.0), rot=(R(8) * math.cos(a), R(8) * math.sin(a), a), size=size,
          smooth=False, name="Crystal_%d" % (i + 1), join=False)
    return cr

# v2 step 6: every enemy readable at game-camera size: lighter top shells, exaggerated
# signature parts (wings / guns / cargo / cannon / spikes) and brighter hue-safe glows.
# Size still follows HP: Swarm < Scout < Carrier < Tank < Boss. Widths: small enemies <= 0.6.
def enemy_swarm():
    """HP 1 - an insect drone with big pale wings and bright yellow eyes. Width ~0.50."""
    g = "Glow_Swarm"
    root, vr = enemy_root("Enemy_Swarm", 0.32, 0.66)
    P("sphere", vr, "Alien_ShellLight", loc=(0, -0.04, 0.0), size=(0.24, 0.24, 0.2), segs=20)
    P("sphere", vr, "Alien_Shell", loc=(0, 0.15, -0.02), size=(0.18, 0.24, 0.16), segs=16)
    P("box", vr, g, loc=(0, 0.15, 0.06), size=(0.13, 0.035, 0.02), bevel=0)               # glowing stripe
    P("box", vr, g, loc=(0, 0.21, 0.045), size=(0.1, 0.03, 0.02), bevel=0)
    for s in (-1, 1):
        P("sphere", vr, g, loc=(s * 0.065, -0.14, 0.035), size=(0.075, 0.06, 0.07), segs=12)   # big eyes
        for t, ang in ((0, 22), (1, -12)):                                                 # pale wings
            P("sphere", vr, "Alien_Bone", loc=(s * 0.152, -0.01 + t * 0.08, 0.1),
              rot=(0, -s * R(18), s * R(ang)), size=(0.21, 0.085, 0.01), segs=12)
        for t in (-0.06, 0.07):
            P("cone", vr, "Alien_Skin", loc=(s * 0.1, t, -0.13), rot=(0, s * R(25), 0), size=(0.028, 0.028, 0.15), r2=0.1, segs=6, bevel=0)
    P("cone", vr, g, loc=(0, 0.3, -0.03), rot=(R(-90), 0, 0), size=(0.06, 0.06, 0.1), r2=0.0, segs=8, bevel=0)   # stinger
    return root

def enemy_scout():
    """HP 2 - a swept-wing dart with twin forward guns and glowing wing edges. Width ~0.54."""
    g = "Glow_Scout"
    root, vr = enemy_root("Enemy_Scout", 0.34, 0.74)
    P("sphere", vr, "Alien_ShellLight", size=(0.2, 0.58, 0.15), segs=24)
    P("sphere", vr, "Alien_Shell", loc=(0, 0.04, -0.035), size=(0.16, 0.5, 0.1), segs=20)
    P("cone", vr, "Alien_ShellLight", loc=(0, -0.34, 0), rot=(R(90), 0, 0), size=(0.12, 0.1, 0.2), r2=0.0, segs=12, bevel=0)
    for s in (-1, 1):
        # big swept wings (tips toward the rear) with a glowing leading edge
        P("box", vr, "Alien_Shell", loc=(s * 0.145, 0.08, 0.0), rot=(0, s * R(-8), s * R(30)), size=(0.25, 0.17, 0.03), bevel=0.008)
        P("box", vr, g, loc=(s * 0.13, 0.0, 0.012), rot=(0, s * R(-8), s * R(30)), size=(0.24, 0.03, 0.03), bevel=0)
        P("box", vr, "Glow_EnemyRim", loc=(s * 0.245, 0.16, 0.02), rot=(0, s * R(-8), s * R(30)), size=(0.05, 0.05, 0.035), bevel=0)
        # twin guns under the wings
        P("cyl", vr, "Hull_Dark", loc=(s * 0.11, -0.2, -0.045), rot=(R(90), 0, 0), size=(0.05, 0.05, 0.32), segs=10, bevel=0.005)
        P("cyl", vr, g, loc=(s * 0.11, -0.365, -0.045), rot=(R(90), 0, 0), size=(0.055, 0.055, 0.02), segs=10, bevel=0)
    P("box", vr, "Alien_ShellLight", loc=(0, 0.17, 0.1), size=(0.03, 0.2, 0.12), taper=(1, 0.4), shift=(0, 0.07), bevel=0.006)  # tail fin
    P("sphere", vr, g, loc=(0, -0.19, 0.05), size=(0.09, 0.12, 0.06), segs=16)              # cockpit
    P("cone", vr, g, loc=(0, 0.31, 0), rot=(R(-90), 0, 0), size=(0.12, 0.12, 0.08), r2=0.4, segs=12, bevel=0)  # engine
    return root

def enemy_carrier():
    """HP 3-5, 3 crystals - a hover truck with tall glowing crystal cargo. Width ~0.62."""
    g = "Glow_Carrier"
    root, vr = enemy_root("Enemy_Carrier", 0.3, 1.02)
    P("box", vr, "Alien_ShellLight", loc=(0, 0, 0), size=(0.42, 0.68, 0.18), taper=(0.82, 0.86), bevel=0.06, seg=3)
    P("box", vr, "Alien_Skin", loc=(0, 0, -0.105), size=(0.38, 0.6, 0.05), bevel=0.02)
    P("sphere", vr, g, loc=(0, -0.33, 0.04), size=(0.2, 0.12, 0.1), segs=16)                 # cab window
    for s in (-1, 1):
        P("cyl", vr, "Alien_Shell", loc=(s * 0.225, 0.04, -0.01), rot=(R(90), 0, 0), size=(0.14, 0.14, 0.48), segs=16, bevel=0.02)
        P("cyl", vr, g, loc=(s * 0.225, 0.29, -0.01), rot=(R(90), 0, 0), size=(0.1, 0.1, 0.02), segs=16, bevel=0)
        P("cyl", vr, "Glow_EnemyRim", loc=(s * 0.225, -0.14, -0.01), rot=(R(90), 0, 0), size=(0.15, 0.15, 0.025), segs=16, bevel=0)
        P("box", vr, "Glow_EnemyRim", loc=(s * 0.175, 0.0, 0.07), size=(0.015, 0.44, 0.03), bevel=0)
    for x, y in ((-0.12, -0.17), (0.12, -0.17), (-0.12, 0.19), (0.12, 0.19)):
        P("cyl", vr, g, loc=(x, y, -0.135), size=(0.09, 0.09, 0.015), segs=12, bevel=0)
    # raised cargo cradle: the 3 crystals (priority 3) stand tall above the hull
    P("cyl", vr, "Alien_Shell", loc=(0, 0.06, 0.11), size=(0.3, 0.3, 0.05), segs=20, bevel=0.01)
    P("torus", vr, "Alien_Bone", loc=(0, 0.06, 0.16), R=0.15, r=0.02, segs=24, rseg=8)
    for i, a, x, y in ring_of(3, 0.15, R(30)):
        P("cone", vr, "Alien_Bone", loc=(x, y + 0.06, 0.23), size=(0.04, 0.04, 0.18), r2=0.1, segs=6, bevel=0)
    crystals(vr, (0, 0.06, 0.3), 3, (0.11, 0.11, 0.26), 0.075, halo=g, halo_r=0.17)
    return root

def enemy_tank():
    """HP 6-11, 1 crystal - heavy tracks, a big cannon and orange glow strips. Width ~0.82."""
    g = "Glow_Tank"
    root, vr = enemy_root("Enemy_Tank", 0.0, 0.92)
    for s in (-1, 1):
        P("box", vr, "Trim", loc=(s * 0.31, 0, 0.11), size=(0.16, 0.8, 0.2), bevel=0.06, seg=3)
        for j in range(5):
            P("cyl", vr, "Hull_Dark", loc=(s * 0.395, -0.28 + j * 0.14, 0.1), rot=(0, R(90), 0), size=(0.14, 0.14, 0.02), segs=12, bevel=0.004)
        P("box", vr, "Alien_ShellLight", loc=(s * 0.31, -0.02, 0.24), rot=(0, s * R(8), 0), size=(0.19, 0.72, 0.06), taper=(0.9, 0.95), bevel=0.02)
        P("box", vr, g, loc=(s * 0.405, -0.02, 0.22), size=(0.012, 0.5, 0.03), bevel=0)
    P("box", vr, "Alien_ShellLight", loc=(0, 0, 0.22), size=(0.48, 0.74, 0.22), taper=(0.8, 0.78), bevel=0.04, seg=3)
    P("box", vr, "Alien_Skin", loc=(0, -0.38, 0.2), rot=(R(-30), 0, 0), size=(0.4, 0.06, 0.16), bevel=0.015)
    for x in (-0.11, 0.11):
        P("sphere", vr, g, loc=(x, -0.4, 0.23), size=(0.07, 0.04, 0.05), segs=10)
    P("box", vr, "Glow_EnemyRim", loc=(0, 0.3, 0.27), size=(0.3, 0.02, 0.03), bevel=0)
    crystals(vr, (0, 0.27, 0.42), 1, (0.12, 0.12, 0.24), 0.0)                                # priority 1
    tp = E("TurretPivot", vr, (0, -0.04, 0.33), mesh_name="Turret")
    P("sphere", tp, "Alien_ShellLight", loc=(0, 0, 0.05), size=(0.38, 0.42, 0.22), segs=24)
    P("cyl", tp, "Hull_Dark", loc=(0, -0.36, 0.06), rot=(R(90), 0, 0), size=(0.12, 0.12, 0.5), segs=12, bevel=0.01)   # big cannon
    P("cyl", tp, "Trim", loc=(0, -0.6, 0.06), rot=(R(90), 0, 0), size=(0.16, 0.16, 0.08), segs=12, bevel=0.01)
    P("cyl", tp, g, loc=(0, -0.645, 0.06), rot=(R(90), 0, 0), size=(0.1, 0.1, 0.02), segs=12, bevel=0)
    for s in (-1, 1):
        P("box", tp, g, loc=(s * 0.1, 0.08, 0.15), rot=(0, 0, s * R(15)), size=(0.025, 0.14, 0.025), bevel=0)
    E("MuzzlePoint", tp, (0, -0.66, 0.06))
    return root

def enemy_boss():
    """HP >= 12, 3 crystals - spiked walker with a magenta rim, red eyes and a crystal halo."""
    g = "Glow_Boss"
    root, vr = enemy_root("Enemy_Boss", 0.0, 1.78)
    P("sphere", vr, "Alien_ShellLight", loc=(0, 0, 0.8), size=(0.86, 1.1, 0.6), segs=32)
    P("sphere", vr, "Alien_Shell", loc=(0, 0, 0.7), size=(0.9, 1.12, 0.42), segs=32)          # dark underside
    P("sphere", vr, "Alien_Skin", loc=(0, 0.42, 0.72), size=(0.6, 0.6, 0.45), segs=24)
    P("sphere", vr, "Alien_ShellLight", loc=(0, -0.5, 0.76), size=(0.5, 0.4, 0.38), segs=24)
    P("torus", vr, "Glow_EnemyRim", loc=(0, 0, 0.74), size=(1, 1.27, 1), R=0.445, r=0.02, segs=48, rseg=6)   # rim band
    P("box", vr, "Trim", loc=(0, -0.67, 0.68), rot=(R(-15), 0, 0), size=(0.32, 0.08, 0.1), bevel=0.03)
    P("box", vr, g, loc=(0, -0.69, 0.69), rot=(R(-15), 0, 0), size=(0.24, 0.04, 0.045), bevel=0)
    for x, z, s in ((-0.14, 0.86, 0.09), (0.14, 0.86, 0.09), (0, 0.93, 0.11)):
        P("sphere", vr, g, loc=(x, -0.65, z), size=(s, s * 0.8, s), segs=16)
    for j in range(5):
        y = -0.35 + j * 0.2
        h = 0.36 - abs(j - 1.5) * 0.05
        P("cone", vr, "Alien_Bone", loc=(0, y, 1.07 + h / 2 - 0.04), rot=(R(-20), 0, 0), size=(0.11, 0.13, h), r2=0.0, segs=8, bevel=0)
        for s in (-1, 1):
            P("cone", vr, "Alien_Bone", loc=(s * 0.27, y, 0.98 + h * 0.35), rot=(0, s * R(35), 0), size=(0.075, 0.085, h * 0.7), r2=0.0, segs=8, bevel=0)
    for s in (-1, 1):
        P("sphere", vr, "Alien_Skin", loc=(s * 0.44, -0.1, 0.88), size=(0.22, 0.26, 0.2), segs=16)
        P("cyl", vr, "Hull_Dark", loc=(s * 0.46, -0.38, 0.88), rot=(R(90), 0, 0), size=(0.11, 0.11, 0.44), segs=12, bevel=0.01)
        P("cyl", vr, g, loc=(s * 0.46, -0.605, 0.88), rot=(R(90), 0, 0), size=(0.13, 0.13, 0.03), segs=12, bevel=0)
    for sx in (-1, 1):
        for sy in (-1, 1):
            hip = Vector((sx * 0.36, sy * 0.32, 0.62))
            knee = Vector((sx * 0.66, sy * 0.52, 0.55))
            foot = Vector((sx * 0.62, sy * 0.58, 0.0))
            for a_, b_, w in ((hip, knee, 0.12), (knee, foot, 0.09)):
                mid = (a_ + b_) / 2
                d = b_ - a_
                P("cyl", vr, "Alien_Shell", loc=mid, rot=d.to_track_quat('Z', 'Y').to_euler(), size=(w, w, d.length), segs=10, taper=(0.75, 0.75), bevel=0.01)
            P("sphere", vr, "Glow_EnemyRim", loc=knee, size=(0.13, 0.13, 0.13), segs=12)       # glowing knees
            P("cone", vr, "Alien_Bone", loc=foot + Vector((0, 0, 0.04)), size=(0.16, 0.16, 0.08), r2=0.5, segs=8, bevel=0)
    P("cone", vr, "Alien_Shell", loc=(0, 0.78, 0.66), rot=(R(-105), 0, 0), size=(0.2, 0.18, 0.4), r2=0.0, segs=12, bevel=0)
    crystals(vr, (0, 0.2, 1.46), 3, (0.13, 0.13, 0.28), 0.25, halo=g, halo_r=0.25)            # priority 3, spins in Unity
    return root

# --------------------------------------------------------------------------
# WORLD / BOARD
# --------------------------------------------------------------------------
def world_path_tile():
    root = E("PathTile", mesh_name="PathTile_Mesh")
    P("box", root, "Path", loc=(0, 0, -0.085), size=(0.97, 0.97, 0.15), bevel=0.02)
    P("box", root, "Hull_Mid", loc=(0, 0, -0.01), size=(0.8, 0.8, 0.02), bevel=0.006)
    for s in (-1, 1):
        P("box", root, "Glow_CyanDim", loc=(0, s * 0.44, -0.007), size=(0.86, 0.025, 0.012), bevel=0)
    # direction chevron (path travels toward Unity +X = Blender -X)
    for s in (-1, 1):
        P("box", root, "Glow_CyanDim", loc=(0.02, s * 0.06, 0.0), rot=(0, 0, s * R(-45)), size=(0.16, 0.035, 0.01), bevel=0)
    return root

def world_ground_tile():
    root = E("GroundTile", mesh_name="GroundTile_Mesh")
    P("box", root, "Ground", loc=(0, 0, -0.2), size=(1.98, 1.98, 0.4), bevel=0.03)
    for (x, y, sx, sy) in ((-0.5, 0.3, 0.6, 0.02), (-0.2, 0.0, 0.02, 0.6), (0.45, -0.5, 0.02, 0.5), (0.2, -0.25, 0.5, 0.02)):
        P("box", root, "Glow_CyanDim", loc=(x, y, 0.002), size=(sx, sy, 0.006), bevel=0)
    for (x, y) in ((-0.8, 0.3), (-0.2, -0.3), (0.45, -0.75), (0.45, -0.25)):
        P("cyl", root, "Hull_Mid", loc=(x, y, 0.004), size=(0.07, 0.07, 0.012), segs=12, bevel=0)
    return root

def world_tower_slot():
    root = E("TowerSlot", mesh_name="TowerSlot_Mesh")
    P("cyl", root, "Hull_Dark", loc=(0, 0, 0.11), rot=(0, 0, R(22.5)), size=(1.56, 1.56, 0.22), segs=8, bevel=0.03, taper=(0.94, 0.94))
    P("cyl", root, "Hull_Mid", loc=(0, 0, 0.235), rot=(0, 0, R(22.5)), size=(1.2, 1.2, 0.04), segs=8, bevel=0.01)
    P("torus", root, "Glow_Cyan", loc=(0, 0, 0.225), R=0.64, r=0.02, segs=48, rseg=6)
    for i, a, x, y in ring_of(4, 0.66, R(45)):
        P("box", root, "Trim", loc=(x, y, 0.24), rot=(0, 0, a), size=(0.14, 0.1, 0.04), bevel=0.01)
        P("box", root, "Glow_Cyan", loc=(x * 1.04, y * 1.04, 0.262), rot=(0, 0, a), size=(0.06, 0.03, 0.006), bevel=0)
    E("BuildAnchor", root, (0, 0, 0.255))
    return root

def world_vault():
    root = E("DataVault", mesh_name="Vault_Mesh")
    P("cyl", root, "Hull_Dark", loc=(0, 0, 0.15), rot=(0, 0, R(22.5)), size=(2.0, 2.0, 0.3), segs=8, bevel=0.04, taper=(0.92, 0.92))
    P("cyl", root, "Glow_Cyan", loc=(0, 0, 0.31), rot=(0, 0, R(22.5)), size=(1.66, 1.66, 0.02), segs=8, bevel=0)
    P("cyl", root, "Hull_Mid", loc=(0, 0, 0.44), rot=(0, 0, R(22.5)), size=(1.6, 1.6, 0.26), segs=8, bevel=0.03, taper=(0.9, 0.9))
    P("cyl", root, "Hull_Light", loc=(0, 0, 0.75), size=(0.6, 0.6, 0.36), segs=24, bevel=0.03, taper=(0.7, 0.7))
    P("torus", root, "Glow_Cyan", loc=(0, 0, 0.94), R=0.22, r=0.02, segs=32, rseg=6)
    for i, a, x, y in ring_of(4, 0.86, R(45)):
        P("box", root, "Hull_Mid", loc=(x, y, 0.95), rot=(0, 0, a), size=(0.2, 0.2, 1.3), taper=(0.55, 0.55), shift=(-x * 0.25, -y * 0.25), bevel=0.02)
        P("box", root, "Glow_Cyan", loc=(x * 1.0, y * 1.0, 0.95), rot=(0, 0, a), size=(0.21, 0.04, 0.8), taper=(0.6, 1), shift=(-x * 0.2, -y * 0.2), bevel=0)
        P("sphere", root, "Glow_White", loc=(x * 0.62, y * 0.62, 1.64), size=(0.07, 0.07, 0.07), segs=12)
    core = E("CoreCrystal", root, (0, 0, 1.55), mesh_name="CoreCrystal_Mesh")
    P("gem", core, "Crystal", size=(0.5, 0.5, 1.0), smooth=False, n=8)
    ring = E("CoreRing", root, (0, 0, 1.55), mesh_name="CoreRing_Mesh")
    P("torus", ring, "Glow_Cyan", R=0.52, r=0.02, segs=48, rseg=6)
    P("torus", ring, "Hull_Light", rot=(R(70), 0, 0), R=0.6, r=0.015, segs=48, rseg=6)
    # 20 data crystals: hide one each time a crystal is stolen
    slots = E("CrystalSlots", root, (0, 0, 0.57), mesh_name="CrystalSlots_Mesh")
    for i, a, x, y in ring_of(20, 0.58):
        P("gem", slots, "Crystal", loc=(x, y, 0.07), rot=(0, 0, a), size=(0.07, 0.07, 0.16), smooth=False,
          name="Crystal_%02d" % (i + 1), join=False)
    E("CrystalCounterAnchor", root, (0, 0, 2.4))
    return root

def world_spawn_portal():
    root = E("SpawnPortal", mesh_name="Portal_Mesh")
    # spans the path across Blender Y (path runs along X)
    for s in (-1, 1):
        P("box", root, "Hull_Dark", loc=(0, s * 1.2, 0.85), size=(0.45, 0.32, 1.7), taper=(0.6, 0.7), bevel=0.03)
        P("box", root, "Glow_Portal", loc=(0, s * 1.03, 0.8), size=(0.16, 0.02, 1.2), taper=(0.5, 1), bevel=0)
        P("cone", root, "Alien_Bone", loc=(0, s * 1.2, 1.85), size=(0.18, 0.18, 0.4), r2=0.0, segs=8, bevel=0)
        P("box", root, "Hull_Mid", loc=(0, s * 1.2, 0.08), size=(0.6, 0.5, 0.16), bevel=0.03)
    P("torus", root, "Hull_Mid", loc=(0, 0, 0.55), rot=(0, R(90), 0), R=1.08, r=0.08, segs=48, rseg=12)
    P("torus", root, "Glow_Portal", loc=(0, 0, 0.55), rot=(0, R(90), 0), R=0.98, r=0.03, segs=48, rseg=8)
    for i, a, y, z in ring_of(8, 1.08, R(22.5)):
        if z > -0.45:
            P("box", root, "Trim", loc=(0, y, 0.55 + z), rot=(a, 0, 0), size=(0.22, 0.12, 0.12), bevel=0.02)
    fld = E("PortalField", root, (0, 0, 0.55), mesh_name="PortalField_Mesh")
    P("cyl", fld, "Glow_PortalField", rot=(0, R(90), 0), size=(1.94, 1.94, 0.02), segs=48, bevel=0)
    E("SpawnPoint", root, (-0.4, 0, 0))
    return root

def item_crystal():
    root = E("Crystal", mesh_name="Crystal_Mesh")
    P("gem", root, "Crystal", loc=(0, 0, 0.16), size=(0.14, 0.14, 0.32), smooth=False)
    return root

def fx_bolt():
    root = E("FX_Bolt", mesh_name="Bolt_Mesh")
    P("sphere", root, "Glow_White", size=(0.06, 0.34, 0.06), segs=12)
    P("sphere", root, "Glow_Cyan", loc=(0, 0.05, 0), size=(0.1, 0.42, 0.1), segs=12)
    return root

def fx_range_ring():
    root = E("FX_RangeRing", mesh_name="RangeRing_Mesh")
    P("torus", root, "Glow_Cyan", loc=(0, 0, 0.01), size=(1, 1, 0.15), R=1.0, r=0.025, segs=64, rseg=6)
    return root

def deco_rocks():
    root = E("Deco_Rocks", mesh_name="Rocks_Mesh")
    for (x, y, s) in ((0, 0, 0.55), (0.42, 0.18, 0.32), (-0.3, 0.3, 0.26), (0.15, -0.38, 0.22)):
        P("ico", root, "Rock", loc=(x, y, s * 0.3), rot=(random.random(), random.random(), random.random()),
          size=(s, s * 0.9, s * 0.7), subd=1, smooth=False, jitter=0.08)
    P("gem", root, "Crystal", loc=(-0.1, -0.12, 0.2), rot=(R(15), R(-10), 0), size=(0.1, 0.1, 0.3), smooth=False)
    P("gem", root, "Crystal", loc=(0.05, -0.2, 0.14), rot=(R(-20), R(15), 0), size=(0.07, 0.07, 0.2), smooth=False)
    return root

def deco_pylon():
    root = E("Deco_Pylon", mesh_name="Pylon_Mesh")
    P("cyl", root, "Hull_Dark", loc=(0, 0, 0.05), size=(0.4, 0.4, 0.1), segs=6, bevel=0.015)
    P("cyl", root, "Hull_Mid", loc=(0, 0, 0.55), size=(0.1, 0.1, 1.0), segs=8, bevel=0.01, taper=(0.7, 0.7))
    P("cyl", root, "Trim", loc=(0, 0, 1.06), size=(0.18, 0.18, 0.05), segs=8, bevel=0.01)
    P("sphere", root, "Glow_Cyan", loc=(0, 0, 1.16), size=(0.14, 0.14, 0.14), segs=16)
    return root

# --------------------------------------------------------------------------
# Asset registry: (name, builder, fbx sub-folder)
# --------------------------------------------------------------------------
ASSETS = [
    ("Tower_Sentinel", tower_sentinel, "Towers"),
    ("Tower_Sniper",   tower_sniper,   "Towers"),
    ("Tower_Finisher", tower_finisher, "Towers"),
    ("Tower_Guardian", tower_guardian, "Towers"),
    ("Tower_Carousel", tower_carousel, "Towers"),
    ("Enemy_Scout",    enemy_scout,    "Enemies"),
    ("Enemy_Swarm",    enemy_swarm,    "Enemies"),
    ("Enemy_Carrier",  enemy_carrier,  "Enemies"),
    ("Enemy_Tank",     enemy_tank,     "Enemies"),
    ("Enemy_Boss",     enemy_boss,     "Enemies"),
    ("DataVault",      world_vault,    "World"),
    ("SpawnPortal",    world_spawn_portal, "World"),
    ("TowerSlot",      world_tower_slot,   "World"),
    ("PathTile",       world_path_tile,    "World"),
    ("GroundTile",     world_ground_tile,  "World"),
    ("Deco_Rocks",     deco_rocks,     "World"),
    ("Deco_Pylon",     deco_pylon,     "World"),
    ("Crystal",        item_crystal,   "Items"),
    ("FX_Bolt",        fx_bolt,        "FX"),
    ("FX_RangeRing",   fx_range_ring,  "FX"),
    ("FX_Bomb",        fx_bomb,        "FX"),
    ("FX_Bolt_Sentinel",   fx_bolt_sentinel,   "FX"),
    ("FX_Beam_Sniper",     fx_beam_sniper,     "FX"),
    ("FX_Tracer_Finisher", fx_tracer_finisher, "FX"),
    ("FX_Shard_Guardian",  fx_shard_guardian,  "FX"),
    ("FX_EnemyRing",   fx_enemy_ring,  "FX"),
    ("FX_EnemyRing_Tank", fx_enemy_ring_tank, "FX"),
    ("FX_EnemyRing_Boss", fx_enemy_ring_boss, "FX"),
]
if ONLY:
    ASSETS = [a for a in ASSETS if ONLY.lower() in a[0].lower()]

# --------------------------------------------------------------------------
# Export
# --------------------------------------------------------------------------
def export_fbx(root, folder):
    os.makedirs(folder, exist_ok=True)
    path = os.path.join(folder, root.name + ".fbx")
    objs = descendants(root)
    for o in bpy.context.view_layer.objects:
        o.select_set(False)
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = root
    bpy.ops.export_scene.fbx(
        filepath=path,
        use_selection=True,
        object_types={'EMPTY', 'MESH'},
        use_mesh_modifiers=True,
        mesh_smooth_type='FACE',
        use_tspace=False,
        global_scale=1.0,
        apply_unit_scale=True,
        apply_scale_options='FBX_SCALE_ALL',
        axis_forward=AXIS_FWD,
        axis_up=AXIS_UP,
        bake_space_transform=False,   # Unity side: ModelImporter.bakeAxisConversion = true
        add_leaf_bones=False,
        bake_anim=False,
        path_mode='AUTO',
        use_custom_props=False,
    )
    return path

# --------------------------------------------------------------------------
# Preview rendering
# --------------------------------------------------------------------------
def world_bounds(objs):
    lo = Vector((1e9, 1e9, 1e9)); hi = -lo
    dg = bpy.context.evaluated_depsgraph_get()
    for o in objs:
        if o.type != 'MESH':
            continue
        ev = o.evaluated_get(dg)
        for c in ev.bound_box:
            w = o.matrix_world @ Vector(c)
            lo = Vector(map(min, lo, w)); hi = Vector(map(max, hi, w))
    return lo, hi

def setup_render():
    SCENE.render.engine = 'BLENDER_EEVEE'
    SCENE.render.resolution_x = 720
    SCENE.render.resolution_y = 720
    SCENE.render.film_transparent = False
    try:
        SCENE.eevee.taa_render_samples = 48
        SCENE.eevee.use_raytracing = True
    except Exception:
        pass
    try:
        SCENE.view_settings.view_transform = 'Standard'
        SCENE.view_settings.look = 'None'
    except Exception:
        pass
    w = bpy.data.worlds.new("PreviewWorld")
    SCENE.world = w
    try:
        w.use_nodes = True
    except Exception:
        pass
    bg = w.node_tree.nodes.get("Background")
    bg.inputs[0].default_value = (0.05, 0.06, 0.09, 1)
    bg.inputs[1].default_value = 1.0
    coll = bpy.data.collections.new("_Preview")
    SCENE.collection.children.link(coll)
    def light(name, kind, energy, loc, rot, color=(1, 1, 1), size=1.0):
        ld = bpy.data.lights.new(name, kind)
        ld.energy = energy; ld.color = color
        if kind == 'AREA':
            ld.size = size
        lo = bpy.data.objects.new(name, ld); lo.location = loc; lo.rotation_euler = rot
        coll.objects.link(lo)
        return lo
    light("Key", 'SUN', 3.2, (0, 0, 10), (R(50), R(10), R(145)), (1.0, 0.96, 0.9))
    light("Rim", 'SUN', 2.0, (0, 0, 10), (R(-60), R(0), R(-20)), (0.55, 0.75, 1.0))
    light("Fill", 'SUN', 0.6, (0, 0, 10), (R(70), R(0), R(40)), (0.6, 0.6, 0.8))
    floor_me = bpy.data.meshes.new("PreviewFloor")
    bm = bmesh.new(); bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=60); bm.to_mesh(floor_me); bm.free()
    floor_me.materials.append(MATS["Ground"])
    fl = bpy.data.objects.new("PreviewFloor", floor_me); coll.objects.link(fl)
    cam_d = bpy.data.cameras.new("PreviewCam"); cam_d.type = 'ORTHO'
    cam = bpy.data.objects.new("PreviewCam", cam_d); coll.objects.link(cam)
    SCENE.camera = cam
    return coll, fl, cam

def render_asset(root, cam, floor, path, lo=None, hi=None):
    objs = descendants(root)
    if lo is None:
        lo, hi = world_bounds(objs)
    center = (lo + hi) / 2
    dims = hi - lo
    floor.location = (0, 0, min(0.0, lo.z) - 0.002)
    view_dir = Vector((0.85, 1.15, 0.85)).normalized()   # front 3/4 view (front = +Y after flip)
    span = max(dims.x, dims.y, dims.z)
    cam.location = center + view_dir * (span * 4 + 5)
    cam.rotation_euler = (-view_dir).to_track_quat('-Z', 'Y').to_euler()
    cam.data.ortho_scale = span * 1.45 + 0.05
    cam.data.clip_end = 500
    SCENE.render.filepath = path
    bpy.ops.render.render(write_still=True)

# --------------------------------------------------------------------------
# Main
# --------------------------------------------------------------------------
def build(name, fn, sub):
    new_collection(sub + "_" + name)
    root = fn()
    finalize(root)
    return root

def main():
    os.makedirs(PREVIEW_DIR, exist_ok=True)
    exported = []
    # 1) one fresh scene per asset -> clean node names in every FBX
    for name, fn, sub in ASSETS:
        reset_scene()
        root = build(name, fn, sub)
        p = export_fbx(root, os.path.join(FBX_ROOT, sub))
        exported.append(p)
        lo_, hi_ = world_bounds(descendants(root))
        print("[KS] exported", p, "objects:", len(descendants(root)), "height: %.3f" % hi_.z,
              "footprint: %.2f x %.2f" % (hi_.x - lo_.x, hi_.y - lo_.y))
        if DO_RENDER:
            _, floor, cam = setup_render()
            render_asset(root, cam, floor, os.path.join(PREVIEW_DIR, root.name + ".png"))

    # 2) overview .blend with every asset laid out in rows (+ lineup render)
    if ONLY:
        print("[KS] DONE", len(exported), "FBX files"); return
    reset_scene()
    built = [(build(n, f, s), s) for n, f, s in ASSETS]
    rows = {"Towers": 0, "Enemies": 1, "World": 2, "Items": 3, "FX": 3}
    xs = {}
    for root, sub in built:
        row = rows.get(sub, 3)
        x = xs.get(row, 0.0)
        lo, hi = world_bounds(descendants(root))
        w = max(hi.x - lo.x, 0.6)
        root.location = (x + w / 2, row * -3.2, 0)
        xs[row] = x + w + 1.2
    bpy.context.view_layer.update()
    if DO_RENDER:
        pcoll, floor, cam = setup_render()
        for root, sub in built:
            for o in descendants(root):
                o.hide_render = sub not in ("Towers", "Enemies")
        allo = [o for r_, s_ in built if s_ in ("Towers", "Enemies") for o in descendants(r_)]
        lo, hi = world_bounds(allo)
        SCENE.render.resolution_x = 1600; SCENE.render.resolution_y = 1000
        render_asset(built[0][0], cam, floor, os.path.join(PREVIEW_DIR, "_Lineup.png"), lo, hi)
        for root, sub in built:
            for o in descendants(root):
                o.hide_render = False
        pcoll.hide_viewport = True
    os.makedirs(os.path.dirname(BLEND_PATH), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=BLEND_PATH, compress=True)
    print("[KS] saved", BLEND_PATH)
    print("[KS] DONE", len(exported), "FBX files")

if __name__ == "__main__":   # importable by compare_v2.py without building anything
    main()
