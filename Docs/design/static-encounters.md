---
title: Static encounters always spawn
covers:
  - Content/Data/Encounters/GVK-Universal-Zone-StaticSpawnPoints.sbc
  - tools/Update-StaticSpawnPoints.py
  - Content/Data/Encounters/Static/GVK-Static-KOTH-Site-SpawnGroup.sbc
  - Content/Data/Encounters/Static/GVK-Static-Generic-SpawnGroup.sbc
  - Content/Data/Encounters/Static/GVK-Static-TradeStation-SpawnGroup.sbc
  - Content/Data/Encounters/Alliance/GVK-Alliance-All-SpawnGroup.sbc
  - Content/Data/Encounters/Alliance/PresetBases/GVK-Alliance-PresetBases-SpawnGroups.sbc
checked-against: MES 3d20417
checked: 2026-12-25
---

# Static encounters always spawn

Every static encounter (KOTH sites and their chunks, trade stations, KOTH camps, the town, alliance Base Sites, Carriers and Supply Depots) must spawn, and spawn again after a reset, whatever zones cover it (owner, 2026-12-19). MES tries a pending static every 5 s while an online player is within its TriggerRadius, and three things in this repo's data could refuse it. `tools/Update-StaticSpawnPoints.py` handles all three, and `tools/Test-Docs.ps1` runs its `--check`.

## Fight zones (Known Player Locations)
Every non-COALITION Unit makes a 3 km Known Player Location of its own faction when it engages (`GVK-Unit-All-TriggerGroup-CombatKPL`). Inside one, MES lets only the factions the zones at that point allow, so a GAALSIEN fight next to Khar Toba refused the KOTH chunk ("Could Not Get Valid NPC Faction"; MES `ZoneManager.GetAllowedSpawns`, `SpawnConditions.ValidNpcFactions`).
- **The fix:** `GVK-Zone-StaticSpawnPoints`, a persistent zone made of a 25 m bubble on every static's TriggerCoords, allowing every faction a static spawns as. MES joins the allowed factions of all zones at a point, so a static's own faction is always allowed there.
- **Side effect:** a spawn requested inside a bubble (a player standing on a trigger point) can't be GAALSIEN or DERELICT. A site's defender waves are requested where they land, 1.5 km out, so they are untouched.
- **Keep it current:** run `python tools/Update-StaticSpawnPoints.py` after adding or moving a static; it rewrites the zone file. A new zone is added to a saved world when it loads, but a changed one needs `/MES.Debug.ResetZones` (zones are saved in the world).

## Remote control codes
Most statics' behaviors give their remote the code GVK-Static, and a static can't spawn while any remote with that code is closer to its trigger point than its `RemoteControlCodeMinDistance` (MES `SpawnConditions.CheckRemoteControlCode`). The minimum is also the only thing that stops a single reset (`/MES.Debug.ResetThisStaticEncounters`) from spawning a second copy over a standing one.
- **The rule:** the minimum sits above the distance from the trigger point to the static's own remote and below the distance to the nearest other static's remote. The script works out each remote's position the way the game places the prefab (`MyPrefabManager.CreateGridsFromPrefab` with grid origin and world matrix only: the prefab's largest grid gets the static's coordinates and facing), on the remote MES gives the behavior (the first grid with a remote, its main remote first).
- **Checked against the game:** the Khar Toba main remote comes out 315 m from the chunk's trigger point, the distance measured in the owner's NPC Dev save on 2026-12-19.
- **When nothing fits:** a static whose own remote is farther from its trigger point than a neighbour's has its TriggerCoords moved onto its own remote (Scrap Race Set04 and Kalash Chunk 2, 2026-12-19). TriggerCoords only sets where MES measures players, zones and remotes from; the grid still spawns at StaticEncounterCoords.
- **Statics whose behavior doesn't set GVK-Static** (Tower, Carriers, Supply Depots, Base Sites) block nobody and get no duplicate guard. The KHAANEPH Carrier's behavior, which only gives its drone bays a target, sets no code; the SOBAN Carrier has no behavior.

## Allow-list zones
A persistent zone with `AllowedSpawnGroups` (the KOTH 5000 m zones) refuses every spawn group not on its list at a point inside it, even with `[UseAllowedSpawnGroups:false]` (MES `ZoneManager.GetAllowedSpawns`, `SpawnGroupManager.GetSpawnGroups`). A static placed inside one must be added to the list; the check names any that isn't.

## Distance and sandbox booleans
Every static has `[TriggerRadius:100000]` and no `[SandboxVariables:]` gate (owner, 2026-12-20, item 269). Kharak's radius is 30 km, so one online player anywhere on the planet is in range of every static, and they all spawn together when the first player joins. TriggerRadius is the only tag that measures from the player: the fight-zone bubbles, remote codes and allow lists above all measure from the trigger point, so the larger radius changes none of them.
- The `KOTHsEnabled` and `SpawnStaticTown` booleans only staggered spawns, because a static whose prefabs all failed (all 30 MES prefab slots busy) was still recorded as spawned. MES PR 506 (`3d20417`, `PrefabSpawner`) retries such a static on its next check instead, so the server must run an MES release with PR 506 before this data ships.

## Known limits
- On an MES build without PR 506, a burst can still lose a static silently. After a mass spawn or reset, run `/MES.Debug.ResetStaticEncounters.Info` and reset each NOT FOUND group by name.
