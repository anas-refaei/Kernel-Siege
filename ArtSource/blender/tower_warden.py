"""
Kernel Siege - THE WARDEN (Preemptive Priority tower, Mission 3), Blender 5.x.

The Guardian's family (same stepped base, priority crown, crystal core), with its own silhouette so it never
reads as a recoloured Guardian:
  * rose-pink paint + hot-pink glow (the Guardian is gold; enemies are dark purple with magenta rims, so the
    Warden uses a light, pastel paint that stands out against them),
  * a faceted octagonal helm with a glowing visor slit (Guardian: round dome),
  * TWIN barrels (Guardian: one) - it drops its target at once for a more urgent one,
  * two swept-back horns (Guardian: three upright crown fins),
  * a VERTICAL "interrupt" halo around the crystal (Guardian: flat ring),
  * four leaning shield fins round the column (Guardian: four upright pylons).
Tier 2 (promoted, Mk II) adds a Gyro of three orbiting interrupt shards (TowerView spins any node called Gyro),
taller horns and lit shield tips.

Uses the v2 builder's helpers and conventions (front modelled at -Y, finalize() turns it to +Y, Z-up export,
Unity bakes the axis conversion).

    blender -b --factory-startup --python tower_warden.py -- [--out DIR] [--no-render]
Default output: Assets/Art/Models/Tiers/Towers/Tower_Warden_T1.fbx and _T2.fbx,
previews in ArtSource/previews_v2/Tower_Warden_T1.png / _T2.png.
"""
import os, sys
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.dont_write_bytecode = True
import bpy
import build_kernel_siege_assets_v2 as B   # main() only runs when it is the script itself

R = B.R
argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = argv[argv.index("--out") + 1] if "--out" in argv else os.path.join(B.PROJECT, "Assets", "Art", "Models", "Tiers", "Towers")
PREVIEWS = argv[argv.index("--previews") + 1] if "--previews" in argv else B.PREVIEW_DIR
RENDER = "--no-render" not in argv

PAINT = (1.00, 0.46, 0.74)     # pastel rose pink (UI colour of the Warden: 1, 0.42, 0.78)
GLOW = (1.00, 0.00, 0.42)      # hot pink, hue-safe (green 0, blue x 3.2 bright ~ 1.3 keeps it pink, not white)

def add_materials():
    def mat(name, color, metal, rough, emit=None, strength=0.0, coat=0.0):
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
        m.diffuse_color = (*color, 1.0); m.metallic = metal; m.roughness = rough
        B.MATS[name] = m
    mat("Paint_Warden", PAINT, 0.45, 0.30, coat=0.6)
    for name, s in (("Glow_Warden", 2.4), ("Glow_Warden_Bright", 3.4), ("Glow_Core_Warden", 3.4)):
        mat(name, GLOW, 0.0, 0.3, emit=GLOW, strength=s)       # names contain "Glow": dimmed when idle
    mat("Crystal_Warden", (1.00, 0.30, 0.62), 0.0, 0.05, emit=(1.00, 0.10, 0.50), strength=1.8, coat=1.0)

