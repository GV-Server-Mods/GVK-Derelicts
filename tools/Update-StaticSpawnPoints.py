"""Keep every static encounter spawnable: the spawn point zone, remote distances and zone allow-lists.

1. Writes Content/Data/Encounters/GVK-Universal-Zone-StaticSpawnPoints.sbc: one persistent MES zone with a 25 m bubble
   on every [StaticEncounter:true] group's TriggerCoords, allowing every static faction. MES allows a faction at a
   point when any zone there allows it (ZoneManager.GetAllowedSpawns), so a fight zone (Known Player Location) of
   another faction over a static's trigger point can no longer refuse it.
2. Works out each static's Remote Control position (the remote its behavior runs on, placed the way the game places
   a prefab with ForceExactPositionAndOrientation) and checks RemoteControlCodeMinDistance: above the distance to the
   static's own remote, so a reset can't spawn a duplicate on a standing copy, and below the nearest other static's
   remote with the same code, so a neighbour can't block it.
3. Checks that a static whose trigger point is inside a persistent zone with AllowedSpawnGroups is on that list (MES
   applies the list even with UseAllowedSpawnGroups:false).

Usage (from the repo root): python tools/Update-StaticSpawnPoints.py [--check] [--remotes]
--check writes nothing and exits 1 on a stale zone file or a failed check. --remotes prints the remote table.
"""
import argparse
import math
import re
import sys
import xml.etree.ElementTree as ET
from dataclasses import dataclass
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
ENCOUNTERS = ROOT / "Content/Data/Encounters"
PREFABS = ROOT / "Content/Data/Prefabs"
ZONE_FILE = ENCOUNTERS / "GVK-Universal-Zone-StaticSpawnPoints.sbc"
ZONE_ID = "GVK-Zone-StaticSpawnPoints"
BUBBLE_RADIUS = 25
GRID_SIZE = {"Large": 2.5, "Small": 0.5}
VECTOR = re.compile(r"\{X:([-\d.Ee]+) Y:([-\d.Ee]+) Z:([-\d.Ee]+)\}")
XSI = "{http://www.w3.org/2001/XMLSchema-instance}type"

Vec = tuple[float, float, float]
Matrix = list[list[float]]


@dataclass
class Static:
    name: str
    faction: str
    trigger: Vec
    position: Vec
    forward: Vec
    up: Vec
    prefab: str
    behavior: str
    code: str
    min_distance: float
    remote: Vec | None = None
    remote_code: str = ""


@dataclass
class Zone:
    name: str
    centres: list[tuple[Vec, float]]
    allowed_groups: list[str]


def strip_comments(text: str) -> str:
    return re.sub(r"<!--.*?-->", "", text, flags=re.S)


def tags(description: str) -> dict[str, list[str]]:
    found: dict[str, list[str]] = {}
    for tag in re.findall(r"\[([^\]]*)\]", description):
        if ":" in tag:
            key, value = tag.split(":", 1)
            found.setdefault(key.strip(), []).append(value.strip())
    return found


def vector(text: str) -> Vec:
    match = VECTOR.search(text)
    if match is None:
        raise ValueError("not a vector: " + text)
    x, y, z = (float(v) for v in match.groups())
    return x, y, z


def encounter_files() -> list[Path]:
    return sorted(p for p in ENCOUNTERS.rglob("*.sbc") if p != ZONE_FILE)


def load_statics() -> list[Static]:
    statics = []
    for path in encounter_files():
        text = strip_comments(path.read_text(encoding="utf-8-sig"))
        for block in re.findall(r"<SpawnGroup>(.*?)</SpawnGroup>", text, re.S):
            if "[StaticEncounter:true]" not in block:
                continue
            statics.append(static_from_block(block))
    return statics


def static_from_block(block: str) -> Static:
    found = tags(re.search(r"<Description>(.*?)</Description>", block, re.S).group(1))
    prefab = re.search(r'<Prefab SubtypeId="([^"]+)"', block).group(1)
    behavior = re.search(r"<Behaviour>([^<]*)</Behaviour>", block)
    return Static(
        name=re.search(r"<SubtypeId>([^<]+)</SubtypeId>", block).group(1),
        faction=found["FactionOwner"][0],
        trigger=vector(found["TriggerCoords"][0]),
        position=vector(found["StaticEncounterCoords"][0]),
        forward=vector(found["StaticEncounterForward"][0]),
        up=vector(found["StaticEncounterUp"][0]),
        prefab=prefab,
        behavior=behavior.group(1).strip() if behavior else "",
        code=found["RemoteControlCode"][0] if found.get("UseRemoteControlCodeRestrictions") == ["true"] else "",
        min_distance=float(found.get("RemoteControlCodeMinDistance", ["-1"])[0]),
    )


