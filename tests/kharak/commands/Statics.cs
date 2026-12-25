using System;
using System.Collections.Generic;
using Sandbox.ModAPI;
using VRage.Game.Components;
using VRage.Game.ModAPI;
using VRageMath;

namespace GVKDerelicts.Tests
{
	/// <summary>
	/// Test only: the statics a scenario waits for, each found exactly once (runbook B4g). Several statics share a prefab, so a count
	/// alone could hide one missing behind one doubled: two of a name closer than Near are one static spawned twice.
	/// </summary>
	[MySessionComponentDescriptor(MyUpdateOrder.NoUpdate)]
	public class Statics : SETestKit.ModCommands
	{
		const double Near = 100;
		readonly Dictionary<string, int> wanted = new Dictionary<string, int>();

		protected override void Register()
		{
			On("statics", "statics clear | statics <count> <exact grid name>", "the statics to look for (statics.missing, statics.doubled)", words =>
			{
				if (words[0] == "clear")
					wanted.Clear();
				else
					wanted[string.Join(" ", words.GetRange(1, words.Count - 1))] = int.Parse(words[0]);
				return null;
			});

			Adds<IMySession>("statics.missing", "the wanted statics not in the world yet, as <name> <found>/<wanted>, or none", session =>
			{
				if (wanted.Count == 0)
					throw new Exception("no statics wanted: statics <count> <name>");
				var list = new List<string>();
				foreach (var pair in wanted)
				{
					int found = Named(pair.Key).Count;
					if (found < pair.Value)
						list.Add(pair.Key + " " + found + "/" + pair.Value);
				}
				return list.Count == 0 ? "none" : string.Join(", ", list);
			});

			Adds<IMySession>("statics.doubled", "the wanted statics found too often or twice in one place, or none", session =>
			{
				var list = new List<string>();
				foreach (var pair in wanted)
				{
					List<Vector3D> places = Named(pair.Key);
					bool doubled = places.Count > pair.Value;
					for (int i = 0; i < places.Count && !doubled; i++)
						for (int j = i + 1; j < places.Count && !doubled; j++)
							doubled = Vector3D.DistanceSquared(places[i], places[j]) < Near * Near;
					if (doubled)
						list.Add(pair.Key + " " + places.Count + "/" + pair.Value);
				}
				return list.Count == 0 ? "none" : string.Join(", ", list);
			});

			// D19: a store holds its own stock and a WeaponCore weapon (a conveyor sorter) its ammo, so neither is lived-in loot.
			Adds<IMySession>("statics.livedin", "blocks of the wanted statics that hold items and are no cargo, store, weapon, power or gas block, as <grid>/<block>, or none", session =>
			{
				var list = new List<string>();
				var slims = new List<IMySlimBlock>();
				foreach (var pair in wanted)
					foreach (var grid in Grids(pair.Key))
					{
						slims.Clear();
						grid.GetBlocks(slims, b => b.FatBlock != null && b.FatBlock.HasInventory);
						foreach (var slim in slims)
						{
							var fat = slim.FatBlock;
							if (fat is IMyCargoContainer || fat is IMyStoreBlock || fat is IMyConveyorSorter || fat is IMyUserControllableGun
								|| fat is IMyPowerProducer || fat is IMyGasGenerator || fat is IMyGasTank)
								continue;
							for (int i = 0; i < fat.InventoryCount; i++)
								if (fat.GetInventory(i).ItemCount > 0)
								{
									list.Add(pair.Key + "/" + fat.BlockDefinition.SubtypeName);
									break;
								}
						}
					}
				list.Sort(StringComparer.Ordinal);
				return list.Count == 0 ? "none" : string.Join(", ", list);
			});
		}

		static List<Vector3D> Named(string name)
		{
			var places = new List<Vector3D>();
			foreach (var grid in Grids(name))
				places.Add(grid.GetPosition());
			return places;
		}

		static List<IMyCubeGrid> Grids(string name)
		{
			var found = new List<IMyCubeGrid>();
			MyAPIGateway.Entities.GetEntities(null, e =>
			{
				var grid = e as IMyCubeGrid;
				if (grid != null && !grid.MarkedForClose && grid.CustomName == name)
					found.Add(grid);
				return false;
			});
			return found;
		}
	}
}
