"""
Kernel Siege - Phase 3C-2 animated campaign models (Blender 5.x)
================================================================
New models for the campaign animations. The old models are not touched (the v2 script is reused read-only).

  Enemy_Boss_Spider      8-legged Boss for the campaign: body, abdomen (sways), pedipalps, 8 legs with 3 joints
                         each (Leg_<L|R><1-4>_Femur > _Tibia > _Meta > _Foot), knees above the body.
  Enemy_Tank_Anim        Tank with separate tracks (Track_L / Track_R, UV V runs along the loop so the tread can
                         scroll), road wheels, turret, a hinged hatch and exhaust points.
  CrystalTower_Fractured The Level 1 Crystal Tower (v2 DataVault) cut into ~30 pieces that fit together
                         (Pieces/Piece_NN, cut faces glow), core shards (Core/Core_N), the core ring, CoreLight.
  CrystalTower_Cracks    Glowing crack strips on the intact tower surface (Cracks/Crack_KK_S, origin at the
                         crack's start so a strip can grow): warning damage during play + the defeat cinematic.
  DataVault_Core_Fractured / DataVault_Core_Cracks
                         The same two models for the Mission 2/3 Core (build_map_assets.data_vault_core: the vault
                         x1.5 on a plinth with six crystal pylons and a beacon). Same node names; the plinth wedges,
                         pylons and beacon are extra pieces.

Writes only Assets/Art/Models/Map/Anim/*.fbx. Same conventions as v2 (1 unit = 1 Unity unit, origin on the
ground, front = Unity +Z after finalize, identical FBX settings).

Run:
    "D:\\unity\\blender.exe" -b --factory-startup --python anim_models.py [-- --core-only]
"""
import bpy, bmesh, math, os, random, sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.dont_write_bytecode = True
import build_kernel_siege_assets_v2 as ks          # read-only reuse; its main() does not run on import
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree

PROJECT = os.path.abspath(os.path.join(HERE, "..", ".."))
OUT = os.path.join(PROJECT, "Assets", "Art", "Models", "Map", "Anim")
R = math.radians
P, E, ring_of = ks.P, ks.E, ks.ring_of
FLIP = Matrix.Rotation(math.pi, 4, 'Z')            # what ks.finalize() bakes in


def mat(name, color, metal=0.0, rough=0.5, emit=None, strength=0.0):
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


def reset(name):
    ks.reset_scene()
    mat("Glow_Crack", (1.0, 0.40, 0.10), 0.0, 0.3, emit=(1.0, 0.36, 0.06), strength=5.0)   # cut faces / cracks
    mat("Tread", (0.34, 0.35, 0.38), 0.35, 0.7)                                          # striped at runtime
    ks.new_collection(name)


def link(o, parent):
    ks.CURRENT_COLL.objects.link(o)
    o.parent = parent
    return o


def seg(parent, mat_name, a, b, w, taper=0.8, segs=10):
    """Cylinder from a to b (parent-local points)."""
    d = b - a
    P("cyl", parent, mat_name, loc=(a + b) / 2, rot=d.to_track_quat('Z', 'Y').to_euler(), size=(w, w, d.length),
      segs=segs, taper=(taper, taper), bevel=0.008)


# --------------------------------------------------------------------------------------------- spider
HIP_Z = 0.40
L_FEMUR, L_TIBIA, L_META = 0.55, 0.50, 0.33
META_ANGLE = R(-72)                          # metatarsus slope (same rule as CampaignSpiderRig)
SPIDER_LEGS = [(1, 35, -0.17, 0.78), (2, 72, -0.06, 0.72), (3, 110, 0.05, 0.72), (4, 145, 0.15, 0.80)]   # index, angle from front, hip y, reach


def leg_ik(r, y):
    """Hip at (0,0), foot at (r,y) in the leg plane: knee (up) and ankle."""
    ax, ay = r - L_META * math.cos(META_ANGLE), y - L_META * math.sin(META_ANGLE)
    d = min(max(math.hypot(ax, ay), abs(L_FEMUR - L_TIBIA) + 1e-3), L_FEMUR + L_TIBIA - 1e-3)
    a = math.acos((L_FEMUR ** 2 + d * d - L_TIBIA ** 2) / (2 * L_FEMUR * d))
    base = math.atan2(ay, ax)
    return (L_FEMUR * math.cos(base + a), L_FEMUR * math.sin(base + a)), (ax, ay)