def load_profiles() -> tuple[dict[str, str], list[Zone]]:
    """Each behavior's Remote Control code, and every persistent zone."""
    codes: dict[str, str] = {}
    zones: list[Zone] = []
    for path in encounter_files():
        text = strip_comments(path.read_text(encoding="utf-8-sig"))
        for block in re.findall(r"<EntityComponent[^>]*>(.*?)</EntityComponent>", text, re.S):
            name = re.search(r"<SubtypeId>([^<]+)</SubtypeId>", block).group(1)
            description = re.search(r"<Description>(.*?)</Description>", block, re.S)
            found = tags(description.group(1)) if description else {}
            if "[RivalAI Behavior]" in block and "RemoteControlCode" in found:
                codes[name] = found["RemoteControlCode"][0]
            if "[MES Zone]" in block and found.get("Persistent") == ["true"]:
                zones.append(zone_from_tags(name, found))
    return codes, zones


def zone_from_tags(name: str, found: dict[str, list[str]]) -> Zone:
    centres = [(vector(found["Coordinates"][0]), float(found["Radius"][0]))]
    for pair in found.get("CoordinateRadiusPairs", []):
        centres.append((vector(pair), float(pair.rsplit(",", 1)[1])))
    return Zone(name, centres, found.get("AllowedSpawnGroups", []))


# --- the game's prefab placement (MyPrefabManager.CreateGridsFromPrefab, UseGridOrigin + UseOnlyWorldMatrix) ---

def cross(a: Vec, b: Vec) -> Vec:
    return a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]


def normalize(a: Vec) -> Vec:
    length = math.sqrt(sum(v * v for v in a))
    return a[0] / length, a[1] / length, a[2] / length


def create_world(position: Vec, forward: Vec, up: Vec) -> Matrix:
    """MatrixD.CreateWorld: rows Right, Up, Backward, Translation (row vectors)."""
    backward = normalize((-forward[0], -forward[1], -forward[2]))
    right = normalize(cross(up, backward))
    true_up = cross(backward, right)
    return [[*right, 0.0], [*true_up, 0.0], [*backward, 0.0], [*position, 1.0]]


def multiply(a: Matrix, b: Matrix) -> Matrix:
    return [[sum(a[i][k] * b[k][j] for k in range(4)) for j in range(4)] for i in range(4)]


def invert_rigid(m: Matrix) -> Matrix:
    rotation = [[m[j][i] for j in range(3)] for i in range(3)]
    translation = [-sum(m[3][k] * rotation[k][j] for k in range(3)) for j in range(3)]
    return [[*rotation[0], 0.0], [*rotation[1], 0.0], [*rotation[2], 0.0], [*translation, 1.0]]


def transform(point: Vec, m: Matrix) -> Vec:
    x, y, z = (sum(point[k] * m[k][j] for k in range(3)) + m[3][j] for j in range(3))
    return x, y, z


def attr_vector(element: ET.Element) -> Vec:
    return float(element.get("x")), float(element.get("y")), float(element.get("z"))


def grid_matrix(grid: ET.Element) -> Matrix:
    placement = grid.find("PositionAndOrientation")
    if placement is None or placement.find("Position") is None:
        return create_world((0.0, 0.0, 0.0), (0.0, 0.0, -1.0), (0.0, 1.0, 0.0))
    return create_world(attr_vector(placement.find("Position")), attr_vector(placement.find("Forward")),
                        attr_vector(placement.find("Up")))


def behavior_remote(grids: list[ET.Element]) -> tuple[ET.Element, ET.Element] | None:
    """The remote MES puts the behavior on (BehaviorBuilder.RivalAiInitialize): the first grid with a remote, its
    main remote if it has one, else its first."""
    for grid in grids:
        remotes = [b for b in grid.findall("CubeBlocks/MyObjectBuilder_CubeBlock") if b.get(XSI) == "MyObjectBuilder_RemoteControl"]
        if not remotes:
            continue
        main = [r for r in remotes if r.findtext("IsMainRemoteControl") == "true"]
        return grid, (main or remotes)[0]
    return None


def prefab_grids() -> dict[str, list[ET.Element]]:
    grids: dict[str, list[ET.Element]] = {}
    for path in PREFABS.glob("*.sbc"):
        for prefab in ET.parse(path).getroot().iter("Prefab"):
            grids[prefab.find("Id").get("Subtype") or prefab.findtext("Id/SubtypeId")] = prefab.findall("CubeGrids/CubeGrid")
    return grids


def remote_position(static: Static, grids: list[ET.Element]) -> Vec | None:
    found = behavior_remote(grids)
    if found is None:
        return None
    grid, remote = found
    largest = max(grids, key=lambda g: len(g.findall("CubeBlocks/MyObjectBuilder_CubeBlock")))
    world = create_world(static.position, static.forward, static.up)
    placed = multiply(multiply(grid_matrix(grid), invert_rigid(grid_matrix(largest))), world)
    size = GRID_SIZE[grid.findtext("GridSizeEnum")]
    cell = remote.find("Min")
    local = attr_vector(cell) if cell is not None else (0.0, 0.0, 0.0)
    return transform((local[0] * size, local[1] * size, local[2] * size), placed)


# --- checks ---

