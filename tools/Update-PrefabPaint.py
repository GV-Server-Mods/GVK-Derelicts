"""Move COALITION-style grids' paint onto the S'jet palette (GVK-Settings#823).

Grids: every [COAL] prefab, the four NPC_REPAINT wrecks and every store prefab except the KHAANEPH-style ones (Caiman,
Croc and Gator rovers, Siege Cruiser and Siege Cruiser H2). Projector copies inside a file are changed the same way.

Each ColorMaskHSV is turned into real HSV first (h = x, s = clamp(y + 0.8), v = clamp(z + 0.45); MyColorPickerConstants),
then the first matching rule applies (owner, 2026-11-28; palette in se-dev-kharak references/faction-palette.md):
- Yellow (hue 0.09 to 0.16, s >= 0.45, v >= 0.6) -> Ochre Yellow
- Orange (hue 0.03 to under 0.09, s >= 0.6, v >= 0.6) -> Coalition Orange, except on YELLOW_BODY grids (the Subawu Rover's
  hull was amber 0.086, which the owner wants yellow, 2026-12-19), where it becomes Ochre Yellow
- Near-black grey (s <= 0.05, v 0.14 to 0.21) -> Dark Charcoal
- Black (s <= 0.05, v under 0.14) under Battered_Armor -> Dark Charcoal (it renders as trim grey with that skin)
- White (s <= 0.05, v >= 0.8) -> Off-White
Anything else is left alone: black running gear under other skins, mid greys, reds, blues and the weathered stations'
browns. Only ColorMaskHSV changes, never SkinSubtypeId.

Usage (from the repo root): python tools/Update-PrefabPaint.py [--check]
--check lists what it would change and exits 1 if anything is left, without writing. Files keep their BOM and line
endings.
"""
import argparse
import re
import sys
from collections import Counter
from pathlib import Path

ARGS = argparse.ArgumentParser()
ARGS.add_argument("--check", action="store_true")
CHECK = ARGS.parse_args().check

ROOT = Path(__file__).resolve().parents[1]
DATA = ROOT / "Content/Data"
KHAANEPH_STORE = {"Caiman Rover", "Croc Rover", "Gator Rover", "Siege Cruiser", "Siege Cruiser H2"}
YELLOW_BODY = {"Subawu Rover"}  # store grids whose orange blocks are the hull and so take Ochre Yellow
# Derelict wrecks still in the old pale yellow, repainted on purpose (owner, 2026-12-19); the other NPC grids stay.
NPC_REPAINT = {"NWM Battlecruiser", "NWM Support Cruiser", "NWM Patria", "NLO Ammo Cache"}

OCHRE = ("0.090", "-0.120", "0.414")
ORANGE = ("0.053", "0.074", "0.389")
CHARCOAL = ("0.583", "-0.715", "-0.266")
OFF_WHITE = ("0.13", "-0.761", "0.452")

MASK = re.compile(r'<ColorMaskHSV x="([^"]*)" y="([^"]*)" z="([^"]*)" />(\s*<SkinSubtypeId>([^<]*)</SkinSubtypeId>)?')


def target(x, y, z, skin, yellow_body=False):
    h = x
    s = min(1.0, max(0.0, y + 0.8))
    v = min(1.0, max(0.0, z + 0.45))
    if 0.09 <= h <= 0.16 and s >= 0.45 and v >= 0.6:
        return OCHRE
    if 0.03 <= h < 0.09 and s >= 0.6 and v >= 0.6:
        return OCHRE if yellow_body else ORANGE
    if s <= 0.05 and 0.14 <= v <= 0.21:
        return CHARCOAL
    if s <= 0.05 and v < 0.14 and skin == "Battered_Armor":
        return CHARCOAL
    if s <= 0.05 and v >= 0.8:
        return OFF_WHITE
    return None


def same(a, b):
    return all(abs(float(p) - float(q)) < 1e-4 for p, q in zip(a, b))


def files():
    for f in sorted((DATA / "Prefabs").glob("*.sbc")):
        if "[COAL]" in f.name or f.stem in NPC_REPAINT:
            yield f
    for f in sorted((DATA / "StorePrefabs").glob("*.sbc")):
        if f.stem not in KHAANEPH_STORE:
            yield f


def main():
    left = 0
    totals = Counter()
    for f in files():
        raw = f.read_bytes()
        bom = raw.startswith(b"\xef\xbb\xbf")
        text = raw[3:].decode("utf-8") if bom else raw.decode("utf-8")
        changed = Counter()

        def fix(m):
            x, y, z = m.group(1), m.group(2), m.group(3)
            new = target(float(x), float(y), float(z), m.group(5) or "", f.stem in YELLOW_BODY)
            if new is None or same((x, y, z), new):
                return m.group(0)
            changed[new] += 1
            return '<ColorMaskHSV x="%s" y="%s" z="%s" />%s' % (new + (m.group(4) or "",))

        out = MASK.sub(fix, text)
        n = sum(changed.values())
        if not n:
            continue
        left += n
        totals.update(changed)
        print("%s: %d block(s) to repaint" % (f.relative_to(ROOT).as_posix(), n))
        if not CHECK:
            f.write_bytes((b"\xef\xbb\xbf" if bom else b"") + out.encode("utf-8"))
    names = {OCHRE: "Ochre Yellow", ORANGE: "Coalition Orange", CHARCOAL: "Dark Charcoal", OFF_WHITE: "Off-White"}
    for k, c in totals.items():
        print("  %s: %d" % (names[k], c))
    if CHECK and left:
        print("%d block(s) off the S'jet palette; run python tools/Update-PrefabPaint.py" % left)
        return 1
    print("%d block(s) %s." % (left, "repainted" if left else "off the palette: none"))
    return 0


if __name__ == "__main__":
    sys.exit(main())
