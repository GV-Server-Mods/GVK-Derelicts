using System.Collections.Generic;
using VRage.Game.Components;
using VRage.Game.ModAPI;

namespace GVKDerelicts.Tests
{
	/// <summary>
	/// Test only: how many pieces a grid's blocks form when joined by mount points (IMySlimBlock.GetNeighbours, the links the
	/// game's split check walks, MyDisconnectHelper.Disconnect). A prefab that loads with 2 or more splits apart once any block on
	/// it is removed, so a removed block that held parts together shows here (hub GVK-Settings#631).
	/// </summary>
	[MySessionComponentDescriptor(MyUpdateOrder.NoUpdate)]
	public class Pieces : SETestKit.ModCommands
	{
		readonly List<IMySlimBlock> all = new List<IMySlimBlock>();
		readonly List<IMySlimBlock> next = new List<IMySlimBlock>();
		readonly HashSet<IMySlimBlock> seen = new HashSet<IMySlimBlock>();
		readonly Queue<IMySlimBlock> queue = new Queue<IMySlimBlock>();

		protected override void Register()
		{
			Adds<IMyCubeGrid>("pieces", "how many parts the grid's blocks form when joined by mount points (1 = one connected grid)", grid =>
			{
				all.Clear();
				seen.Clear();
				grid.GetBlocks(all);
				int pieces = 0;
				foreach (var start in all)
				{
					if (!seen.Add(start))
						continue;
					pieces++;
					queue.Enqueue(start);
					while (queue.Count > 0)
					{
						next.Clear();
						queue.Dequeue().GetNeighbours(next);
						foreach (var block in next)
							if (seen.Add(block))
								queue.Enqueue(block);
					}
				}
				return pieces;
			});
		}
	}
}