def spider():
    g = "Glow_Boss"
    root, vr = ks.enemy_root("Enemy_Boss_Spider", 0.0, 1.15)
    # cephalothorax: low and wide, red eyes, fangs, a few bone spikes
    P("sphere", vr, "Alien_ShellLight", loc=(0, -0.06, 0.43), size=(0.5, 0.58, 0.24), segs=28)
    P("sphere", vr, "Alien_Shell", loc=(0, -0.06, 0.37), size=(0.52, 0.6, 0.16), segs=28)
    P("torus", vr, "Glow_EnemyRim", loc=(0, -0.06, 0.41), size=(1, 1.16, 1), R=0.25, r=0.014, segs=40, rseg=6)
    for x, y, z, s in ((-0.06, -0.33, 0.5, 0.075), (0.06, -0.33, 0.5, 0.075), (-0.13, -0.3, 0.48, 0.05), (0.13, -0.3, 0.48, 0.05),
                       (-0.05, -0.26, 0.55, 0.036), (0.05, -0.26, 0.55, 0.036), (-0.11, -0.23, 0.54, 0.032), (0.11, -0.23, 0.54, 0.032)):
        P("sphere", vr, g, loc=(x, y, z), size=(s, s, s), segs=12)
    for s in (-1, 1):
        P("cone", vr, "Alien_Bone", loc=(s * 0.055, -0.36, 0.3), rot=(R(160), 0, s * R(8)), size=(0.07, 0.07, 0.17), r2=0.0, segs=8, bevel=0)
    for j, y in enumerate((-0.16, 0.0, 0.12)):
        P("cone", vr, "Alien_Bone", loc=(0, y, 0.56), rot=(R(-15), 0, 0), size=(0.06, 0.07, 0.12 - j * 0.02), r2=0.0, segs=8, bevel=0)
    P("cyl", vr, "Alien_Skin", loc=(0, 0.2, 0.42), rot=(R(90), 0, 0), size=(0.14, 0.12, 0.12), segs=12)   # pedicel (waist)
    # abdomen: separate node at the waist so it can sway and lag
    ab = E("Abdomen", vr, (0, 0.22, 0.42), mesh_name="Abdomen_Mesh")
    P("sphere", ab, "Alien_ShellLight", loc=(0, 0.36, 0.06), size=(0.62, 0.8, 0.5), segs=32)
    P("sphere", ab, "Alien_Shell", loc=(0, 0.36, -0.03), size=(0.64, 0.82, 0.32), segs=32)
    for j in range(3):
        P("box", ab, g, loc=(0, 0.16 + j * 0.17, 0.29 - abs(j - 1) * 0.03), rot=(R(-8 + j * 8), 0, R(45)), size=(0.07, 0.07, 0.02), bevel=0)
    for s in (-1, 1):
        for j in range(3):
            P("cone", ab, "Alien_Bone", loc=(s * 0.2, 0.2 + j * 0.18, 0.2), rot=(0, s * R(40), 0), size=(0.05, 0.06, 0.12), r2=0.0, segs=8, bevel=0)
    P("cone", ab, "Alien_Bone", loc=(0, 0.76, 0.0), rot=(R(-100), 0, 0), size=(0.1, 0.1, 0.12), r2=0.3, segs=8, bevel=0)   # spinnerets
    ks.crystals(ab, (0, 0.36, 0.38), 3, (0.13, 0.13, 0.28), 0.2, halo=g, halo_r=0.24)                               # priority 3
    # pedipalps
    for s, side in ((1, "L"), (-1, "R")):
        pp = E("Palp_" + side, vr, (s * 0.07, -0.34, 0.38), mesh_name="Palp_%s_Mesh" % side)
        a, b, c = Vector((0, 0, 0)), Vector((s * 0.03, -0.13, -0.02)), Vector((s * 0.045, -0.2, -0.13))
        seg(pp, "Alien_Shell", a, b, 0.045, 0.85)
        seg(pp, "Alien_ShellLight", b, c, 0.04, 0.6)
        P("sphere", pp, g, loc=b, size=(0.04, 0.04, 0.04), segs=8)
    # legs: Femur (hip) > Tibia (knee) > Meta (ankle) > Foot, knees above the body. Front = -Y here.
    for s, side in ((1, "L"), (-1, "R")):
        for i, ang, hy, reach in SPIDER_LEGS:
            hip = Vector((s * 0.17, hy, HIP_Z))
            d = Vector((s * math.sin(R(ang)), -math.cos(R(ang)), 0))
            (kx, ky), (ax, ay) = leg_ik(reach, -HIP_Z)
            knee = hip + d * kx + Vector((0, 0, ky))
            ankle = hip + d * ax + Vector((0, 0, ay))
            foot = hip + d * reach + Vector((0, 0, -HIP_Z))
            name = "Leg_%s%d" % (side, i)
            fe = E(name + "_Femur", vr, hip, mesh_name=name + "_Femur_Mesh")
            ti = E(name + "_Tibia", fe, knee - hip, mesh_name=name + "_Tibia_Mesh")
            me = E(name + "_Meta", ti, ankle - knee, mesh_name=name + "_Meta_Mesh")
            E(name + "_Foot", me, foot - ankle)
            O = Vector((0, 0, 0))
            P("sphere", fe, "Alien_Skin", size=(0.1, 0.1, 0.1), segs=12)
            seg(fe, "Alien_Shell", O, knee - hip, 0.09, 0.8)
            P("sphere", ti, "Glow_EnemyRim", size=(0.085, 0.085, 0.085), segs=12)        # glowing knee
            seg(ti, "Alien_ShellLight", O, ankle - knee, 0.075, 0.75)
            P("sphere", me, "Alien_Shell", size=(0.06, 0.06, 0.06), segs=10)
            seg(me, "Alien_Shell", O, foot - ankle, 0.06, 0.45)
            P("cone", me, "Alien_Bone", loc=foot - ankle + Vector((0, 0, 0.03)), size=(0.05, 0.05, 0.06), r2=0.0, segs=8, bevel=0)
    return root


