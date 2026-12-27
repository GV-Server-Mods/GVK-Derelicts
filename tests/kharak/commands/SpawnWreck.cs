using System;
using System.Collections.Generic;
using Sandbox.ModAPI;
using VRage.Game.Components;
using VRage.Game.ModAPI;
using VRageMath;

namespace GVKDerelicts.Tests
{
	/// <summary>
	/// spawnwreck asks MES for a wreck again until it is there. One request can fail for reasons a test doesn't care about:
	/// MES found no flat spot in the directions it tried, or a wreck it spawned by itself holds the one place per size.
	/// </summary>
	[MySessionComponentDescriptor(MyUpdateOrder.AfterSimulation)]
	public class SpawnWreck : SETestKit.ModCommands
	{
		const int MaxTries = 24;
		const double SecondsPerTry = 5;
		string group, wreck;
		int tries;
		double askedAt;

		protected override void Register()
		{
			On("spawnwreck", "spawnwreck <MES spawn group> as <grid name>", "removes every wreck (every Unit, for a NUN name), then asks MES for this one, up to " + MaxTries + " times (until <grid name> exists=true within=60)", words =>
			{
				string text = string.Join(" ", words);
				int split = text.IndexOf(" as ", StringComparison.Ordinal);
				if (split < 1)
					throw new Exception("usage: spawnwreck <MES spawn group> as <grid name>");
				if (MesActions.chatCommand == null)
					throw new Exception("MES did not hand over its API");
				group = text.Substring(0, split);
				wreck = text.Substring(split + 4);
				tries = 0;
				Ask();
				return null;
			});
		}

		public override void UpdateAfterSimulation()
		{
			if (group == null)
				return;
			// Checked every tick: a test may remove the wreck again right after it sees it
			if (Wrecks().Exists(grid => grid.CustomName == wreck))
				group = null;
			else if (MyAPIGateway.Session.ElapsedPlayTime.TotalSeconds - askedAt >= SecondsPerTry)
			{
				if (tries >= MaxTries)
					group = null;
				else
					Ask();
			}
		}

		void Ask()
		{
			tries++;
			askedAt = MyAPIGateway.Session.ElapsedPlayTime.TotalSeconds;
			foreach (var grid in Wrecks())
				grid.Close();
			var player = MyAPIGateway.Session.Player;
			MesActions.chatCommand("/MES.SPI." + group, MatrixD.CreateTranslation(player.GetPosition()), player.IdentityId, player.SteamUserId);
		}

		// A Unit group spawns one of its prefabs at random, so asking for a Unit replaces every Unit until it is the one
		List<IMyCubeGrid> Wrecks()
		{
			bool unit = wreck.StartsWith("NUN ");
			var found = new List<IMyCubeGrid>();
			MyAPIGateway.Entities.GetEntities(null, e =>
			{
				var grid = e as IMyCubeGrid;
				if (grid == null || grid.MarkedForClose)
					return false;
				string name = grid.CustomName;
				if (unit ? name.StartsWith("NUN ") : name.StartsWith("NWL ") || name.StartsWith("NWM ") || name.StartsWith("NWS "))
					found.Add(grid);
				return false;
			});
			return found;
		}
	}
}
