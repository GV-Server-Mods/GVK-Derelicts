---
title: Aerial escort refuelling and station hydrogen
covers:
  - ModScripts/AerialEscortRefuelSession.cs
  - Content/Data/StoreItems/GVK-Store-StoreItems-AllItems.xml
  - Content/Data/Encounters/Store/GVK-Store-StoreProfiles.sbc
checked: 2026-12-24
---

# Aerial escort refuelling and station hydrogen

Two ways a player gets hydrogen from an NPC: a tether around the Coalition Route E airship, and Hydrogen on the trade stations' shelves. Written 2026-12-05 from the 2026-09-17 design session, with the figures checked against the script. Rechecked 2026-12-20 against the script and the store files (the Trueno offer and the removal of the Siege Cruiser H2 offer do not touch the Hydrogen offers).

## 1. The tether (`AerialEscortRefuelSession`)

A server-only session component, so there is no client cost. It sleeps (zero work) while no escort is in the world.

- **Who is a tanker:** the Route E aerial escort (remote control code `COALITIONRouteE`, behavior `GVK-CargoShip-Air-COALITION-Behavior-TransportE`, or a beacon named "Aerial Escort"), and any grid whose name carries `[GVK-AerialRefueling]`. The tag lets any grid act as a tanker; the design meant it for the Flying KOTH airship, which is not in this repo.
- **Who is refuelled:** every grid within 500 m of a tanker, and the suit of every pilot flying inside that range. Grids and pilots that are Enemies of the tanker's owner are skipped, so Gaalsien raiders and outlaw players cannot siphon fuel.
- **How much:** every 300 ticks (5 s) each hydrogen tank on the grid gains 5% of its capacity, so an empty tank fills in about 100 s of formation flying. The pause is deliberate: the reward is for flying with the convoy, not for a fill-up in a pass. The suit's hydrogen goes to full.
- **What the player sees:** one toast on entering the range ("In-Flight Refueling Connected"), then none for 60 s for that player, so crossing the edge does not spam.
- **Cost rules kept:** distance checks are squared, collections are reused, and the notification table is pruned every 10 s so it cannot grow for the whole season.

## 2. Hydrogen in the stores

Five store profiles (Ammo, Rustys, Mastodon, Sevastopol and Skyport in `GVK-Store-StoreProfiles.sbc`) list `[RequiredOffers:Gas_HydrogenOffer]` so the offer always appears on the stations that carry it. The offer uses `ItemType` Hydrogen, not hydrogen bottles: vanilla bottles in a store spawn empty (`MyObjectBuilder_GasContainerObject` defaults `GasLevel` to 0), and an `ItemType` of Hydrogen lets a ship tank or a suit fill straight from the store without a bottle.

The stock and price are in the XML and have changed since the first plan: the file (`Gas_HydrogenOffer`) is the source, so no figures are copied here. Which stations sell it was set again by the owner on 2026-11-03 (hub #422), see the wiki's Season 11 stores decision.