# --------------------------------------------------------------------------------------------- tank
TREAD_UV_PER_UNIT = 10.0                      # V repeats per model unit along the track (CampaignTankRig uses the same)


def track_loop(parent, length, height, width, thick=0.03):
    """Closed track belt in the parent's Y/Z plane; V = arc length * TREAD_UV_PER_UNIT, starting at the bottom rear
    and running forward (-Y) along the bottom."""
    r = height / 2
    h = length / 2 - r
    per = 4 * h + 2 * math.pi * r
    def at(s):
        if s < 2 * h: return Vector((0, h - s, -r)), Vector((0, 0, -1))
        s -= 2 * h
        if s < math.pi * r:
            b = s / r; return Vector((0, -h - r * math.sin(b), -r * math.cos(b))), Vector((0, -math.sin(b), -math.cos(b)))
        s -= math.pi * r
        if s < 2 * h: return Vector((0, -h + s, r)), Vector((0, 0, 1))
        s -= 2 * h
        b = s / r; return Vector((0, h + r * math.sin(b), r * math.cos(b))), Vector((0, math.sin(b), math.cos(b)))
    n = 72
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    rows = []
    for k in range(n + 1):                    # last sample repeats the first (UV seam)
        s = per * k / n
        p, nn = at(s % per if k < n else 0.0)
        v = s * TREAD_UV_PER_UNIT
        q = p - nn * thick
        rows.append(([bm.verts.new(p + Vector((x, 0, 0))) for x in (-width / 2, width / 2)],
                     [bm.verts.new(q + Vector((x, 0, 0))) for x in (-width / 2, width / 2)], v, nn))
    def quad(a, b, c, d, uvs, normal):
        f = bm.faces.new((a, b, c, d))
        f.normal_update()
        if f.normal.dot(normal) < 0:
            f.normal_flip(); uvs = [uvs[0], uvs[3], uvs[2], uvs[1]]
        for loop, t in zip(f.loops, uvs):
            loop[uv].uv = t
        f.smooth = False
    for k in range(n):
        (o0, i0, v0, n0), (o1, i1, v1, n1) = rows[k], rows[k + 1]
        nm = (n0 + n1).normalized()
        quad(o0[0], o0[1], o1[1], o1[0], [(0, v0), (1, v0), (1, v1), (0, v1)], nm)                  # outer tread
        quad(i0[0], i1[0], i1[1], i0[1], [(0, v0), (0, v1), (1, v1), (1, v0)], -nm)                 # inner face
        quad(o0[0], o1[0], i1[0], i0[0], [(0, v0), (0, v1), (0.2, v1), (0.2, v0)], Vector((-1, 0, 0)))   # side walls
        quad(o0[1], i0[1], i1[1], o1[1], [(0, v0), (0.2, v0), (0.2, v1), (0, v1)], Vector((1, 0, 0)))
    me = bpy.data.meshes.new(parent.name + "_belt")
    bm.to_mesh(me); bm.free()
    me.materials.append(ks.MATS["Tread"])
    return link(bpy.data.objects.new(parent.name + "_belt", me), parent)


