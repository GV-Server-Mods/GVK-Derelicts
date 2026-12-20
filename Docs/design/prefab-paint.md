---
title: COALITION prefab paint (S'jet palette)
covers:
  - tools/Update-PrefabPaint.py
checked: 2026-12-20
---

# COALITION prefab paint (S'jet palette)

Built 2026-11-28 and calibrated in game 2026-12-19 (GVK-Settings#823). Every COALITION-style grid shows the same S'jet colors, so the faction reads as one at a glance. The reference palette and its hex targets live in the se-dev-kharak skill (`references/faction-palette.md`).

## In-game calibration (2026-12-19)
A hex-to-mask conversion sets the color picker swatch, not the rendered pixel: in Space Engineers' PBR pipeline under Kharak's warm desert daylight, `Battered_Armor` (the dominant COALITION hull skin, 86% of yellow hull blocks) shifts yellow masks ~8° greener/yellower and compresses saturation toward 100%, while lifting dark greys to a ~68–82 RGB sunlit floor.

Measured on sunlit `LargeHeavyBlockArmorBlock` (`Battered_Armor`) patches on the Kharak Route A highway (`60588, 32126.8, 43796.4`, ~52° sun, clear weather, max graphics):

| Color | Target hex (RGB) | Old hex mask -> rendered RGB | Calibrated mask -> rendered RGB |
| --- | --- | --- | --- |
| Ochre Yellow | `#D49B2A` (212, 155, 42), see below | `0.111, 0.002, 0.381` -> `(212, 171, 2)` (H 48°, S 99%; Battlecruiser hull `(213, 171, 3)`) | `0.090, -0.120, 0.414` -> `(215, 166, 72)` (H 39°, S 66%, V 84%, max err 5 against the game render) |
| Dark Charcoal | `#2B2D2F` (43, 45, 47) | `0.583, -0.715, -0.266` -> `(84, 91, 101)` (max err 53.5) | Unchanged (`Battered_Armor` has a sunlit floor of `(67, 70, 77)` at `z=-0.35` and `(69, 73, 82)` even at pure black `z=-0.45`; kept consistent with 19,247 existing blocks) |
| Coalition Orange | `#D6571B` (214, 87, 27) | `0.053, 0.074, 0.389` -> `(216, 109, 47)` (max err 21.8–24.4) | Unchanged (within 25/channel) |
| Off-White | `#E6E4DD` (230, 228, 221) | `0.13, -0.761, 0.452` -> `(212, 211, 210)` (max err 18.3) | Unchanged (within 25/channel) |

### Ochre target is the game render, not the hex
The first calibration (`0.092, -0.032, 0.345`) matched `#D49B2A` but looked too saturated in game: the owner's in-game render of the Battlecruiser measures `(210, 166, 73)` (H 41°, S 66%, V 82%) as the median of its yellow pixels, while the hex itself is too saturated (it has too little blue). Ochre was recalibrated to that render on 2026-12-19: a sweep of 30 masks (hue 0.087 to 0.098, saturation offset -0.06 to -0.22, value offset 0.33 to 0.45) on the same sunlit pads, picking the one nearest `(210, 166, 73)` with hue and blue weighted most. Pad-to-pad noise is about ±8 per channel, so the winner is a trend point, not a precise value: masks near `0.09, -0.12 to -0.145, 0.37 to 0.41` all land within 10 of the target. The other three colors still use the hex targets.

## Which grids
- Every `[COAL]` prefab and every store prefab, projector copies included.
- Not the Caiman, Croc and Gator rovers or the Siege Cruiser: they use the KHAANEPH colors. The Siege Cruiser H2 store ship was removed on 2026-12-19 (hub #823), and with it its entry in `KHAANEPH_STORE`.
- Four derelict wrecks, listed in `NPC_REPAINT` in the script: NWM Battlecruiser, NWM Support Cruiser, NWM Patria and NLO Ammo Cache. They still wore the old pale yellow (`0.108333334, -0.21, 0.55`), and the owner asked for a repaint on 2026-12-19. They run through the same rules, so their near-black greys become Dark Charcoal, their whites Off-White and their oranges Coalition Orange, and only the yellow changes visibly. Every other NPC grid stays as exported, including the 1 to 12 stray old-yellow blocks on the SOBA, KHAA and KOTH grids.
- The Subawu Rover's hull was amber (`0.086, 0.13, 0.26`, just under the yellow rule's hue 0.09), which the first pass turned into Coalition Orange (482 blocks). The owner wants it yellow (2026-12-19), so on `YELLOW_BODY` grids (the Subawu Rover only) the orange rule gives Ochre Yellow. A normal S'jet vehicle keeps orange only as an accent (the Battlecruiser has 214 of 3,916 blocks); the Subawu had no yellow hull to accent, so all 482 orange blocks, functional blocks included, are now yellow. Its charcoal trim, Hazard_Armor stripes and black running gear are unchanged.

## Meerkat and Kuda Bike
Their store prefabs carry the same Ochre Yellow, `Battered_Armor` skin and armor block subtypes as the Bulat Rover, so nothing in the prefab data differs. The lemon-yellow shots taken for the store-icon retake (2026-12-19) were of the owner's own 2025 blueprints, not the prefabs: `setk live do "spawn g Meerkat"` looks for a blueprint folder of that name in `%APPDATA%\SpaceEngineers\Blueprints` before it looks for a prefab (`setkit/control.py`, `Control.blueprint`), and the owner has blueprints named `Meerkat`, `Kuda Bike`, `Coalition LAV` and `Dragoon`, still in the original yellow (`0.122, 0.05, 0.46`). Don't recolor those two prefabs to chase such a shot; spawn the prefab through a blueprint file converted from it, or give the blueprint folder another name.

## The rules
`tools/Update-PrefabPaint.py` turns each mask into real HSV (`h = x`, `s = y + 0.8`, `v = z + 0.45`, clamped), then applies the first rule that matches:

| Shade (real HSV) | Becomes |
| --- | --- |
| Yellow: hue 0.09 to 0.16, s ≥ 0.45, v ≥ 0.6 | Ochre Yellow `0.090, -0.120, 0.414` |
| Orange: hue 0.03 to under 0.09, s ≥ 0.6, v ≥ 0.6 | Coalition Orange `0.053, 0.074, 0.389` (Ochre Yellow on the Subawu Rover) |
| Near-black grey: s ≤ 0.05, v 0.14 to 0.21 | Dark Charcoal `0.583, -0.715, -0.266` |
| Black (v under 0.14) under `Battered_Armor` | Dark Charcoal `0.583, -0.715, -0.266`, since black with that skin renders as trim grey |
| White: s ≤ 0.05, v ≥ 0.8 | Off-White `0.13, -0.761, 0.452` |

Everything else stays: black running gear under `Dust_Armor` and other skins, mid greys, reds, blues, and the browns of the weathered stations (Rustys, Skyport, Mastodon). Only `ColorMaskHSV` changes, never `SkinSubtypeId` (owner, 2026-11-28).

## After an export
Run `python tools/Update-PrefabPaint.py` on any re-exported COALITION or store grid. `tools/Test-Docs.ps1` runs it with `--check` and fails on a shade left off the palette. Re-render the store icon (`Content/Textures/GUI/Prefabs`) after recoloring a store grid.
