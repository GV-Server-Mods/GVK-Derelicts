# GVK_Derelicts Workspace Guidelines

Specific rules, architecture, and conventions for the **GVK_Derelicts** encounter mod on the **GV: Deserts of Kharak (GVK)** server.

---

## 1. Modular Encounters Systems (MES) Framework Reference

All general Modular Encounters Systems (MES) and RivalAI modding rules, tag dictionaries, engine bug workarounds, XML deserializer safeguards, and token matrices are managed by the **`se-dev-mes`** skill.

- Load the **`se-dev-mes`** skill with the Skill tool before you read or edit any SBC here, in every task, follow-ups included. It holds the tag syntax, master-gate verification, and engine constraints.
- Run the diagnostic scripts in `se-dev-mes/scripts/` before committing changes:
  - `audit_sbc.ps1` (XML deserializer checks)
  - `audit_mes_tags.ps1` (MES semantic linter)
  - `audit_mes_references.ps1` (Cross-file profile reference validator)
  - `New-MesProfile.ps1` (Encounter scaffolding generator)

---

## 2. GVK Factions & Zone Architecture

### Faction Tags
- `COALITION`: Starter Hub, civilian trade, non-hostile Kiith.
- `GAALSIEN`: Hostile NPC desert raiders, aggressive military encounters.
- `DERELICT`: Hostile automated wreckage & defense relics.
- `SOBAN`: Neutral mining Kiith (Alliance system).
- `KHAANEPH`: Nomad scavengers (Alliance system).
- `KOTH`: King of the Hill objective faction.

### Zone Hierarchy (Crossroads Tower Center: 62495, 28019, 37195)
- **Zone 0 (0 – 20 km)**: Safe Starter Hub. Strictly no PvP.
- **Zone 1 (20 – 35 km)**: Small derelicts and basic salvage.
- **Zone 2 (35 – 50 km)**: Medium defended wrecks, cargo convoys.
- **Zone 3 (> 50 km)**: Deep desert, heavy military convoys, Gaalsien cruisers.

---

## 3. GVK Naming & Directory Conventions

### Profile SubtypeId Naming
- Format: `GVK-<SpawnType>-<SubType>-<ProfileType>-<UniqueTag>` (`<SubType>` and `<UniqueTag>` are optional).
- Examples:
  - `GVK-Unit-Encounter-Behavior-Salvager-COALITION`
  - `GVK-PlanetaryInstallation-Small-Behavior`
  - `GVK-Universal-Trigger-DespawnInZ0`
- Prefab names: three-letter tag + 4-letter faction tag, e.g. `NWS [COAL] Combat Baserunner`. The tag list is generated in `Docs/reference.md`.

### NPC Chatter (Dialogue Banks)
Every behavior that uses `GVK-Universal-TriggerGroup-DefeatedAndAttacked` also needs a `[DialogueBanks:]` line. Write `GVK-<Category>-<FACTION>.xml` (Category is `Units`, `Travellers`, `Structures` or `Installations`; FACTION is the faction its spawn groups spawn it as), then run `python Docs/dialogue/scripts/build_banks.py`: it adds the size tier from the Encounter Type, generates the bank and rewrites the line. New lines go in `Docs/dialogue/drafts/`, never in the bank XML. MES fixes the bank per behavior, so if two factions' spawn groups share a behavior, give each faction its own copy with its own bank and a `[//CopyOf:<original>]` line, and keep the copies identical otherwise. Details: README note 37.

### Directory Layout
- `Content/Data/Encounters/`: Spawn groups, behaviors, and trigger groups.
- `Content/Data/Prefabs/`: Grid blueprint files (do not edit manually unless modifying block definitions).
- `Content/Data/StorePrefabs/`: Economy store grids.

---

## 4. Pre-Commit Verification Checklist

Before testing in-game or committing any `.sbc` modifications in `GVK_Derelicts`:
1. **XML & Deserialization**: Run `audit_sbc.ps1` to ensure no duplicate `<SubtypeId>`, duplicate `<Id>`, or `<!-- -->` comments inside `<Description>`.
2. **Tag Validity**: Run `audit_mes_tags.ps1` to ensure no zero-stripping in `CustomCountersTargets`, no `WaypointNear` crashes, and all boolean master gates are present.
3. **Reference Integrity**: Run `audit_mes_references.ps1` to ensure every referenced trigger, action, condition, spawner, and spawn group exists.
4. **Engine tests**: Run `setk guide`, then `setk test`. Unit tests (`tests/GVKDerelicts.Tests`) read the wreck spawn groups and prefabs. Scenarios (`tests/live/scenarios`) spawn the wreck prefabs and the Freighter caches in the engine. They load GVK_Settings and GVK_Weapons from the deployed `Mods` folder, so build those first. Then, in `tests/kharak`, run the scenarios that cover your change, one by one (`setk test <name>`). The whole suite (`setk test` with no name) has run past 45 minutes, so keep it for a change that reaches across it (shared profiles, `tests/kharak/commands`, MES or server config) and ask the owner first. `tests/kharak` has its own `setk.ini`, which loads the MES clone on Kharak, from the save `GVK setk Kharak` in the owner's Saves folder (a whole copy of the NPC Dev save, grids included, saved with the player standing on foot; setk only reads it and drops the grids itself. Strip nothing by hand: a player seated in a grid goes with that grid, and the world then loads to the respawn screen and hangs. Remake it the same way: in game save NPC Dev on foot, delete `GVK setk Kharak`, copy the NPC Dev folder to it without `Backup`, then add `Damage` to the global safe zone `<AllowedActions>` in its `Sandbox.sbc`; without it no damage lands and the damage and repair scenarios fail) and the server's MES configs from gvk-server-config. Its scenarios spawn encounters with `/MES.SPI` and check wreck spawns, loot, beacon and despawn timers, Freighter caches, defeats and weapon ranges; `tests/kharak/commands` adds the values they read, including MES's action log through its API (`MesActions.cs`). MES configs go under `Storage/<ModId>_ModularEncountersSystems/` (the clone's ModId is `Modular-Encounters-Systems`).