def tank():
    g = "Glow_Tank"
    root, vr = ks.enemy_root("Enemy_Tank_Anim", 0.0, 0.92)
    for s, side in ((1, "L"), (-1, "R")):
        tr = E("Track_" + side, vr, (s * 0.31, 0, 0.11), mesh_name="Track_%s_Mesh" % side)
        track_loop(tr, 0.8, 0.2, 0.15)
        for j in range(5):
            w = E("Wheel_%s%d" % (side, j + 1), vr, (s * 0.392, -0.28 + j * 0.14, 0.1), mesh_name="Wheel_%s%d_Mesh" % (side, j + 1))
            P("cyl", w, "Hull_Dark", rot=(0, R(90), 0), size=(0.13, 0.13, 0.02), segs=12, bevel=0.004)
            P("box", w, g, loc=(s * 0.011, 0, 0.038), size=(0.006, 0.02, 0.03), bevel=0)               # mark: shows the spin
            P("cyl", w, "Trim", loc=(s * 0.011, 0, 0), rot=(0, R(90), 0), size=(0.04, 0.04, 0.008), segs=8, bevel=0)
        P("box", vr, "Alien_ShellLight", loc=(s * 0.31, -0.02, 0.24), rot=(0, s * R(8), 0), size=(0.19, 0.72, 0.06), taper=(0.9, 0.95), bevel=0.02)
        P("box", vr, g, loc=(s * 0.405, -0.02, 0.22), size=(0.012, 0.5, 0.03), bevel=0)
    P("box", vr, "Alien_ShellLight", loc=(0, 0, 0.22), size=(0.48, 0.74, 0.22), taper=(0.8, 0.78), bevel=0.04, seg=3)
    P("box", vr, "Alien_Skin", loc=(0, -0.38, 0.2), rot=(R(-30), 0, 0), size=(0.4, 0.06, 0.16), bevel=0.015)
    for x in (-0.11, 0.11):
        P("sphere", vr, g, loc=(x, -0.4, 0.23), size=(0.07, 0.04, 0.05), segs=10)
    P("box", vr, "Glow_EnemyRim", loc=(0, 0.3, 0.27), size=(0.3, 0.02, 0.03), bevel=0)
    for k, x in enumerate((0.13, -0.13)):                                                        # exhaust stacks
        P("cyl", vr, "Hull_Dark", loc=(x, 0.36, 0.33), size=(0.06, 0.06, 0.12), segs=10, bevel=0.004)
        P("torus", vr, g, loc=(x, 0.36, 0.39), R=0.028, r=0.008, segs=16, rseg=6)
        E("ExhaustPoint" if k == 0 else "ExhaustPoint2", vr, (x, 0.36, 0.41))
    ks.crystals(vr, (0, 0.27, 0.42), 1, (0.12, 0.12, 0.24), 0.0)                                  # priority 1
    tp = E("TurretPivot", vr, (0, -0.04, 0.33), mesh_name="Turret")
    P("sphere", tp, "Alien_ShellLight", loc=(0, 0, 0.05), size=(0.38, 0.42, 0.22), segs=24)
    P("cyl", tp, "Hull_Dark", loc=(0, -0.36, 0.06), rot=(R(90), 0, 0), size=(0.12, 0.12, 0.5), segs=12, bevel=0.01)
    P("cyl", tp, "Trim", loc=(0, -0.6, 0.06), rot=(R(90), 0, 0), size=(0.16, 0.16, 0.08), segs=12, bevel=0.01)
    P("cyl", tp, g, loc=(0, -0.645, 0.06), rot=(R(90), 0, 0), size=(0.1, 0.1, 0.02), segs=12, bevel=0)
    P("cyl", tp, "Hull_Dark", loc=(0, 0.02, 0.155), size=(0.16, 0.16, 0.02), segs=16, bevel=0)      # hatch ring
    E("MuzzlePoint", tp, (0, -0.66, 0.06))
    ha = E("Hatch", tp, (0, 0.09, 0.168), mesh_name="Hatch_Mesh")                                   # hinge at the rear edge
    P("cyl", ha, "Trim", loc=(0, -0.07, 0.0), size=(0.14, 0.14, 0.022), segs=16, bevel=0.004)
    P("box", ha, g, loc=(0, -0.07, 0.014), size=(0.06, 0.016, 0.012), bevel=0)
    return root