def tower_warden(tier):
    k = "Warden"; paint = "Paint_" + k; gb = "Glow_" + k + "_Bright"
    P = B.P; E = B.E
    root = E("Tower_Warden", mesh_name="Base_Mesh")
    base = B.tower_base(root, k, 0.72)
    # four shield fins round the column, leaning out (pointed tops); lit tips on Mk II
    for i, a, x, y in B.ring_of(4, 0.57, R(45)):
        P("box", base, "Hull_Light", loc=(x, y, 0.6), rot=(0, 0, a), size=(0.06, 0.3, 0.42), taper=(1.0, 0.3), shift=(x * 1.2, y * 0.15), bevel=0.012)
        P("box", base, gb, loc=(x * 1.08, y * 1.08, 0.6), rot=(0, 0, a), size=(0.014, 0.05, 0.32), taper=(1.0, 0.4), shift=(x * 4.0, y * 0.4), bevel=0)
        if tier >= 2:
            P("sphere", base, gb, loc=(x * 1.22, y * 1.22, 0.83), size=(0.06, 0.06, 0.06), segs=10)

    pv = E("TurretPivot", root, (0, 0, 0.76), mesh_name="Turret")
    P("torus", pv, "Hull_Dark", loc=(0, 0, 0.05), R=0.36, r=0.06, segs=32, rseg=10)
    # faceted octagonal helm
    P("cyl", pv, "Hull_Dark", loc=(0, 0, 0.04), rot=(0, 0, R(22.5)), size=(0.8, 0.8, 0.07), segs=8, bevel=0.01)
    P("cyl", pv, gb, loc=(0, 0, 0.09), rot=(0, 0, R(22.5)), size=(0.82, 0.82, 0.025), segs=8, bevel=0)
    P("cyl", pv, paint, loc=(0, 0, 0.27), rot=(0, 0, R(22.5)), size=(0.76, 0.76, 0.34), segs=8, taper=(0.62, 0.62), bevel=0.02)
    P("cyl", pv, "Hull_Mid", loc=(0, 0, 0.46), rot=(0, 0, R(22.5)), size=(0.46, 0.46, 0.05), segs=8, bevel=0.01)
    # visor: a light plate with a glowing slit on the front facet
    P("box", pv, "Hull_Light", loc=(0, -0.3, 0.27), rot=(R(-22), 0, 0), size=(0.4, 0.06, 0.17), taper=(0.8, 1), bevel=0.015)
    P("box", pv, gb, loc=(0, -0.335, 0.28), rot=(R(-22), 0, 0), size=(0.3, 0.012, 0.04), bevel=0)
    # twin barrels on a bridge
    P("box", pv, "Hull_Dark", loc=(0, -0.48, 0.2), size=(0.36, 0.2, 0.1), bevel=0.012)
    for s in (-1, 1):
        P("cyl", pv, "Hull_Mid", loc=(s * 0.11, -0.6, 0.2), rot=(R(90), 0, 0), size=(0.12, 0.12, 0.38), segs=12, bevel=0.01)
        P("cyl", pv, "Trim", loc=(s * 0.11, -0.8, 0.2), rot=(R(90), 0, 0), size=(0.16, 0.16, 0.06), segs=12, bevel=0.006)
        P("sphere", pv, gb, loc=(s * 0.11, -0.84, 0.2), size=(0.085, 0.085, 0.085), segs=12)
    # two swept-back horns
    horn = 0.62 if tier < 2 else 0.74
    for s in (-1, 1):
        P("box", pv, paint, loc=(s * 0.2, 0.12, 0.44 + horn / 2), size=(0.09, 0.2, horn), taper=(0.3, 0.35), shift=(s * 2.6, 0.7), bevel=0.012)
        P("sphere", pv, gb, loc=(s * (0.2 + 0.09 * 2.6 * 1.0), 0.12 + 0.2 * 0.7, 0.44 + horn + 0.01), size=(0.07, 0.07, 0.07), segs=10)
    # core (pulses), crystal and the vertical interrupt halo round it
    P("sphere", pv, "Glow_Core_" + k, loc=(0, 0.08, 0.5), size=(0.26, 0.26, 0.26), segs=20, name="Warden_Core", join=False)
    P("gem", pv, "Crystal_Warden", loc=(0, 0.08, 0.78), size=(0.2, 0.2, 0.42), smooth=False)
    P("torus", pv, gb, loc=(0, 0.08, 0.78), rot=(R(90), 0, 0), R=0.25, r=0.02, segs=36, rseg=6)
    for z in (0.53, 1.03):
        P("box", pv, gb, loc=(0, 0.08, z), size=(0.05, 0.05, 0.08), bevel=0)
    if tier >= 2:
        gy = E("Gyro", pv, (0, 0.08, 0.78), mesh_name="Gyro_Mesh")
        for i, a, x, y in B.ring_of(3, 0.44, R(90)):
            P("gem", gy, gb, loc=(x, y, 0), rot=(0, R(90), a), size=(0.07, 0.07, 0.18), smooth=False)
        P("torus", gy, "Glow_Warden", loc=(0, 0, 0), R=0.44, r=0.008, segs=48, rseg=4)
    B.E("MuzzlePoint", pv, (0, -0.86, 0.2))
    B.scale_group(pv, 1.1)
    return root

def main():
    os.makedirs(OUT, exist_ok=True)
    for tier in (1, 2):
        B.reset_scene()
        add_materials()
        B.new_collection("Towers_Tower_Warden")
        root = tower_warden(tier)
        B.finalize(root)
        path = os.path.join(OUT, "Tower_Warden_T%d.fbx" % tier)   # file name = Unity model name
        os.replace(B.export_fbx(root, OUT), path)
        lo, hi = B.world_bounds(B.descendants(root))
        print("[KS] exported", path, "height %.3f footprint %.2f x %.2f" % (hi.z, hi.x - lo.x, hi.y - lo.y))
        if RENDER:
            os.makedirs(PREVIEWS, exist_ok=True)
            _, floor, cam = B.setup_render()
            if "--use-cycles" in argv:
                B.SCENE.render.engine = 'CYCLES'; B.SCENE.cycles.samples = 24; B.SCENE.cycles.device = 'CPU'
            B.SCENE.render.resolution_x = B.SCENE.render.resolution_y = 600
            B.render_asset(root, cam, floor, os.path.join(PREVIEWS, "Tower_Warden_T%d.png" % tier))

if __name__ == "__main__":
    main()
