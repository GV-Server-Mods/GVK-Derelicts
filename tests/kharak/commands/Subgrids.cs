using System;
using System.Collections.Generic;
using Sandbox.Common.ObjectBuilders;
using Sandbox.ModAPI;
using VRage;
using VRage.Game;
using VRage.Game.Components;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRageMath;

namespace GVKDerelicts.Tests
{
	/// <summary>
	/// Test only: gives a grid a subgrid (no alliance Outpost or Turret prefab has one), and hides a grid as Torch Concealment does.
	/// </summary>
	[MySessionComponentDescriptor(MyUpdateOrder.NoUpdate)]
	public class Subgrids : SETestKit.ModCommands
	{
		// Tall enough that the tower's middle clears an Outpost's world box, whose corners reach far out on a tilted grid
		const int TowerBlocks = 80;
		const EntityFlags Concealed = (EntityFlags)4;

		protected override void Register()
		{
			On("tower", "tower <grid name> as <name>", "puts a rotor on the grid's highest block with a 200 m armor tower on its head: one subgrid, clear of the grid", words =>
			{
				string[] parts = string.Join(" ", words).Split(new[] { " as " }, StringSplitOptions.None);
				if (parts.Length != 2)
					throw new Exception("usage: tower <grid name> as <name>");
				IMyCubeGrid grid = GridNamed(parts[0]);
				long owner = grid.BigOwners.Count == 0 ? 0 : grid.BigOwners[0];
				var slims = new List<IMySlimBlock>();
				grid.GetBlocks(slims);
				Vector3I top = slims[0].Max;
				foreach (var slim in slims)
					if (slim.Max.Y > top.Y)
						top = slim.Max;
				var rotor = grid.AddBlock(new MyObjectBuilder_MotorStator
				{
					SubtypeName = "LargeStator", Min = top + Vector3I.Up, Owner = owner, BuiltBy = owner, IntegrityPercent = 1, BuildPercent = 1,
					BlockOrientation = new SerializableBlockOrientation(Base6Directions.Direction.Forward, Base6Directions.Direction.Up),
				}, false);
				var joint = rotor == null ? null : rotor.FatBlock as Sandbox.ModAPI.IMyMechanicalConnectionBlock;
				if (joint == null)
					throw new Exception("the rotor does not fit on " + grid.CustomName);
				joint.OnBuildSuccess(owner, true);
				IMyCubeGrid head = joint.TopGrid;
				if (head == null)
					throw new Exception("the rotor got no head");
				for (int i = 1; i <= TowerBlocks; i++)
					head.AddBlock(new MyObjectBuilder_CubeBlock { SubtypeName = "LargeBlockArmorBlock", Min = new Vector3I(0, i, 0), IntegrityPercent = 1, BuildPercent = 1 }, false);
				// The game grows a grid's box only when it rebuilds the grid, and MES aims at the box
				head.PositionComp.LocalAABB = new BoundingBox((Vector3)head.Min * head.GridSize - head.GridSize / 2, (Vector3)head.Max * head.GridSize + head.GridSize / 2);
				head.CustomName = parts[1];
				return null;
			});

			On("conceal", "conceal <grid name>", "stops the grid and its blocks as Torch Concealment does (game logic keeps running: a mod may not stop it)", words =>
			{
				foreach (var entity in WithBlocks(GridNamed(string.Join(" ", words))))
				{
					MyAPIGateway.Entities.UnregisterForUpdate(entity);
					entity.Flags |= Concealed;
				}
				return null;
			});

			On("reveal", "reveal <grid name>", "undoes conceal", words =>
			{
				foreach (var entity in WithBlocks(GridNamed(string.Join(" ", words))))
				{
					MyAPIGateway.Entities.RegisterForUpdate(entity);
					entity.Flags &= ~Concealed;
				}
				return null;
			});

			On("pick", "pick <text> as <name>", "renames the first main grid (10+ blocks) whose name holds the text, for a spawn that brings several", words =>
			{
				string[] parts = string.Join(" ", words).Split(new[] { " as " }, StringSplitOptions.None);
				if (parts.Length != 2)
					throw new Exception("usage: pick <text> as <name>");
				IMyCubeGrid first = null;
				MyAPIGateway.Entities.GetEntities(null, e =>
				{
					var grid = e as Sandbox.Game.Entities.MyCubeGrid;
					if (grid != null && grid.BlocksCount >= 10 && grid.DisplayName.Contains(parts[0]) && (first == null || grid.EntityId < first.EntityId))
						first = grid;
					return false;
				});
				if (first == null)
					throw new Exception("no main grid holds " + parts[0]);
				first.CustomName = parts[1];
				return null;
			});
		}

		static IMyCubeGrid GridNamed(string name)
		{
			var found = new HashSet<IMyEntity>();
			MyAPIGateway.Entities.GetEntities(found, e => e is IMyCubeGrid && ((IMyCubeGrid)e).CustomName == name);
			if (found.Count != 1)
				throw new Exception(found.Count + " grids are named " + name);
			foreach (var entity in found)
				return (IMyCubeGrid)entity;
			return null;
		}

		static List<IMyEntity> WithBlocks(IMyCubeGrid grid)
		{
			var all = new List<IMyEntity> { grid };
			var slims = new List<IMySlimBlock>();
			grid.GetBlocks(slims, b => b.FatBlock != null);
			foreach (var slim in slims)
				all.Add(slim.FatBlock);
			return all;
		}
	}
}
