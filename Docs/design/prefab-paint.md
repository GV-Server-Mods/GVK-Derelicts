---
title: COALITION prefab paint (S'jet palette)
covers:
  - tools/Update-PrefabPaint.py
checked: 2026-11-28
---

# COALITION prefab paint (S'jet palette)

Built 2026-11-28 (GVK-Settings#823), not yet compared in game. Every COALITION-style grid shows the same S'jet colors, so the faction reads as one at a glance. The palette and its `ColorMaskHSV` values live in the se-dev-kharak skill (`references/faction-palette.md`).

## Which grids
- Every `[COAL]` prefab and every store prefab, projector copies included.
- Not the Caiman, Croc and Gator rovers or the two Siege Cruisers: they use the KHAANEPH colors.

## The rules
`tools/Update-PrefabPaint.py` turns each mask into real HSV (`h = x`, `s = y + 0.8`, `v = z + 0.45`, clamped), then applies the first rule that matches:

| Shade (real HSV) | Becomes |
| --- | --- |
| Yellow: hue 0.09 to 0.16, s ≥ 0.45, v ≥ 0.6 | Ochre Yellow `0.111, 0.002, 0.381` |
| Orange: hue 0.03 to under 0.09, s ≥ 0.6, v ≥ 0.6 | Coalition Orange `0.053, 0.074, 0.389` |
| Near-black grey: s ≤ 0.05, v 0.14 to 0.21 | Dark Charcoal `0.583, -0.715, -0.266` |
| Black (v under 0.14) under `Battered_Armor` | Dark Charcoal, since black with that skin renders as trim grey |
| White: s ≤ 0.05, v ≥ 0.8 | Off-White `0.13, -0.761, 0.452` |

Everything else stays: black running gear under `Dust_Armor` and other skins, mid greys, reds, blues, and the browns of the weathered stations (Rustys, Skyport, Mastodon). Only `ColorMaskHSV` changes, never `SkinSubtypeId` (owner, 2026-11-28).

## After an export
Run `python tools/Update-PrefabPaint.py` on any re-exported COALITION or store grid. `tools/Test-Docs.ps1` runs it with `--check` and fails on a shade left off the palette. Re-render the store icon (`Content/Textures/GUI/Prefabs`) after recoloring a store grid.