def remote_rows(statics: list[Static]) -> tuple[list[str], list[str]]:
    """The remote table, and the statics whose minimum distance fails."""
    rows, problems = [], []
    for static in statics:
        if not static.code:
            continue
        own = math.dist(static.trigger, static.remote) if static.remote and static.remote_code == static.code else None
        others = [math.dist(static.trigger, o.remote) for o in statics
                  if o is not static and o.remote and o.remote_code == static.code]
        nearest = min(others) if others else math.inf
        own_text = f"{own:.0f}" if own is not None else "none"
        rows.append(f"{static.name}: min {static.min_distance:.0f}, own remote {own_text}, nearest other {nearest:.0f}")
        too_small = own is not None and static.min_distance <= own
        if too_small or static.min_distance >= nearest:
            problems.append(f"{static.name}: RemoteControlCodeMinDistance {static.min_distance:.0f} must be above its own "
                            f"remote ({own_text} m) and below the nearest other static's remote ({nearest:.0f} m); "
                            f"{suggestion(own, nearest)}")
    return rows, problems


def suggestion(own: float | None, nearest: float) -> str:
    """50 m above its own remote, or half the gap to a neighbour when it has no remote of its own."""
    value = math.ceil((own + 50) / 10) * 10 if own is not None else math.floor(nearest / 2 / 50) * 50
    if value < nearest - 25:
        return f"try {value}"
    return "no value fits: move its TriggerCoords onto its own remote"


def allow_list_problems(statics: list[Static], zones: list[Zone]) -> list[str]:
    problems = []
    for zone in zones:
        if not zone.allowed_groups:
            continue
        for static in statics:
            inside = any(math.dist(c, static.trigger) < r for c, r in zone.centres)
            if inside and static.name not in zone.allowed_groups:
                problems.append(f"{static.name}: its trigger point is inside zone {zone.name}, whose AllowedSpawnGroups "
                                "list leaves it out, so it never spawns")
    return problems


def zone_text(statics: list[Static]) -> str:
    factions = ",".join(sorted({s.faction for s in statics}))
    first, *rest = statics
    lines = [
        '<?xml version="1.0"?>',
        '<Definitions xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xmlns:xsd="http://www.w3.org/2001/XMLSchema">',
        "\t<EntityComponents>",
        "\t\t<!-- Generated by tools/Update-StaticSpawnPoints.py: do not edit by hand -->",
        '\t\t<EntityComponent xsi:type="MyObjectBuilder_InventoryComponentDefinition">',
        "\t\t\t<Id>",
        "\t\t\t\t<TypeId>Inventory</TypeId>",
        f"\t\t\t\t<SubtypeId>{ZONE_ID}</SubtypeId>",
        "\t\t\t</Id>",
        "\t\t\t<Description>",
        "\t\t\t[MES Zone]",
        "\t\t\t[PublicName:Static Spawn Points]",
        "\t\t\t[Active:true]",
        "\t\t\t[Persistent:true]",
        "\t\t\t[Strict:false]",
        "\t\t\t[UseAllowedFactions:true]",
        f"\t\t\t[AllowedFactions:{factions}]",
        f"\t\t\t[//{first.name}]",
        f"\t\t\t[Coordinates:{format_vector(first.trigger)}]",
        f"\t\t\t[Radius:{BUBBLE_RADIUS}]",
    ]
    for static in rest:
        lines.append(f"\t\t\t[//{static.name}]")
        lines.append(f"\t\t\t[CoordinateRadiusPairs:{format_vector(static.trigger)},{BUBBLE_RADIUS}]")
    lines += ["\t\t\t[UseZoneAnnounce:false]", "\t\t\t</Description>", "\t\t</EntityComponent>", "\t</EntityComponents>",
              "</Definitions>", ""]
    return "\r\n".join(lines)


def format_vector(v: Vec) -> str:
    return "{X:%s Y:%s Z:%s}" % tuple(repr(round(c, 4)) for c in v)


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--check", action="store_true")
    parser.add_argument("--remotes", action="store_true")
    args = parser.parse_args()

    statics = load_statics()
    codes, zones = load_profiles()
    grids = prefab_grids()
    problems = []
    for static in statics:
        if static.prefab not in grids:
            problems.append(f"{static.name}: prefab {static.prefab} not found in Content/Data/Prefabs")
            continue
        static.remote = remote_position(static, grids[static.prefab])
        static.remote_code = codes.get(static.behavior, "")

    rows, remote_problems = remote_rows(statics)
    problems += remote_problems + allow_list_problems(statics, zones)
    if args.remotes:
        print("\n".join(rows))

    text = zone_text(statics)
    current = ZONE_FILE.read_bytes().decode("utf-8") if ZONE_FILE.exists() else ""
    if current != text:
        if args.check:
            problems.append(f"{ZONE_FILE.relative_to(ROOT).as_posix()}: stale; run tools/Update-StaticSpawnPoints.py")
        else:
            ZONE_FILE.write_bytes(text.encode("utf-8"))
            print(f"Wrote {ZONE_FILE.relative_to(ROOT).as_posix()}: {len(statics)} spawn points")

    for problem in problems:
        print(problem)
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
