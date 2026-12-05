---
title: Escorts and peer wings
notes: [40, 41]
checked: 2026-12-05
covers:
  - Content/Data/Encounters/Unit/Unit-All-Conditions-PeerEscort.sbc
  - Content/Data/Encounters/Unit/Unit-All-TriggerGroup-PeerEscort-*.sbc
  - Content/Data/Encounters/Convoy/GaalsienSmallConvoy/GVK-ConvoySystem-TriggerGroup.sbc
  - Content/Data/Encounters/Convoy/GVK-Convoy-Universal-Escort-Behavior.sbc
  - tools/New-PeerEscortPool.ps1
---

# Escorts and peer wings

## Note 40

An escort must never fall into MES's one-way Escort Retreat (se-dev-mes `behaviors_and_autopilot.md` §3D). GVK keeps it out like this:
- **Reply only with a slot:** a leader answers an escort request only when it assigned the slot. The peer leaders gate on their `GVK_Peer_SlotsUsed` counter. The Elite/Convoy `GVK_EscortAssigned` reply carries `[MatchReceiverEscort:true]`, so it only reaches a unit that is an active escort of that sender.
- **Parent slots answer anyway:** a Freighter's escort slots (parent leash, note 46) reply to every request, since MES sends a reply before `AssignEscortFromCommand` runs in the same action. The Unit checks instead: no `BehaviorTriggerA` from its Escort behavior within 5 s sends it back to Patrol.
- **No slot, back to Patrol:** a unit that gets no slot goes back to Patrol on the `ReturnToPatrol` timer, before the wait on its autopilot profile runs out. Escort-capable Primary profiles keep a non-zero `WaypointWaitTimeTrigger`. Scouts that set 0 use the peer system (note 41), which confirms the slot before the unit converts.
- **Convoy escorts:** native-Escort convoy units (`GVK-Convoy-Escort-Behavior-*`) use `LeaderLost`, `LeaderFound` and a `NoLeader` timer to switch to Horsefly. The GAALSIEN Convoy's Salvagers (`GVK-Convoy-Escort-Behavior-Salvager-GAALSIEN`) use the same three exits but switch to Patrol around where the convoy ended, on the Unit Salvager's patrol profile (Tertiary). That profile needs `IdealPlanetAltitude` and `MinimumPlanetAltitude` (30 and 0, as on the convoy escort autopilot): without them MES flies at 200 m and climbs whenever under 110 m, so a Salvager ordered almost straight up leaned into the turn past `HoverUpAngle` and stalled in place. Horsefly idles with no target, so a Salvager on it sat where its leader died. Its retreat detectors (player or target within 500 m, damage) and a 30-minute lifetime timer switch on only then, because MES's own retreat timer counts from spawn and Escort never acts on it. A Unit Salvager drops its escort role before its retreat timer runs out.
- **Freeing slots:** MES frees the slot of an escort that died or stopped working the next time the leader gets a request. An escort that leaves while still working frees its slot itself with `[LeaveEscortSlot:true]` (MeridiusIX/Modular-Encounters-Systems#408): peer wings when Compromised or when their leader is lost, convoy-system escorts on `LeaderDead` and `ReturnToPatrol`, and Salvagers when their lifetime runs out. A peer leader's `WingLost` lowers `GVK_Peer_SlotsUsed`, so it can lead again.
- **Speed cap:** near its slot MES caps an escort's speed at its leader's, and only the Escort behavior lifts the cap again (`Escort.cs`, MES d500922). So every action that leaves a slot for Patrol also sets `[ChangeAutopilotSpeed:true]` + `[NewAutopilotSpeed:-1]`, which gives back the profile's own top speed: the peer wings' `LeaderLost`, the parent slots (note 46), the convoy-system escorts' `LeaderDead` and `ReturnToPatrol`, and the Salvager's `LifetimeToPatrol`. Without it a Freighter's Interceptors fought at the Freighter's 50-60 m/s (GVK-Settings#764). Convoy escorts set a fixed 70 m/s when they switch to Horsefly.
- **Offsets:** every leader needs `[EscortOffsets:]`. Without one it answers every request with "No Available Offsets". The cruisers carrying `GVK-ConvoySystem-Leader-TriggerGroup` have two slots, 150 m to each side and 100 m back; the Convoy leads have four to six.

## Note 41

Peer escort pools: Scouts and Fighters escort each other, never cruisers.
- **Generating a pool:** `tools/New-PeerEscortPool.ps1 -Pool <Name> -Radius <m>` generates `Unit-All-TriggerGroup-PeerEscort-<Name>.sbc` with its own `GVK_Peer<Name>_*` command codes, so two pools never hear each other. Pools today: **Land** (LAV, Sandskimmer, SmallHoverHorsefly) and **Air** (Strike Fighter, Interceptor).
- **Adding a pool:** run the script, then replace the member behaviors' `GVK-ConvoySystem-Escort-TriggerGroup` with `GVK-Unit-All-TriggerGroup-PeerEscort-<Name>`. Add one `[EscortOffsets:]` line (+X is right and +Z is behind the Remote Control).
- **Pairing:**
  - A free peer offers on a random timer, and another free peer of the same faction asks for the slot while staying in Patrol.
  - Each due offer goes out only half the time (`-OfferChance 50`). Peers spawned together otherwise offer at the same moment forever and never pair: both ask, neither answers. MES gives every trigger its own clock-seeded `new Random()`, so their timers repeat in step. The script comment has the code lines.
  - The leader assigns the slot (`AssignEscortFromCommand`) and only then replies. The asker converts to Escort with its leader already set, so `Escort.cs` never sees an empty parent.
  - On Confirm the wing switches to its Tertiary autopilot, a dedicated wing profile: `GVK-Unit-All-Autopilot-AirWing`, `-LAVWing` or `-HoverWing`.
- **Losing a partner:**
  - A Compromised peer sends `LeaderDead` to its wing and `WingLost` to its leader.
  - A wing that loses its leader leaves its slot, goes back to Patrol and can pair again. A leader that loses its wing gets the slot back and can offer again.
  - Wings never take the combat switch of their `Patrol<Name>` group (generated by `tools/New-PatrolSwitchGroup.ps1`), which checks `GVK_Role_Escort`.
- **Parent slots:** a peer leader may also take a moving parent's escort slot (note 46), and its wings keep flying off the leader. A Unit asking for a parent slot can't become a wing until it has an answer (`GVK_Slot_Requesting` in `GVK-Unit-All-Condition-PeerCanAccept`), so it never holds both.
- **MES build:** uses `MatchReceiverEscort` and `MatchReceiverLeader`; see note 43.
- **Not yet:** peer wings don't share the "defend my leader" commands the cruiser escorts use.
