---
title: Wreck prefabs and vanilla encounters
notes: [38, 39]
covers:
  - Content/Data/Encounters/GVK-Universal-Loot.sbc
  - Content/Data/GVK-ContainerTypes.sbc
  - Content/Data/Encounters/PlanetaryInstallation/GVK-PlanetaryInstallation-All-Manipulation.sbc
  - Content/Data/Encounters/GVK-Universal-SpawnGroup-VanillaPlanetaryDisabled.sbc
  - Content/Data/Prefabs/NW*.sbc
  - Content/Data/Encounters/PlanetaryInstallation/GVK-PlanetaryInstallation-Large-Behavior.sbc
  - Content/Data/Encounters/PlanetaryInstallation/GVK-PlanetaryInstallation-Large-SpawnGroup.sbc
  - tools/Strip-WreckContainerTypes.py
checked-against: MES e1fee9f
checked: 2026-12-19
---

# Wreck prefabs and vanilla encounters

## Note 38

Base-game `P*` planetary encounters (`P1_SupplyPost` to `P30_AbandonedFarmstead`) are disabled in `GVK-Universal-SpawnGroup-VanillaPlanetaryDisabled.sbc`, so they stay out of the wreck pools (se-dev-mes `spawning_and_conditions.md` explains why MES loads them). Their prefabs stay loaded and can still be used in GVK spawn groups. When a game update adds new `P*` groups, copy them into that file, add `<Enabled>false</Enabled>` and swap any `<FactionTypes>` for `<Factions><SubtypeId>Unknown</SubtypeId></Factions>`, as the others have. BuildInfo flags "Could not resolve owner" when the world has no faction of a listed type, and an empty list counts as Pirate.

## Note 39

Wreck prefab checklist (Small `NWS` / Medium `NWM`; checked against MES `e1fee9f`):
- **Loot:** the main loot profile fills small/large cargo containers (`GVK-Universal-Loot.sbc`): Small wrecks need 4-6, Medium 8-12. Beyond the cargo profiles, each lived-in block profile rolls its own chance and block count, so a wreck's bodies, beds, cockpits and tool racks hold crew gear, food and datapads, and a Keen block no profile names stays empty. Conveyor junctions, straight conveyor tubes and AI combat/mission blocks count, because `GVK-Replacer-ConveyorToCargo` turns them into containers at spawn.
- **Preset container types:** prefabs that get GVK loot (any spawn group manipulation with `[UseLootProfiles:true]`) carry no Keen loot tables, so their crates roll only what the GVK loot profiles assign (GVK-Settings#815). After re-exporting one, run `python tools/Strip-WreckContainerTypes.py`; `tools/Test-Docs.ps1` flags any it missed. It strips both kinds: the container type on a cargo container, and Keen's random-cargo component on other blocks (freight crates, barrels, beds, bodies). Blocks that carry lived-in loot (hub #885) get their own GVK profiles instead of staying empty: bodies, beds, lockers and weapon racks, living areas, cockpits, connectors, assemblers and refineries, survival kits and food processors, tools, parachutes and crew-log datapads (`GVK-Universal-Loot-Corpses`, `-Beds`, `-Armory`, `-LivingArea`, `-Cockpit`, `-Connectors`, `-CrewLogs` and the rest in `GVK-Universal-Loot.sbc`). A block type with no GVK profile is left empty. Tables that `GVK-ContainerTypes.sbc` defines stay in the file, but at spawn the first loot profile still clears one on its own block types and assigns its own. Loot profiles name only tables from that file, so a Keen update can't change NPC loot: Keen's `Consumables`, `SpoiledFoodItems` and `SmallStash` are copied there as of SE 1.211, and `Test-Docs.ps1` flags a profile that names any other table. Every wreck loot manipulation also sets `[ClearExistingContainerTypes:true]`, but that alone is not enough. MES clears a cargo container's type only in the first loot profile that passes its chance roll, and only for that profile's block types. It never checks the random-cargo component at all (`PrefabInventory.cs`).
- **Adding containers:** swap a 1x1x1 block for a small cargo container in place (same size only, never remove blocks). Order: remaining conveyor shapes and AI blocks, then timers, event controllers, turret controllers, gyros (keep 1) and reactors (keep 1), batteries last (keep 2). Never swap `MA_Buster_Conveyor`; it holds turrets.
- **RivalAI block:** needs a Remote Control, a `LargeBlockCockpitSeat`/`LargeBlockCockpitIndustrial`, or a flight AI block (the last two are swapped in by `GVK-Replacer-LargeCockpitToRivalAI`). Without one the wreck behavior is never applied.
- **Pieces of a multi-part Large wreck (GVK-Settings#727):** a wreck of several prefabs (Skywarden, Odin, Crusader, EVE Tempest, Land_Carrier) spawns each piece as its own grid, not a subgrid. MES's `DespawnGrid()` removes only the grids linked to the one running the behavior (`DespawnSystem.cs`), so a piece with no behavior stays behind after a KOTH, Zone 0 or player-distance despawn. Every piece after the main one therefore sets `<Behaviour>GVK-PlanetaryInstallation-Large-Behavior-Chunk</Behaviour>`: Passive, the same 1 h / 6 km player-distance timer as the main piece, `DespawnInZ0` and `DespawnInKOTH`, and the main piece's `[WeaponSystem:GVK-Universal-Weapons-All]` (Passive's fallback, `MES-Weapons-GenericPassive`, refills a dry turret only 10 times; the main piece's profile never stops), and nothing else (no target, chat or leash; no `RemoteControlCode`, which is the main piece's one-at-a-time lock). Turret range is set per piece at spawn by the weapon randomizer, not by the behavior, so it matches. Each piece needs its own RivalAI block, so `NWL Odin Front`, `NWL Odin Port Wing` and `NWL Land Carrier Front` had an enclosed 1x1x1 gyro swapped for a `LargeBlockRemoteControl` (same cell, orientation and colour, no block removed). A new piece follows the same two steps. `tools/Test-Docs.ps1` flags an installation spawn group prefab with no `<Behaviour>`, or one whose prefab has no block to run it from; `tests/GVKDerelicts.Tests/LargeWreckPiecesTests.cs` checks the same for the Large file, and `tests/kharak/scenarios/wreck-pieces-koth.txt` and `wreck-pieces-zone0.txt` despawn every piece of each wreck in a zone.
- **Weapons:** since 2026-12-10 the installation manipulation profiles apply `GVK-Replacer-NPCWeapons`, so a wreck spawns with the `_NPC` versions of any player weapon on its prefab (hub #694; `npc-block-coverage.md`). Wreck turrets that were Sentinels hold `KharakArsenal_SentinelTurret_NPC` (hub #869), and those that were Hurricane cannons (`NWM [KHAA] Hurricane Cruiser`, `NWM [SOBA] Battlecruiser`, 2 blocks each) hold `KharakArsenal_ThorTurret_NPC` (hub #876).
- **Beacon:** required for a planetary installation; range 5 km Small, 30 km Medium, no HUD text. Antennas off, welders and projectors off, projector blueprints removed.
- **Placement:** vehicles use the `Wreck` spawn conditions (random rotation), buildings the `Building` ones (none).
- **Names:** the file name, prefab `Subtype`, main grid `DisplayName` and the spawn group's `<Prefab SubtypeId>` all match.