# --------------------------------------------------------------------------------------------- fractured tower
def classify(o):
    par = o.parent.name if o.parent else ""
    if par == "CrystalSlots": return None
    if par == "CoreCrystal": return "core"
    if par == "CoreRing": return "ring"
    vs = [o.matrix_world @ v.co for v in o.data.vertices]
    c = sum(vs, Vector()) / len(vs)
    if math.hypot(c.x, c.y) > 0.3:
        return "pillar%d" % (round((math.degrees(math.atan2(c.y, c.x)) - 45) / 90) % 4)
    return "base" if c.z < 0.36 else "mid" if c.z < 0.6 else "column"


def clip(src, planes):
    bm = src.copy()
    for co, no in planes:
        if not bm.faces: break
        res = bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], dist=1e-6,
                                     plane_co=co, plane_no=no, clear_inner=True)
        cut = [e for e in res["geom_cut"] if isinstance(e, bmesh.types.BMEdge)]
        if cut:
            for f in bmesh.ops.holes_fill(bm, edges=cut, sides=0)["faces"]:
                f.material_index = 1
    if not bm.faces:
        bm.free(); return None
    return bm


def wedge(a0, a1):
    a0, a1 = R(a0), R(a1)
    return [(Vector((0, 0, 0)), Vector((-math.sin(a0), math.cos(a0), 0))), (Vector((0, 0, 0)), Vector((math.sin(a1), -math.cos(a1), 0)))]


def band(z0, z1):
    return ([(Vector((0, 0, z0)), Vector((0, 0, 1)))] if z0 is not None else []) + ([(Vector((0, 0, z1)), Vector((0, 0, -1)))] if z1 is not None else [])


def make_piece(name, parent, parts, offset):
    crack = ks.MATS["Glow_Crack"]
    dst, mats = bmesh.new(), []
    for bm, m in parts:
        for mm in (m, crack):
            if mm not in mats: mats.append(mm)
        i_main, i_crack = mats.index(m), mats.index(crack)
        vmap = {v: dst.verts.new(v.co - offset) for v in bm.verts}
        for f in bm.faces:
            try: nf = dst.faces.new([vmap[v] for v in f.verts])
            except ValueError: continue
            nf.material_index = i_crack if f.material_index == 1 else i_main
            nf.smooth = f.smooth and f.material_index != 1
    bmesh.ops.recalc_face_normals(dst, faces=dst.faces)
    for e in dst.edges:
        if e.is_manifold and e.calc_face_angle(0.0) > R(35): e.smooth = False
    me = bpy.data.meshes.new(name)
    dst.to_mesh(me); dst.free()
    for m in mats: me.materials.append(m)
    o = link(bpy.data.objects.new(name, me), parent)
    ks.NO_JOIN.add(o)
    return o


def crack_path(bvh, theta, z, dz, rng, steps=10, reach=3.0, jump=0.17):
    pts, th = [], R(theta)
    for i in range(steps + 1):
        d = Vector((math.cos(th), math.sin(th), 0))
        hit = bvh.ray_cast(Vector((d.x * reach, d.y * reach, z)), -d, 2 * reach)
        if hit[0] is None: break
        p, n = hit[0], hit[1]
        if pts and (p - pts[-1][0]).length > jump: break
        pts.append((p.copy(), n.normalized()))
        z += dz * rng.uniform(0.7, 1.0)
        th += rng.uniform(-1, 1) * 0.1
    return pts


