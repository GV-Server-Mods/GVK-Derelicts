---
title: NPC block coverage (vanilla blocks with no NPC version)
covers:
  - Content/Data/Encounters/GVK-Universal-Replacement.sbc
  - Content/Data/Encounters/Test/GVK-Test-SpawnGroups.sbc
  - tests/GVKDerelicts.Tests/WeaponIdTests.cs
checked-against: MES 3d20417
checked: 2026-12-24
---

# NPC block coverage

Which blocks in `Content/Data/Prefabs` MES or GVK swap for an NPC version when a spawn group runs, and which they don't (GVK-Settings#694, Season 12). Built 2026-12-09 from the 284 prefab files (1,093 block kinds), the replacement profiles in the MES clone (`Data/Profiles/Replacement`, MES `8be6d64`), the NPC block definitions in the clone's `Data/Blocks` and in GVK_Weapons, and `GVK-Universal-Replacement.sbc`. A block counts as covered when some replacer profile has an `[OldBlock:]` row for it; whether a group applies that profile is a separate question (see "Profiles a group doesn't apply").

## Weapons: `GVK-Replacer-NPCWeapons`

Every `_NPC` block GVK_Weapons defines for a weapon with a player twin now has a row, so a prefab built with the player weapon gets the NPC one, same block type and size (a fixed gun keeps its saved shoot mode). Rows added in #694: `SmallBlockAutocannon`, `LargeAutoCannonTurret`, `LargeFlareLauncher`, `SmallFlareLauncher`, `ARYXCycloneCannon`, `ARYXHydraTurret` and `Missiles_Rockets_SGReloadableLauncher`. The four Reskin turrets the hub list named already had rows. `ARYXFlakTurret` and `MXA_CoilgunL` are gone from GVK_Weapons (the Mammoth and Corvette use `LargeAutoCannonTurret_NPC` and `LargeCalibreTurretType2_NPC`), so they get none.