---

## 5. Documentation Rules (keep docs from going stale)

Each kind of fact has exactly one home. Don't copy it anywhere else.

| Fact | Home |
| --- | --- |
| Work, ideas, bugs, and the status of upstream fixes ("PR open", "waiting on MES") | GitHub issues in GVK-Settings (`upstream` label for MES/WeaponCore). Never in Markdown, and never as `TODO` comments in SBC or C#. |
| MES tags and behavior | The MES source, through the `se-dev-mes` skill. Never vendor copies of the MES wiki. |
| Data that lives in SBC (sandbox variables, Encounter Types, defense limits, prefab tags) | The SBC files. `tools/Update-DocTables.ps1` regenerates the tables in `Docs/reference.md` between `GENERATED` markers. |
| Vocabulary | `GLOSSARY.md` |
| Hard-to-reverse decisions | `Docs/adr/` |
| Durable lessons and how a GVK system is built | `Docs/design/<system>.md`. Each lists the files it `covers` and the MES version it was checked against (`checked-against`). The README stays a front door: see the se-dev-kharak skill, `references/readme-standard.md`. |

- When a change alters something a doc describes, update the doc in the same commit.
- The local Stop hook runs `tools/Test-Docs.ps1`. It flags:
  - docs that reference profiles, prefabs or paths that no longer exist
  - docs that call an MES issue/PR open after it has merged or closed
  - any `TODO`/`FIXME` comment in the encounter SBC files or ModScripts
  - dialogue bank mistakes: a DefeatedAndAttacked behavior with no bank, a missing or misnamed bank file, a bank whose faction doesn't match the behavior's spawn groups, a `[//CopyOf:]` copy that drifted from its original, and a bank missing a cue its faction can hear
  - dialogue draft rule breaks from `Docs/dialogue/scripts/check_drafts.py`, including a line two factions share word for word
  - a prefab name, profile or spawn group ID, or beacon text using a word GLOSSARY.md avoids (Turret Station, Drop, a non-alliance Outpost)
  - a `[Type:DespawnMES]` trigger without `[DespawnTypeFromSpawner:]`, which never fires (GVK-Settings#698)
  - a spawn group whose manipulation profile sets `[GridsAreEditable:false]` or `[GridsAreDestructable:false]` while the last listed profile doesn't set the same flag to false. MES takes both flags from the last profile it runs, and both default to true, so list the lock profile last (GVK-Settings#819).
  - a behavior with a KOTH or Zone 0 despawn that sends a chat on its spawn pass (from an init, an early timer, or a manual trigger either one fires). MES checks every ready trigger before it runs any action, so that chat goes out even when the despawn runs. Send it from a `[UseTrigger:false]` trigger the init switches on (`Docs/design/koth-despawn.md`).
  - a Unit on a `Patrol<Name>` group without `GVK-Unit-All-TriggerGroup-CombatKPL`, or a COALITION one with it (every faction but COALITION creates KPLs, and only while it has no parent)
  - a Unit on a `Patrol<Name>` group without exactly one of `GVK-Unit-All-TriggerGroup-LeashGround`/`-LeashAir`, or a behavior that spawns Defense waves, air support or Elite escorts without `GVK-Universal-TriggerGroup-LeashBeacon` (README note 46)
  - an aircraft (`-LeashAir`) whose `Patrol<Name>` group goes back to Patrol no further out than it attacks, counting the range its target profile acquires and keeps a target at. Otherwise a target pulling away drops it to its Patrol altitude every time, and it never catches a high target (GVK-Settings#764)
  - a Unit whose `Patrol<Name>` group fights on FighterPlane without exactly one `<Name>Dogfight` group (`tools/New-DogfightGroup.ps1`), or with one that puts back a different attack-run profile than its Secondary autopilot. Without it, against an aircraft the attack runs climb with the target. Also a dogfight High copy (`Unit-All-Autopilot-<Name>-High.sbc`) that differs from its original beyond LimitPitchTurning: rerun the script after editing a Dogfight or Break profile. Also a Break autopilot that differs from its Dogfight profile beyond the run distances (`AttackRunDistancePlanet`, `AttackRunBreakawayDistance`) and the bank cap, or banks less than it (GVK-Settings#730).
  - a COALITION behavior on a target profile that only accepts Enemies (before MES `67320b7` MES rated every other NPC Neutral to COALITION, so it would never pick a GAALSIEN target; the by-name profile `GVK-Universal-Target-EnemyGAALSIENBeacon` stays until the faction-table relation is tested in game), or one that fights GAALSIEN without `[OverrideTargetData:GVK-Universal-Target-Override-COALITION]`; and any other behavior that can force a target (`[SwitchToReceivedTarget:true]`) without `[OverrideTargetData:GVK-Universal-Target-Override]` (each may be its `-Ground` copy), which keeps grids KOTH shoots from firing back (README note 47)
  - a `[PlanetaryInstallation:true]` conditions profile without `[InstallationTerrainValidation:true]` and `[DisallowedTerrainTypes:Rock]`, or with `[UseTerrainTypeValidation:true]` (README note 48)
  - a prefab or store prefab carrying mod storage key `cd844fa4-4ac0-4d9c-8a01-73416b225772`. The owner's Sections plugin (Pulsar, client side) writes it on blocks while the owner builds, and no mod registers it, so the game logs a mod storage error. Strip the key and the storage sections it leaves empty from every new export (GVK-Settings#492).
  - a prefab or store prefab with a GVK_Suspension block players can't build (Short Track or Lifted Short Track suspensions, Real Track Wheels, Track Wheel 1x1 blocks) or a track on the wrong tread (Kharak Double Tread on COALITION and SOBAN NPCs, Rubber Track on everything else). Run `python tools/Update-PrefabTracks.py` after the export (`Docs/design/prefab-tracks.md`).
  - a `[COAL]` prefab or COALITION-style store prefab with a yellow, orange, near-black grey, white, or black-under-`Battered_Armor` shade off the S'jet palette. Run `python tools/Update-PrefabPaint.py` after the export (GVK-Settings#823; palette in the se-dev-kharak skill, `references/faction-palette.md`).
  - a trigger with both `[UseElseActions:true]` and a `MaxActions` limit that doesn't switch itself off by name in its own actions. Once it has used up its MaxActions, MES still runs its else actions on the next pass.
  - a GAALSIEN or DERELICT behavior on a shared target profile instead of its `-GAALSIEN` or `-DERELICT` copy. The shared profiles skip COALITION and DERELICT grids. The GAALSIEN copies fight both factions, and the DERELICT copy also skips SOBAN and KHAANEPH.

---

## Agent skills

### Required skills

Load skills with the Skill tool before you read or edit what they cover, in every task, follow-ups included.

Baseline, loaded first for any task here (skip it for typos, README, CI or git housekeeping):
- `se-dev-mes`: the MES and RivalAI SBC (spawn groups, behaviors, autopilots, triggers, events).
- `se-dev-kharak`: GVK server context, zones, factions, naming and the owner's workflow.

Triggers, loaded only when your task hits them:
- When a task touches NPC faction reputation (the reputation trigger tags, MES `ChangeReputation`, faction lifecycle), load `se-dev-reputation`.
- When a task sets NPC block limits, or an NPC grid loses or keeps blocks it shouldn't, load `se-dev-blockrestrictions`.
- When you read or edit the mod C# (`ModScripts/`), load `se-dev-mod`. Add `se-mod-performance` only for code that runs every tick or on many blocks (update loops, damage handlers, grid scans).
- When you need an engine signature or behavior the skills don't cover, load `se-dev-game-code` to look it up.
- When you read or edit the Python tools (`tools/`, `Docs/dialogue/scripts/`), load `python-guidelines`.
- When you write player-facing text (NPC dialogue and chat lines, release notes), load `elements-of-style`.
- When you edit AGENTS.md or CLAUDE.md, load `writing-for-agents`.

### Issue tracker

GitHub Issues on GV-Server-Mods/GVK-Settings (Issues are disabled on GVK-Derelicts) via the `gh` CLI. See `Docs/agents/issue-tracker.md`.

### Triage labels

Default five-role vocabulary (needs-triage, needs-info, ready-for-agent, ready-for-human, wontfix). See `Docs/agents/triage-labels.md`.

### Domain docs

Single-context: root `GLOSSARY.md` + `Docs/adr/`. See `Docs/agents/domain.md`.

## Design and reference files

Commit the source of every live model under `Source/<item>/`, whatever its size, in the same pull request as the model: its finished `.blend`, small-grid version included, its build scripts and the `.blend` files they start from (owner, 2026-12-26). In a public repo, check each `.blend` for packed images first: the owner's concept art and game screenshots stay local.

Keep design notes, tool data, final renders, icons and reference images up to about 5 MB each in `Docs/design/<item>/`; put trial `.blend` files, high-resolution reference sheets and videos in `C:\Users\blayl\source\reference\GVK_Derelicts\<item>\` and link them from the design doc, never only in a session scratchpad. Full rule: `~/.agents/owner-rules/design-files.md`.