def strip(name, parent, pts, w0, w1):
    bm = bmesh.new()
    rows = []
    for i, (p, n) in enumerate(pts):
        t = (pts[min(i + 1, len(pts) - 1)][0] - pts[max(i - 1, 0)][0]).normalized()
        side = n.cross(t).normalized()
        w = w0 + (w1 - w0) * i / max(1, len(pts) - 1)
        q = p + n * 0.007
        rows.append((bm.verts.new(q + side * w), bm.verts.new(q - side * w), n))
    for i in range(len(rows) - 1):
        f = bm.faces.new((rows[i][0], rows[i][1], rows[i + 1][1], rows[i + 1][0]))
        f.normal_update()
        if f.normal.dot(rows[i][2] + rows[i + 1][2]) < 0: f.normal_flip()
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me); bm.free()
    me.materials.append(ks.MATS["Glow_Crack"])
    o = link(bpy.data.objects.new(name, me), parent)
    ks.NO_JOIN.add(o)
    return o


CRACK_SEEDS = [  # (angle, height, direction): first four = small warning (one per side), first eight = big warning
    (12, 0.07, 1), (102, 0.09, 1), (192, 0.07, 1), (282, 0.09, 1),
    (45, 1.25, -1), (135, 1.12, -1), (225, 1.22, -1), (315, 1.08, -1),
    (57, 0.06, 1), (147, 0.08, 1), (237, 0.06, 1), (327, 0.07, 1),
    (78, 0.36, 1), (168, 0.38, 1), (258, 0.36, 1), (348, 0.38, 1),
    (22, 0.62, 1), (202, 0.64, 1)]