The Sentinel is `KharakArsenal_SentinelTurret` (hub #869): the replacer row maps it to `KharakArsenal_SentinelTurret_NPC`, the production prefabs already hold the `_NPC` block (112 blocks), and both randomizer whitelists in `GVK-Universal-Manipulation.sbc` name it. The old hidden `SentinelTurret` (kept in GVK_Weapons for players' own old grids) has no row and no prefab holds it; `WeaponIdTests` skips it. GVK_Weapons is Kharak's only weapon mod (hub #871), so the tests read only it.

The Avenger works the same way (hub #868): the replacer row maps `KharakArsenal_AvengerTurret` to `KharakArsenal_AvengerTurret_NPC`, the 7 prefabs that hold one (7 blocks) name the `_NPC` id, and both randomizer whitelists in `GVK-Universal-Manipulation.sbc` and the heavy ballistic dereliction list in `GVK-Universal-Dereliction.sbc` name it. The old NPC id has no legacy block (NPC content moves to new ids with no backwards compatibility, owner, 2026-12-13). The hidden legacy player block `GVK_AvengerGatlingTurret` has no row and no prefab holds it; `WeaponIdTests` skips it like the legacy Sentinel.

The Thor (hub #876, the Hurricane heavy cannon until 2026-12-17) follows the same pattern: the replacer row maps `KharakArsenal_ThorTurret` to `KharakArsenal_ThorTurret_NPC`, the 8 production prefabs that hold one (14 blocks) name the `_NPC` id, and the `Battlecruiser` store prefab sells the player `KharakArsenal_ThorTurret` (4 blocks). The Thor is in neither randomizer whitelist. The old NPC id `ARYXHurricaneCannon_NPC` has no legacy block, and the hidden legacy player block `ARYXHurricaneCannon` has no row and no prefab holds it; `WeaponIdTests` skips it like the other legacy blocks, and `tests/kharak/scenarios/kharak-arsenal.txt` checks the Thor's player, legacy and NPC blocks.

The Anubis (hub #866, the Apollo until 2026-12-21) and the Osiris (hub #849, the Artemis until 2026-12-21) follow the same pattern. The replacer rows map `KharakArsenal_AnubisTurret` to `KharakArsenal_AnubisTurret_NPC` and `KharakArsenal_OsirisRailgun` to `KharakArsenal_OsirisRailgun_NPC`. The 11 prefabs that hold an Anubis (18 blocks) and the 2 that hold an Osiris (3 blocks: NUN [GAAL] GR-650 and Heavy Assault Railgun) name the `_NPC` id, and no prefab holds a player Anubis or Osiris. GVK_Weapons dropped the old NPC ids `ARYXRailgunTurret_NPC` and `ARYXRailgun_NPC`, so the hidden legacy player blocks `ARYXRailgunTurret` and `ARYXRailgun` have no NPC twin, no row and no prefab, and `WeaponIdTests` needs no skip for them. `tests/kharak/scenarios/kharak-arsenal.txt` checks both weapons' player, legacy and NPC blocks.

Prefabs that still hold a player weapon with a row: `LargeInteriorTurret` (46 blocks, 24 prefabs), the two flare launchers (7 blocks, 6 prefabs) and the reskin turrets.

The profile is now on in all 8 production manipulation files (owner, 2026-12-10), so production NPC grids spawn with the `_NPC` versions. `GVK-Test-SpawnGroup-NPCWeaponsReplacer` (the NWS Salvage Yard under `GVK-Test-Manipulation-NPCWeapons`) and `tests/kharak/scenarios/npc-weapons-replacer.txt` check both the test group and a production group for the swapped blocks, then the weapons' ranges after the production max-range request and again after a save and reload (runbook F7, F8: every weapon at its WeaponCore maximum, none at 0 m).

## Gaps: no NPC version and no replacer row

| Block (type) | Blocks / prefabs | Where it belongs |
| --- | --- | --- |
| `LargeBlockPrototechThruster` (Thrust) | 1 / 1 (NWL High Profile Transport) | Upstream: MES treats thrusters as Atmospheric, Hydrogen or Ion only; Prototech gets its own MES PR (hub #694) |
| `LargeBlockPrototechBattery`, `SmallBlockPrototechBattery` | 3 + 3 / 3 (Factorum Logistics Facility, Factorum Warship, Scraptown) | GVK replacer or ModAdjuster; too few for an MES concept |
| `LargeHydrogenEngine`, `SmallHydrogenEngine` | 75 + 2 / 24 | GVK only: MES has no NPC engine |
| `LargeBlockBatteryBlock`, `...Warfare2`, `...Reskin`, `SmallBlockBatteryBlock`, `...Warfare2`, `...Reskin` | 2,446 / 236 | Upstream NPC definitions first (MES ships only `MES-NPC-Battery-SmallGrid-Small`, reached through `MES-Energy-SmallBatteryToNpcBattery`, 152 blocks); then a GVK replacer |
| `LargeTurretControlBlock` (TurretControlBlock) | 16 / 9 (SOBA Base 1, Outposts, Battlecruisers, SOBA Freighter) | MES ships `MES-NpcLargeTurretControlBlock` but no replacement profile maps to it: a GVK replacer row now, or an MES profile |
| `OKIDesignator` (LargeMissileTurret) | 29 / 24 | OKI's own mod; no `_NPC` copy exists, so GVK would have to define one |
| `GVK_LargeSalvageBeamTurret`, `LargeShipGrinder`, `LargeShipGrinderReskin`, `LargeWarhead`, `SmallWarhead` | 5 + 55 + 35 | None needed: no NPC concept, and the player blocks do what the NPC grid needs |
| H2 tanks, conveyors, armor, interiors | everywhere | None |

Already covered, so not gaps (the hub's first list was older than MES `8be6d64`): all vanilla reactors including Warfare2 (`GVK-Replacer-ProprietaryReactors`); ion, SciFi Ion, Warfare2 modular, atmospheric, SciFi atmospheric and hydrogen thrusters; the Core Systems `*HydrogenThrustReskin` thrusters and all eight flat atmospheric thrusters (MES#443 is in the clone: `MES-NpcThrusters-Hydro`, `MES-NpcThrusters-Atmo`); every hover subtype in the prefabs (`GVK-Replacer-NPCHovers`).

## NPC definitions older than the vanilla ones

Checked 2026-11 for hub #694: the MES NPC reactor, thruster and turret copies have no `TargetingGroups` (and the NPC interior turret no `HiddenTargetingOptions`), and the older thruster copies no `TieredUpdateTimes`. The game falls back to the type defaults in `TargetGroups.sbc` (Reactor to PowerSystems, Thrust to Propulsion, Turret to Weapons), so it changes nothing today. Radiation is not missing: reactors get it through `EntityContainers.sbc`. A sync of those fields is an MES candidate for the owner (MES#443 offered one); GVK doesn't carry it.

## Profiles a group doesn't apply

Covered is not applied. `GVK-Replacer-ProprietaryReactors` is missing from the Freighter (`GVK-Manipulation-CargoShip-Trader`), PlanetaryCargoShip (Air and Land) and GaalsienCarrierGroup lead manipulations. It changes nothing on the server today: the server's global block replacer (`Config-Grids.xml`, `GlobalBlockReplacerProfiles`) lists the profile, and `[IgnoreGlobalBlockReplacer:true]` in a GVK manipulation profile does nothing, because MES runs the spawn group's own Description as manipulation profile 0, without the tag, and applies the global replacer then (put the tag in the group's Description to opt a group out). The dead `[IgnoreGlobalBlockReplacer:true]` in `GVK-PlanetaryCargoShip-Land-Manipulation` (Coalition Transport A, Double Transport A and Transport B) was deleted (owner, 2026-12-10: land transports keep their NPC reactors and thrusters). Checked in the engine: the Carrier's and the Land Cargo Cruiser's Warfare2 reactors spawn as `ProprietaryLargeBlockLargeGenerator`. A world without the profile in its global list would leave those groups' reactors as player blocks.

## Keeping it current

A new weapon with a player twin in GVK_Weapons gets its `_NPC` row in the same commit as the block. The unit test `Weapons_replacer_has_a_row_for_every_player_weapon_with_an_NPC_twin` (`WeaponIdTests`) fails when one has none; it reads the deployed GVK_Weapons, so build that mod first.
