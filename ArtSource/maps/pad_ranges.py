"""Range tiles per platform pad for a Kernel Siege level (Defense Campaign).

Rule (agreed for Mission 1): each pad covers the road tiles nearest to its platform centre -
the nearest 4 tiles, plus the tiles tied (same distance) with the 4th, at most 5. A tie group
that does not fit in 5 is cut at 4 (lower road index first). Distances: platform position to
tile centre in the XZ plane, rounded to 1e-6.

    python pad_ranges.py                      # print the lists for level1_power_on_v2.json
    python pad_ranges.py LEVEL.json --write MISSION.json   # replace the "pads" block of a mission file

Plain Python 3, no packages. Read-only on the level file.
"""
import json
import math
import re
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
NEAREST = 4
MAX_TILES = 5


def pad_ranges(level):
    tiles = [(w["i"], w["x"], w["z"]) for w in level["road"]["waypoints"]]
    result = []
    for p in level["platforms"]:
        px, _, pz = p["position"]
        ranked = sorted((round(math.hypot(x - px, z - pz), 6), i) for i, x, z in tiles)
        picked = ranked[:NEAREST]
        cut = picked[-1][0]
        ties = [r for r in ranked[NEAREST:] if r[0] == cut]
        if len(picked) + len(ties) <= MAX_TILES:
            picked += ties
        result.append((p["spot"], sorted(i for _, i in picked), [d for d, _ in picked]))
    return result


def pads_block(ranges, indent="  "):
    rows = [indent * 2 + '{"pad": %d, "rangeTiles": [%s]}' % (spot, ", ".join(map(str, tiles)))
            for spot, tiles, _ in ranges]
    return '"pads": [\n' + ",\n".join(rows) + "\n" + indent + "]"


def main(argv):
    level_path = Path(argv[1]) if len(argv) > 1 and not argv[1].startswith("--") else HERE / "level1_power_on_v2.json"
    level = json.loads(level_path.read_text(encoding="utf-8"))
    ranges = pad_ranges(level)
    for spot, tiles, dists in ranges:
        print("pad %d: tiles %s  (distances %s)" % (spot, tiles, ", ".join("%.2f" % d for d in dists)))
    if "--write" in argv:
        mission_path = Path(argv[argv.index("--write") + 1])
        text = mission_path.read_text(encoding="utf-8")
        new, n = re.subn(r'"pads"\s*:\s*\[.*?\n\s*\]', pads_block(ranges), text, count=1, flags=re.S)
        if n != 1:
            sys.exit("no \"pads\" block found in " + str(mission_path))
        json.loads(new)  # still valid JSON
        mission_path.write_text(new, encoding="utf-8", newline="\n")
        print("wrote pads into", mission_path)


if __name__ == "__main__":
    main(sys.argv)
