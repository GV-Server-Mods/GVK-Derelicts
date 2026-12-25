using System;
using System.Collections.Generic;
using Sandbox.ModAPI;
using VRage.Game.Components;
using VRage.Game.ModAPI;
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
	public partial class MesActions : SETestKit.ModCommands
	{
		const long MesApiId = 1521905890;
		readonly List<Ran> ran = new List<Ran>();

		struct Ran
		{
			public long Grid;
			public string Name, Action, Target;
			public double Time;
		}
		Action<bool, Action<IMyRemoteControl, string, string, IMyEntity, Vector3D>> watcher;
		internal static Action<string, MatrixD, long, ulong> chatCommand;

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
			chatCommand = (Action<string, MatrixD, long, ulong>)api["ChatCommand"];
		}

		void Record(IMyRemoteControl remote, string trigger, string action, IMyEntity target, Vector3D waypoint)
		{
			if (remote != null && remote.CubeGrid != null)
				ran.Add(new Ran { Grid = remote.CubeGrid.EntityId, Name = remote.CubeGrid.CustomName, Action = action,
					Target = NameOf(target), Time = MyAPIGateway.Session.ElapsedPlayTime.TotalSeconds });
		}

		// MES's target is a grid, a block (its grid is named) or a character.
		static string NameOf(IMyEntity target)
		{
			if (target == null)
				return "none";
			var block = target as IMyCubeBlock;
			if (block != null)
				return block.CubeGrid.CustomName;
			var grid = target as IMyCubeGrid;
			if (grid != null)
				return grid.CustomName;
			return "character " + target.DisplayName;
		}

		List<Ran> RunBy(IMyCubeGrid grid)
		{
			var list = new List<Ran>();
			foreach (var entry in ran)
				if (entry.Grid == grid.EntityId)
					list.Add(entry);
			return list;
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

		partial void RegisterTargets();

		protected override void Register()
		{
			Adds<IMyCubeGrid>("npc.actions", "every MES action this grid's behavior ran, in order, or none", grid =>
			{
				if (watcher == null)
					throw new Exception("MES did not hand over its API");
				var list = new List<string>();
				foreach (var entry in RunBy(grid))
					list.Add(entry.Action);
				return list.Count == 0 ? "none" : string.Join(", ", list);
			});

			// npc.target and npc.targets, in the engine only (MesTargets.cs)
			RegisterTargets();

			On("actions", "actions <grid name>", "every MES action the grid's behavior ran, in order", words =>
			{
				if (watcher == null)
					throw new Exception("MES did not hand over its API");
				var list = ActionsOf(string.Join(" ", words));
				return list.Count == 0 ? "none" : string.Join(", ", list);
			});

			// For a line that must reach the player exactly once: setk live cannot read the chat, but each line is one action.
			On("actionran", "actionran <count> <part of the action name> <grid name>", "fails unless the grid's behavior ran actions with that in their name that many times", words =>
			{
				if (watcher == null)
					throw new Exception("MES did not hand over its API");
				int count = int.Parse(words[0]);
				var list = ActionsOf(string.Join(" ", words.GetRange(2, words.Count - 2)));
				int found = 0;
				foreach (string action in list)
					if (action.Contains(words[1]))
						found++;
				string text = found + " times " + words[1] + " (" + (list.Count == 0 ? "no actions" : string.Join(", ", list)) + ")";
				if (found != count)
					throw new Exception(text);
				return text;
			});

			// /MES.Debug.DeleteGrid removes the first grid on the camera's line as an MES despawn (DespawnMES triggers run). The
			// API hands MES the camera: here at the grid's centre, looking away from the planet, so no grid below is on the line.
			On("mesdespawn", "mesdespawn <grid name>", "MES despawns the grid as /MES.Debug.DeleteGrid does", words =>
			{
				if (chatCommand == null)
					throw new Exception("MES did not hand over its API");
				string name = string.Join(" ", words);
				IMyCubeGrid grid = null;
				MyAPIGateway.Entities.GetEntities(null, e =>
				{
					var found = e as IMyCubeGrid;
					if (found != null && found.CustomName == name)
						grid = found;
					return false;
				});
				if (grid == null)
					throw new Exception("no grid named " + name);
				var centre = grid.WorldAABB.Center;
				var planet = Sandbox.Game.Entities.MyGamePruningStructure.GetClosestPlanet(centre);
				var up = planet == null ? Vector3D.Up : Vector3D.Normalize(centre - planet.PositionComp.WorldAABB.Center);
				// MES takes whichever grid on the line it registered first, so a bigger one there would make the check worthless.
				// A subgrid tower may stand sideways or below its grid: then the line runs along the tower instead.
				var mine = (Sandbox.Game.Entities.MyCubeGrid)grid;
				var ways = new[] { up, grid.WorldMatrix.Up, grid.WorldMatrix.Down };
				string blocker = null;
				foreach (var way in ways)
				{
					blocker = null;
					var line = new LineD(centre, centre + way * 10000);
					MyAPIGateway.Entities.GetEntities(null, e =>
					{
						var other = e as Sandbox.Game.Entities.MyCubeGrid;
						if (other != null && other != mine && other.BlocksCount > mine.BlocksCount && other.PositionComp.WorldAABB.Intersects(ref line))
							blocker = other.DisplayName;
						return false;
					});
					up = way;
					if (blocker == null)
						break;
				}
				if (blocker != null)
					throw new Exception(blocker + " is on the line too");
				var player = MyAPIGateway.Session.Player;
				chatCommand("/MES.Debug.DeleteGrid", MatrixD.CreateWorld(centre, up, Vector3D.CalculatePerpendicularVector(up)), player.IdentityId, player.SteamUserId);
				return name + " sent";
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
