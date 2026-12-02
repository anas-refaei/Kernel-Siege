"""
Kernel Siege MAP ART - version snapshots and the extended choose sheet.
Wraps versions_v2.py (not modified): same ArtSource/versions/ folder, same never-overwrite rule,
same _order.txt, and the same _ChooseSheet.png - extended with the map folders.

    python versions_map.py save map_m1_rocks --commit art-map-m1     (snapshot of exports_map + previews_map)
    python versions_map.py sheet                                     (renders missing cells, rewrites _ChooseSheet.png)

Cells: v2 folders (Towers/Enemies/World/Items/FX) are rendered by compare_v2.py, map folders
(Rocks/Road/Ground/Background/Levels) by compare_map.py. Both cache cells per version. Map models too big
for a 100%-size cell (clouds, far islands, whole levels) are scaled to fit and labelled "scaled".
"""
import os, subprocess, sys
sys.dont_write_bytecode = True
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import versions_v2 as vv                     # read-only reuse

MAP_SUBS = ["Rocks", "Road", "Ground", "Background", "FX", "Structures", "Levels"]
ALL_SUBS = vv.SUBS + [m for m in MAP_SUBS if m not in vv.SUBS]     # 'FX' exists in both (M5b rings)

def save(name, commit=None):
    vv.save(name, commit, exports="ArtSource/exports_map", previews="ArtSource/previews_map")

def run_cells(script, folder):
    r = subprocess.run([vv.BLENDER, "-b", "--factory-startup", "--python", os.path.join(HERE, script), "--", "--cells", folder],
                       capture_output=True, text=True)
    if "Traceback" in r.stdout + r.stderr or "Error:" in r.stdout:
        sys.exit(script + " failed for " + folder + ":\n" + (r.stdout + r.stderr)[-2000:])

def sheet():
    from PIL import Image, ImageDraw, ImageFont
    names = vv.order()
    for n in names:
        folder = os.path.join(vv.VERSIONS, n)
        run_cells("compare_v2.py", folder)
        run_cells("compare_map.py", folder)
        expected = sum(1 for s in ALL_SUBS if os.path.isdir(os.path.join(folder, s))
                       for f in os.listdir(os.path.join(folder, s)) if f.endswith(".fbx"))
        cells = os.path.join(folder, "cells")
        got = len([f for f in os.listdir(cells) if f.endswith(".png")]) if os.path.isdir(cells) else 0
        if got < expected:
            sys.exit(f"{n}: only {got} of {expected} cells were rendered")

    def font(s):
        for f in ("arialbd.ttf", "arial.ttf"):
            try: return ImageFont.truetype(f, s)
            except OSError: pass
        return ImageFont.load_default()
    models = []
    for n in names:
        for sub in ALL_SUBS:
            d = os.path.join(vv.VERSIONS, n, sub)
            for f in sorted(os.listdir(d)) if os.path.isdir(d) else []:
                if f.endswith(".fbx") and (sub, f[:-4]) not in models:
                    models.append((sub, f[:-4]))
    models.sort(key=lambda m: (ALL_SUBS.index(m[0]), m[1]))
    cell, head, left = 264, 56, 190
    img = Image.new("RGB", (left + cell * len(names), head + cell * len(models)), (12, 15, 24))
    d = ImageDraw.Draw(img)
    for j, n in enumerate(names):
        d.text((left + j * cell + 10, 16), n, font=font(17), fill=(110, 230, 255))
    for i, (sub, m) in enumerate(models):
        y = head + i * cell
        d.text((10, y + cell // 2 - 10), m, font=font(16), fill=(235, 240, 248))
        for j, n in enumerate(names):
            p = os.path.join(vv.VERSIONS, n, "cells", m + ".png")
            x = left + j * cell
            if os.path.exists(p):
                img.paste(Image.open(p).convert("RGB"), (x + 2, y + 2))
                if os.path.exists(p[:-4] + ".scaled"):
                    d.text((x + 8, y + cell - 24), "scaled", font=font(13), fill=(255, 200, 90))
            else:
                d.text((x + 70, y + cell // 2 - 8), "(not in this version)", font=font(12), fill=(110, 120, 135))
        d.line([(0, y), (img.width, y)], fill=(40, 48, 62))
    for j in range(len(names) + 1):
        d.line([(left + j * cell, 0), (left + j * cell, img.height)], fill=(40, 48, 62))
    d.text((10, 16), "game camera, 100%", font=font(14), fill=(150, 160, 175))
    out = os.path.join(vv.VERSIONS, "_ChooseSheet.png")
    img.save(out)
    print("wrote", out, f"({len(models)} models x {len(names)} versions)")

if __name__ == "__main__":
    a = sys.argv[1:]
    if not a or a[0] not in ("save", "sheet"):
        sys.exit(__doc__)
    if a[0] == "sheet":
        sheet()
    else:
        save(a[1], a[a.index("--commit") + 1] if "--commit" in a else None)
