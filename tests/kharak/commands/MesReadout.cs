using System;
using System.Collections.Generic;
using ProtoBuf;
using Sandbox.ModAPI;
using VRage.Game.Components;
using VRage.Game.ModAPI;

namespace GVKDerelicts.Tests
{
	/// <summary>
	/// An NPC's MES behavior state, the part /MES.IGGB would show: its mode, counters and booleans (its target: npc.target in
	/// MesActions.cs). /MES.IGGB needs the camera on the grid and writes the clipboard, so these read what MES saves on the
	/// grid's Remote Control instead: every
	/// behavior serializes its StoredSettings there under mod storage key FF814A67-... about every 5.5 s (CoreBehavior.SaveData,
	/// run from CheckDespawnConditions once 5 one-second despawn checks have passed). A value read now may be up to ~6 s old.
	/// Test code only: setk compiles it into its engine copy of the mod and never into the published one.
	/// </summary>
	[MySessionComponentDescriptor(MyUpdateOrder.NoUpdate)]
	public class MesReadout : SETestKit.ModCommands
	{
		static readonly Guid SettingsKey = new Guid("FF814A67-AEC3-4DF0-ADC4-A9B239FA954F");

		// MES's BehaviorMode (Helpers/Enums.cs), in its order: protobuf stores the enum as its number.
		static readonly string[] Modes = { "Init", "ApproachTarget", "ApproachWaypoint", "BarrelRoll", "CustomModeA", "CustomModeB",
			"CustomModeC", "EngageTarget", "EvadeCollision", "Idle", "KamikazeCollision", "Retreat", "WaitAtWaypoint", "WaitingForTarget" };

		/// <summary>The StoredSettings fields read here, with MES's own ProtoMember numbers (Behavior/Subsystems/StoredSettings.cs); protobuf skips the rest.</summary>
		[ProtoContract]
		public class Stored
		{
			[ProtoMember(1)] public int Mode;
			[ProtoMember(3)] public Dictionary<string, bool> StoredCustomBooleans;
			[ProtoMember(4)] public Dictionary<string, int> StoredCustomCounters;
			[ProtoMember(35)] public string WeaponsSystemProfile;
		}

		readonly List<IMySlimBlock> blocks = new List<IMySlimBlock>();

		protected override void Register()
		{
			Adds<IMyCubeGrid>("npc.mode", "the grid's MES behavior mode (Init, ApproachTarget, WaitingForTarget...)", grid =>
			{
				var stored = Read(grid);
				if (stored == null)
					return "unsaved";
				int mode = stored.Mode;
				return mode >= 0 && mode < Modes.Length ? Modes[mode] : mode.ToString();
			});
			Adds<IMyCubeGrid>("npc.weapons", "the grid's MES weapon system profile (the behavior's [WeaponSystem:], or its subclass default)", grid =>
			{
				var stored = Read(grid);
				if (stored == null)
					return "unsaved";
				return string.IsNullOrEmpty(stored.WeaponsSystemProfile) ? "none" : stored.WeaponsSystemProfile;
			});
			Adds<IMyCubeGrid>("npc.counters", "the grid's MES behavior counters, as name=value, sorted", grid =>
			{
				var stored = Read(grid);
				if (stored == null)
					return "unsaved";
				var counters = stored.StoredCustomCounters;
				if (counters == null || counters.Count == 0)
					return "none";
				var list = new List<string>();
				foreach (var pair in counters)
					list.Add(pair.Key + "=" + pair.Value);
				list.Sort(StringComparer.Ordinal);
				return string.Join(", ", list);
			});
			Adds<IMyCubeGrid>("npc.booleans", "the grid's MES behavior booleans that are true, sorted", grid =>
			{
				var stored = Read(grid);
				if (stored == null)
					return "unsaved";
				var booleans = stored.StoredCustomBooleans;
				var list = new List<string>();
				if (booleans != null)
					foreach (var pair in booleans)
						if (pair.Value)
							list.Add(pair.Key);
				list.Sort(StringComparer.Ordinal);
				return list.Count == 0 ? "none" : string.Join(", ", list);
			});
		}

		// null until MES has saved the behavior once (each value then reads unsaved, so until can wait for it)
		Stored Read(IMyCubeGrid grid)
		{
			blocks.Clear();
			grid.GetBlocks(blocks);
			foreach (var block in blocks)
			{
				var remote = block.FatBlock as IMyRemoteControl;
				string data;
				if (remote == null || remote.Storage == null || !remote.Storage.TryGetValue(SettingsKey, out data) || string.IsNullOrEmpty(data))
					continue;
				return MyAPIGateway.Utilities.SerializeFromBinary<Stored>(Convert.FromBase64String(data));
			}
			return null;
		}
	}
}
