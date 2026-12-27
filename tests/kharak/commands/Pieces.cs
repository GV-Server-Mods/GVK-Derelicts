using System.Collections.Generic;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Cube;
using VRage.Game.Components;
using VRage.Game.ModAPI;

namespace GVKDerelicts.Tests
{
	/// <summary>
	/// Test only: how many pieces a grid's blocks form when joined by mount points (MySlimBlock.Neighbours, the links the game's
	/// split check walks, MyDisconnectHelper.Disconnect). A prefab that loads with 2 or more splits apart once any block on it is
	/// removed, so a removed block that held parts together shows here (hub GVK-Settings#631).
	/// </summary>
	[MySessionComponentDescriptor(MyUpdateOrder.NoUpdate)]
	public class Pieces : SETestKit.ModCommands
	{
		protected override void Register()
		{
			Adds<IMyCubeGrid>("pieces", "how many parts the grid's blocks form when joined by mount points (1 = one connected grid)", grid =>
			{
				var all = ((MyCubeGrid)grid).GetBlocks();
				var seen = new HashSet<MySlimBlock>();
				var queue = new Queue<MySlimBlock>();
				int pieces = 0;
				foreach (var start in all)
				{
					if (!seen.Add(start))
						continue;
					pieces++;
					queue.Enqueue(start);
					while (queue.Count > 0)
						foreach (var next in queue.Dequeue().Neighbours)
							if (seen.Add(next))
								queue.Enqueue(next);
				}
				return pieces;
			});
		}
	}
}