def fractured_tower():
    vault = ks.world_vault()
    bpy.context.view_layer.update()
    groups = {}
    for o in ks.descendants(vault):
        if o.type != 'MESH': continue
        kind = classify(o)
        if kind is None: continue
        ks.bake_modifiers(o)
        bm = bmesh.new(); bm.from_mesh(o.data); bm.transform(o.matrix_world)
        groups.setdefault(kind, []).append((bm, o.data.materials[0]))
    # crack paths are traced on the intact hull before it is cut
    hull = bmesh.new()
    for kind, parts in groups.items():
        if kind in ("core", "ring"): continue
        for bm, _ in parts:
            vmap = {v: hull.verts.new(v.co) for v in bm.verts}
            for f in bm.faces:
                try: hull.faces.new([vmap[v] for v in f.verts])
                except ValueError: pass
    bvh = BVHTree.FromBMesh(hull)
    rng = random.Random(11)
    paths = [crack_path(bvh, th, z, 0.06 * d, rng) for th, z, d in CRACK_SEEDS]
    hull.free()
    for o in reversed(ks.descendants(vault)):
        bpy.data.objects.remove(o, do_unlink=True)

    root = E("CrystalTower_Fractured")
    pieces = E("Pieces", root)
    core = E("Core", root, (0, 0, 1.55))
    E("CoreLight", root, (0, 0, 1.55))
    n = 0
    def emit(kind, cells):
        nonlocal n
        for planes in cells:
            parts = [(c, m) for c, m in ((clip(bm, planes), m) for bm, m in groups.get(kind, [])) if c is not None]
            if parts:
                n += 1
                make_piece("Piece_%02d" % n, pieces, parts, Vector((0, 0, 0)))
    emit("base", [wedge(7 + i * 45, 52 + i * 45) for i in range(8)])
    emit("mid", [wedge(15 + i * 60, 75 + i * 60) for i in range(6)])
    emit("column", [wedge(40 + i * 120, 160 + i * 120) for i in range(3)])
    for k in range(4):
        emit("pillar%d" % k, [band(None, 0.75), band(0.75, 1.2), band(1.2, None)])
    for i in range(4):
        parts = [(c, m) for c, m in ((clip(bm, wedge(20 + i * 90, 110 + i * 90)), m) for bm, m in groups["core"]) if c is not None]
        if parts: make_piece("Core_%d" % (i + 1), core, parts, Vector((0, 0, 1.55)))
    ring = E("CoreRing", root, (0, 0, 1.55), mesh_name="CoreRing_Mesh")
    P("torus", ring, "Glow_Cyan", R=0.52, r=0.02, segs=48, rseg=6)
    P("torus", ring, "Hull_Light", rot=(R(70), 0, 0), R=0.6, r=0.015, segs=48, rseg=6)
    for parts in groups.values():
        for bm, _ in parts: bm.free()

    cracks = E("CrystalTower_Cracks")
    holder = E("Cracks", cracks)
    starts = {}
    for k, pts in enumerate(paths):
        if len(pts) < 4: continue
        third = max(2, (len(pts) - 1) // 3)
        cuts = [(0, third), (third, 2 * third), (2 * third, len(pts) - 1)]
        widths = [(0.06, 0.05), (0.05, 0.035), (0.035, 0.02)]
        for j, ((a, b), (w0, w1)) in enumerate(zip(cuts, widths)):
            if b - a < 1: continue
            name = "Crack_%02d_%d" % (k + 1, j + 1)
            strip(name, holder, pts[a:b + 1], w0, w1)
            starts[name] = pts[a][0] + pts[a][1] * 0.007
    return root, cracks, starts, n


# --------------------------------------------------------------------------------------------- fractured Core (Missions 2, 3)
CORE_SCALE = 1.5                                   # build_map_assets.data_vault_core scales the v2 vault by this


def classify_core(o, vault_parts):
    """The vault's own parts as in classify() (measured at vault scale); the Core's plinth, pylons and beacon."""
    if o in vault_parts:
        par = o.parent.name if o.parent else ""
        if par == "CrystalSlots": return None
        if par == "CoreCrystal": return "core"
        if par == "CoreRing": return "ring"
        vs = [o.matrix_world @ v.co / CORE_SCALE for v in o.data.vertices]
        c = sum(vs, Vector()) / len(vs)
        if math.hypot(c.x, c.y) > 0.3:
            return "pillar%d" % (round((math.degrees(math.atan2(c.y, c.x)) - 45) / 90) % 4)
        return "base" if c.z < 0.36 else "mid" if c.z < 0.6 else "column"
    vs = [o.matrix_world @ v.co for v in o.data.vertices]
    c = sum(vs, Vector()) / len(vs)
    if c.z > 2.9: return "beacon"
    if math.hypot(c.x, c.y) > 1.3:
        return "pylon%d" % (round((math.degrees(math.atan2(c.y, c.x)) - 30) / 60) % 6)
    return "plinth"


def fractured_core():
    import build_map_assets as bma                  # read-only reuse; its main() does not run on import
    vault_parts = set()
    world_vault = ks.world_vault
    def recording_vault():
        r = world_vault()
        vault_parts.update(ks.descendants(r))
        return r
    ks.world_vault = recording_vault
    try: model = bma.data_vault_core()
    finally: ks.world_vault = world_vault
    bpy.context.view_layer.update()
    s = CORE_SCALE
    groups = {}
    for o in ks.descendants(model):
        if o.type != 'MESH': continue
        kind = classify_core(o, vault_parts)
        if kind is None: continue
        ks.bake_modifiers(o)
        bm = bmesh.new(); bm.from_mesh(o.data); bm.transform(o.matrix_world)
        groups.setdefault(kind, []).append((bm, o.data.materials[0]))
    # crack paths on the vault hull only (the plinth hides its foot, the pylons stand in front of it)
    hull = bmesh.new()
    for kind in ("base", "mid", "column", "pillar0", "pillar1", "pillar2", "pillar3"):
        for bm, _ in groups.get(kind, []):
            vmap = {v: hull.verts.new(v.co) for v in bm.verts}
            for f in bm.faces:
                try: hull.faces.new([vmap[v] for v in f.verts])
                except ValueError: pass
    bvh = BVHTree.FromBMesh(hull)
    rng = random.Random(11)
    paths = [crack_path(bvh, th, max(z * s, 0.24), 0.06 * s * d, rng, reach=3.0 * s, jump=0.17 * s) for th, z, d in CRACK_SEEDS]
    hull.free()
    for o in reversed(ks.descendants(model)):
        bpy.data.objects.remove(o, do_unlink=True)

    core_z = 1.55 * s
    root = E("DataVault_Core_Fractured")
    pieces = E("Pieces", root)
    core = E("Core", root, (0, 0, core_z))
    E("CoreLight", root, (0, 0, core_z))
    n = 0
    def emit(kind, cells):
        nonlocal n
        for planes in cells:
            parts = [(c, m) for c, m in ((clip(bm, planes), m) for bm, m in groups.get(kind, [])) if c is not None]
            if parts:
                n += 1
                make_piece("Piece_%02d" % n, pieces, parts, Vector((0, 0, 0)))
    emit("plinth", [wedge(-22.5 + i * 45, 22.5 + i * 45) for i in range(8)])
    emit("base", [wedge(7 + i * 45, 52 + i * 45) for i in range(8)])
    emit("mid", [wedge(15 + i * 60, 75 + i * 60) for i in range(6)])
    emit("column", [wedge(40 + i * 120, 160 + i * 120) for i in range(3)])
    for k in range(4):
        emit("pillar%d" % k, [band(None, 0.75 * s), band(0.75 * s, 1.2 * s), band(1.2 * s, None)])
    for k in range(6):
        emit("pylon%d" % k, [band(None, 0.36), band(0.36, None)])
    emit("beacon", [wedge(0, 180), wedge(180, 360)])
    for i in range(4):
        parts = [(c, m) for c, m in ((clip(bm, wedge(20 + i * 90, 110 + i * 90)), m) for bm, m in groups["core"]) if c is not None]
        if parts: make_piece("Core_%d" % (i + 1), core, parts, Vector((0, 0, core_z)))
    ring = E("CoreRing", root, (0, 0, core_z), mesh_name="CoreRing_Mesh")
    P("torus", ring, "Glow_Cyan", R=0.52 * s, r=0.02 * s, segs=48, rseg=6)
    P("torus", ring, "Hull_Light", rot=(R(70), 0, 0), R=0.6 * s, r=0.015 * s, segs=48, rseg=6)
    for parts in groups.values():
        for bm, _ in parts: bm.free()

    cracks = E("DataVault_Core_Cracks")
    holder = E("Cracks", cracks)
    starts = {}
    for k, pts in enumerate(paths):
        if len(pts) < 4: continue
        third = max(2, (len(pts) - 1) // 3)
        cuts = [(0, third), (third, 2 * third), (2 * third, len(pts) - 1)]
        widths = [(0.06 * s, 0.05 * s), (0.05 * s, 0.035 * s), (0.035 * s, 0.02 * s)]
        for j, ((a, b), (w0, w1)) in enumerate(zip(cuts, widths)):
            if b - a < 1: continue
            name = "Crack_%02d_%d" % (k + 1, j + 1)
            strip(name, holder, pts[a:b + 1], w0, w1)
            starts[name] = pts[a][0] + pts[a][1] * 0.007
    return root, cracks, starts, n


# --------------------------------------------------------------------------------------------- main
def export(root):
    path = ks.export_fbx(root, OUT)
    lo, hi = ks.world_bounds(ks.descendants(root))
    print("[ANIM] exported %s  size %.2f x %.2f x %.2f  nodes %d" % (os.path.relpath(path, PROJECT), hi.x - lo.x, hi.y - lo.y, hi.z - lo.z, len(ks.descendants(root))))


def export_broken(label, build):
    reset(label)
    tower, cracks, starts, n = build()
    ks.finalize(tower)
    ks.finalize(cracks)
    for o in ks.descendants(cracks):                    # crack origin at its start point (grows from there)
        if o.name in starts:
            want = (FLIP @ starts[o.name].to_4d()).to_3d()
            delta = want - o.location
            o.data.transform(Matrix.Translation(-delta))
            o.location = want
    export(tower)
    export(cracks)
    print("[ANIM]", label, "pieces", n, "+ core shards", len([o for o in ks.descendants(tower) if o.name.startswith("Core_")]),
          " crack strips", len(starts), " cracks", sorted({int(k.split("_")[1]) for k in starts}))


def main():
    os.makedirs(OUT, exist_ok=True)
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    if "--core-only" not in argv:
        for name, fn in (("Spider", spider), ("Tank", tank)):
            reset(name)
            root = fn()
            ks.finalize(root)
            export(root)
        export_broken("Tower", fractured_tower)
    export_broken("Core", fractured_core)
    print("[ANIM] DONE")


if __name__ == "__main__":
    main()
