using System;
using System.Collections.Generic;
using Sandbox.ModAPI;
using VRage.Game.Components;
using VRage.ModAPI;
using VRageMath;

namespace GVKDerelicts.Tests
{
	/// <summary>
	/// The actions MES behaviors run, per grid: what /MES.IGLBD.Action would copy, read through MES's own API instead
	/// (BehaviorTriggerActivationWatcher, called before every action runs: MES Behavior/Subsystems/Trigger/ActionSystem.cs).
	/// MES hands its API to mods listening on 1521905890 in its BeforeStart, so this listens from LoadData.
	/// Test code only: setk compiles it into its engine copy of the mod and never into the published one.
	/// </summary>
	[MySessionComponentDescriptor(MyUpdateOrder.NoUpdate)]
	public class MesActions : SETestKit.ModCommands
	{
		const long MesApiId = 1521905890;
		readonly List<Ran> ran = new List<Ran>();

		struct Ran
		{
			public long Grid;
			public string Name, Action;
		}
		Action<bool, Action<IMyRemoteControl, string, string, IMyEntity, Vector3D>> watcher;

		public override void LoadData()
		{
			MyAPIGateway.Utilities.RegisterMessageHandler(MesApiId, OnMesApi);
		}

		protected override void UnloadData()
		{
			MyAPIGateway.Utilities.UnregisterMessageHandler(MesApiId, OnMesApi);
			if (watcher != null)
				watcher(false, Record);
		}

		void OnMesApi(object data)
		{
			var api = data as Dictionary<string, Delegate>;
			if (api == null || watcher != null)
				return;
			watcher = (Action<bool, Action<IMyRemoteControl, string, string, IMyEntity, Vector3D>>)api["BehaviorTriggerActivationWatcher"];
			watcher(true, Record);
		}

		void Record(IMyRemoteControl remote, string trigger, string action, IMyEntity target, Vector3D waypoint)
		{
			if (remote != null && remote.CubeGrid != null)
				ran.Add(new Ran { Grid = remote.CubeGrid.EntityId, Name = remote.CubeGrid.CustomName, Action = action });
		}

		// The actions of the last grid that ran one under this name: an earlier grid with the same name is left out.
		List<string> ActionsOf(string name)
		{
			long grid = 0;
			foreach (var entry in ran)
				if (entry.Name == name)
					grid = entry.Grid;
			var list = new List<string>();
			foreach (var entry in ran)
				if (entry.Grid == grid && grid != 0)
					list.Add(entry.Action);
			return list;
		}

		protected override void Register()
		{
			On("actions", "actions <grid name>", "every MES action the grid's behavior ran, in order", words =>
			{
				if (watcher == null)
					throw new Exception("MES did not hand over its API");
				var list = ActionsOf(string.Join(" ", words));
				return list.Count == 0 ? "none" : string.Join(", ", list);
			});

			// GVK's defeat (GVK-Universal-TriggerGroup-DefeatedAndAttacked): one explosion effect action, Blue for GAALSIEN and
			// KHAANEPH (GVK-Universal-TriggerTags-Explosions.sbc), and one defeat line: the grid's own last words
			// (GVK-Universal-Action-DefeatedLastWords plays its bank's Defeated cue) or, for a grid with no last words, the
			// Sensors line (GVK-Universal-Action-DefeatedChat-*, which runs only then). No defeat action may run twice.
			On("defeat", "defeat <blue|regular> <grid name>", "fails unless the grid's defeat ran one explosion of that colour, one defeat line and nothing twice", words =>
			{
				if (watcher == null)
					throw new Exception("MES did not hand over its API");
				bool blue = words[0] == "blue";
				var list = ActionsOf(string.Join(" ", words.GetRange(1, words.Count - 1)));
				int explosions = 0, wrongColour = 0, sensors = 0, lastWords = 0;
				var seen = new List<string>();
				var twice = new List<string>();
				foreach (string action in list)
				{
					bool defeat = action.Contains("ExplosionEffects") || action.Contains("DefeatedChat") || action.Contains("DefeatedLastWords");
					if (defeat && seen.Contains(action) && !twice.Contains(action))
						twice.Add(action);
					seen.Add(action);
					if (action.Contains("ExplosionEffects"))
					{
						explosions++;
						if (action.Contains("Blue") != blue)
							wrongColour++;
					}
					if (action.Contains("DefeatedChat"))
						sensors++;
					if (action.Contains("DefeatedLastWords"))
						lastWords++;
				}
				int lines = sensors > 0 ? sensors : lastWords;
				string found = explosions + " explosions, " + lines + " defeat lines" + (twice.Count == 0 ? "" : ", twice: " + string.Join(", ", twice))
					+ " (" + (list.Count == 0 ? "no actions" : string.Join(", ", list)) + ")";
				if (explosions != 1 || wrongColour != 0 || lines != 1 || twice.Count != 0)
					throw new Exception(found);
				return found;
			});
		}
	}
}
