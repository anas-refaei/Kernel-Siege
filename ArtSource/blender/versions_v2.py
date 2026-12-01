"""
Kernel Siege art v2 - version snapshots and the "choose sheet".
Plain Python (needs Pillow for the sheet). ArtSource/versions/ is git-ignored: Git history and the
art-* tags already keep every version, these folders are local working copies for comparing.

    python versions_v2.py save v1_original   --commit art-v1 --exports Assets/Art/Models --previews ArtSource/previews
    python versions_v2.py save step1_towers  --commit art-step1
    python versions_v2.py save step2_cores                      (no --commit = current exports_v2 + previews_v2)
    python versions_v2.py sheet                                 (renders missing cells, writes _ChooseSheet.png)

Layout:  ArtSource/versions/<name>/<Towers|Enemies|World|Items|FX>/*.fbx
         ArtSource/versions/<name>/previews/*.png      (that version's previews and comparisons)
         ArtSource/versions/<name>/cells/<Model>.png   (game-camera cell, 100% size, rendered once)
         ArtSource/versions/_order.txt                 (column order = save order)
A version folder is never overwritten: 'save' refuses if it already exists.
"""
import os, shutil, subprocess, sys

HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.abspath(os.path.join(HERE, "..", ".."))
VERSIONS = os.path.join(PROJECT, "ArtSource", "versions")
ORDER = os.path.join(VERSIONS, "_order.txt")
BLENDER = os.environ.get("KS_BLENDER", r"D:\unity\blender.exe")
SUBS = ["Towers", "Enemies", "World", "Items", "FX"]

def git(*args, data=None):
    return subprocess.run(["git", *args], cwd=PROJECT, input=data, capture_output=True, check=True).stdout

def from_commit(commit, prefix, dest, keep=lambda f: True):
    """Copy every file under <prefix> at <commit> into dest (LFS pointers are resolved to real files)."""
    n = 0
    for f in git("ls-tree", "-r", "--name-only", commit, "--", prefix).decode().splitlines():
        if f.endswith(".meta") or not keep(f):
            continue
        data = git("show", f"{commit}:{f}")
        if data.startswith(b"version https://git-lfs"):
            data = git("lfs", "smudge", data=data)
        out = os.path.join(dest, os.path.relpath(f, prefix))
        os.makedirs(os.path.dirname(out), exist_ok=True)
        with open(out, "wb") as fh:
            fh.write(data)
        n += 1
    return n

def from_folder(src, dest, keep=lambda f: True):
    n = 0
    for root, _, files in os.walk(src):
        for f in files:
            if f.endswith(".meta") or not keep(f):
                continue
            out = os.path.join(dest, os.path.relpath(os.path.join(root, f), src))
            os.makedirs(os.path.dirname(out), exist_ok=True)
            shutil.copy2(os.path.join(root, f), out)
            n += 1
    return n

def order():
    if not os.path.exists(ORDER):
        return []
    return [l.strip() for l in open(ORDER, encoding="utf-8") if l.strip()]

def save(name, commit=None, exports="ArtSource/exports_v2", previews="ArtSource/previews_v2"):
    dest = os.path.join(VERSIONS, name)
    if os.path.exists(dest):
        sys.exit(f"versions/{name} already exists - versions are never overwritten.")
    fbx = lambda f: f.lower().endswith(".fbx")
    png = lambda f: f.lower().endswith(".png")
    if commit:
        a = from_commit(commit, exports, dest, fbx)
        b = from_commit(commit, previews, os.path.join(dest, "previews"), png)
    else:
        a = from_folder(os.path.join(PROJECT, exports), dest, fbx)
        b = from_folder(os.path.join(PROJECT, previews), os.path.join(dest, "previews"), png)
    os.makedirs(VERSIONS, exist_ok=True)
    with open(ORDER, "a", encoding="utf-8") as fh:
        fh.write(name + "\n")
    print(f"saved versions/{name}: {a} FBX, {b} images" + (f" (from {commit})" if commit else " (from working tree)"))

def sheet():
    names = order()
    script = os.path.join(HERE, "compare_v2.py")
    for n in names:   # render only the cells a version does not have yet (cached per version)
        r = subprocess.run([BLENDER, "-b", "--factory-startup", "--python", script, "--", "--cells", os.path.join(VERSIONS, n)],
                           capture_output=True, text=True)
        # Blender exits with 0 even when the Python script fails, so check the log and the output
        if "Traceback" in r.stdout + r.stderr or "Error:" in r.stdout:
            sys.exit("cell rendering failed for " + n + ":\n" + (r.stdout + r.stderr)[-2000:])
        expected = sum(1 for s in SUBS if os.path.isdir(os.path.join(VERSIONS, n, s))
                       for f in os.listdir(os.path.join(VERSIONS, n, s)) if f.endswith(".fbx"))
        cells = os.path.join(VERSIONS, n, "cells")
        got = len(os.listdir(cells)) if os.path.isdir(cells) else 0
        if got < expected:
            sys.exit(f"{n}: only {got} of {expected} cells were rendered")
    from PIL import Image, ImageDraw, ImageFont
    def font(s):
        for f in ("arialbd.ttf", "arial.ttf"):
            try: return ImageFont.truetype(f, s)
            except OSError: pass
        return ImageFont.load_default()
    models = []
    for n in names:
        for sub in SUBS:
            d = os.path.join(VERSIONS, n, sub)
            for f in sorted(os.listdir(d)) if os.path.isdir(d) else []:
                m = (sub, f[:-4])
                if f.endswith(".fbx") and m not in models:
                    models.append(m)
    models.sort(key=lambda m: (SUBS.index(m[0]), m[1]))
    cell, head, left = 264, 56, 190          # cells are 260 px renders pasted 1:1 (100% size, no scaling)
    img = Image.new("RGB", (left + cell * len(names), head + cell * len(models)), (12, 15, 24))
    d = ImageDraw.Draw(img)
    for j, n in enumerate(names):
        d.text((left + j * cell + 10, 16), n, font=font(19), fill=(110, 230, 255))
    for i, (sub, m) in enumerate(models):
        y = head + i * cell
        d.text((10, y + cell // 2 - 10), m, font=font(17), fill=(235, 240, 248))
        for j, n in enumerate(names):
            p = os.path.join(VERSIONS, n, "cells", m + ".png")
            x = left + j * cell
            if os.path.exists(p):
                img.paste(Image.open(p).convert("RGB"), (x + 2, y + 2))
            else:
                d.text((x + 70, y + cell // 2 - 8), "(not in this version)", font=font(12), fill=(110, 120, 135))
        d.line([(0, y), (img.width, y)], fill=(40, 48, 62))
    for j in range(len(names) + 1):
        d.line([(left + j * cell, 0), (left + j * cell, img.height)], fill=(40, 48, 62))
    d.text((10, 16), "game camera, 100%", font=font(14), fill=(150, 160, 175))
    out = os.path.join(VERSIONS, "_ChooseSheet.png")
    img.save(out)
    print("wrote", out, f"({len(models)} models x {len(names)} versions)")

if __name__ == "__main__":
    a = sys.argv[1:]
    if not a or a[0] not in ("save", "sheet"):
        sys.exit(__doc__)
    if a[0] == "sheet":
        sheet()
    else:
        opt = lambda k, d=None: a[a.index(k) + 1] if k in a else d
        save(a[1], opt("--commit"), opt("--exports", "ArtSource/exports_v2"), opt("--previews", "ArtSource/previews_v2"))
