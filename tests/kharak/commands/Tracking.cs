using System;
using System.Collections.Generic;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using VRage.Game.Components;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRageMath;

namespace GVKDerelicts.Tests
{
	/// <summary>
	/// How NPC Units move (runbook C26 and C27): track samples each Unit once a second, against its Remote Control (the
	/// block MES steers by) and the ground below it, and the track.* values sum them up.
	/// Test code only: setk compiles it into its engine copy of the mod and never into the published one.
	/// </summary>
	[MySessionComponentDescriptor(MyUpdateOrder.AfterSimulation)]
	public class Tracking : SETestKit.ModCommands
	{
		// A turn counts as hard from this many degrees of heading a second, measured only above 3 m/s
		const double HardTurn = 15;
		readonly Dictionary<long, Track> tracks = new Dictionary<long, Track>();
		IMyCubeGrid obstacle;
		// The cliff top's distance from the planet's centre, once cliffsite has put a Unit at a cliff
		double cliffTop = double.NaN;
		int tick;

		class Track
		{
			public IMyCubeGrid Grid;
			public IMyTerminalBlock Remote;
			public int Samples, Turns, Stopped, LongestStop, Contacts;
			public bool Touching;
			public double Closest = double.MaxValue;
			public double SpeedSum, SpeedMin = double.MaxValue, SpeedMax, TurnSpeedSum, TurnSpeedMin = double.MaxValue;
			public double HeightMin = double.MaxValue, HeightMax, TiltMax, TurnMax, OverTop = double.MinValue;
			public Vector3D Heading;
		}

		protected override void Register()
		{
			On("track", "track <grid name start>", "samples every grid whose name starts so (10 blocks or more, with a Remote Control) once a second from now on", words =>
			{
				string start = string.Join(" ", words);
				tracks.Clear();
				obstacle = null;
				MyAPIGateway.Entities.GetEntities(null, e =>
				{
					var grid = e as IMyCubeGrid;
					if (grid == null || grid.CustomName == null || !grid.CustomName.StartsWith(start))
						return false;
					var found = new List<IMySlimBlock>();
					grid.GetBlocks(found);
					if (found.Count < 10)
						return false;
					foreach (var block in found)
					{
						var remote = block.FatBlock as IMyRemoteControl;
						if (remote != null)
						{
							tracks[grid.EntityId] = new Track { Grid = grid, Remote = remote };
							break;
						}
					}
					return false;
				});
				if (tracks.Count == 0)
					throw new Exception("no grid starting " + start + " with a Remote Control");
				return tracks.Count + " tracked";
			});

			On("obstacle", "obstacle <tracked grid name> <metres> <obstacle grid name>", "puts the obstacle grid on the ground that many metres ahead of the tracked grid, across its path, and counts the tracked grid's contacts with it from now on", words =>
			{
				int split = -1;
				double metres = 0;
				for (int i = 0; i < words.Count && split < 0; i++)
					if (double.TryParse(words[i], out metres))
						split = i;
				if (split < 1)
					throw new Exception("usage: obstacle <tracked grid name> <metres> <obstacle grid name>");
				string unitName = string.Join(" ", words.GetRange(0, split)), wallName = string.Join(" ", words.GetRange(split + 1, words.Count - split - 1));
				Track unit = null;
				foreach (var t in tracks.Values)
					if (t.Grid.CustomName == unitName)
						unit = t;
				if (unit == null)
					throw new Exception(unitName + " is not tracked");
				IMyCubeGrid wall = null;
				MyAPIGateway.Entities.GetEntities(null, e =>
				{
					var grid = e as IMyCubeGrid;
					if (grid != null && grid.CustomName == wallName)
						wall = grid;
					return false;
				});
				if (wall == null)
					throw new Exception("no grid named " + wallName);
				var position = unit.Remote.GetPosition();
				var planet = MyGamePruningStructure.GetClosestPlanet(position);
				var up = Vector3D.Normalize(position - planet.PositionComp.WorldAABB.Center);
				var velocity = (Vector3D)unit.Grid.Physics.LinearVelocity;
				var ahead = velocity - Vector3D.Dot(velocity, up) * up;
				if (ahead.LengthSquared() < 1)
					ahead = unit.Remote.WorldMatrix.Forward - Vector3D.Dot(unit.Remote.WorldMatrix.Forward, up) * up;
				ahead.Normalize();
				var spot = position + ahead * metres;
				var ground = planet.GetClosestSurfacePointGlobal(ref spot);
				// The wall's forward faces the Unit, so its width (left-right) lies across the Unit's path
				var matrix = MatrixD.CreateWorld(ground + up * (wall.WorldAABB.HalfExtents.Length() * 0.5), -ahead, up);
				wall.Physics.LinearVelocity = Vector3.Zero;
				wall.Teleport(matrix);
				obstacle = wall;
				foreach (var t in tracks.Values)
				{
					t.Contacts = 0;
					t.Touching = false;
					t.Closest = double.MaxValue;
				}
				return wall.CustomName + " " + metres + " m ahead of " + unit.Grid.CustomName;
			});

			Adds<IMyCubeGrid>("track.contacts", "how many times the grid's box met the obstacle's since obstacle put it down", grid => Of(grid).Contacts);
			Adds<IMyCubeGrid>("track.closest", "metres from the grid's centre to the obstacle's box at the closest sample since obstacle", grid => Math.Round(Of(grid).Closest, 1));

			// Where Units are tested on the ground: how rough the ground is around the player
			Adds<IMySession>("ground.relief", "the ground in a 400 m square round the player, sampled every 25 m: highest minus lowest, and the steepest 25 m step in degrees", session =>
			{
				var centre = MyAPIGateway.Session.Player.GetPosition();
				var planet = MyGamePruningStructure.GetClosestPlanet(centre);
				var up = Vector3D.Normalize(centre - planet.PositionComp.WorldAABB.Center);
				var east = Vector3D.CalculatePerpendicularVector(up);
				var north = Vector3D.Cross(up, east);
				var heights = new double[17, 17];
				double low = double.MaxValue, high = double.MinValue, steepest = 0;
				for (int x = 0; x < 17; x++)
					for (int y = 0; y < 17; y++)
					{
						var point = centre + east * ((x - 8) * 25) + north * ((y - 8) * 25);
						var surface = planet.GetClosestSurfacePointGlobal(ref point);
						double height = Vector3D.Distance(surface, planet.PositionComp.WorldAABB.Center);
						heights[x, y] = height;
						low = Math.Min(low, height);
						high = Math.Max(high, height);
						if (x > 0)
							steepest = Math.Max(steepest, Math.Abs(height - heights[x - 1, y]));
						if (y > 0)
							steepest = Math.Max(steepest, Math.Abs(height - heights[x, y - 1]));
					}
				return string.Format("relief {0:0} m, steepest {1:0} deg", high - low, MathHelper.ToDegrees(Math.Atan(steepest / 25)));
			});

			// Where a cliff is (runbook C27 (b)): the steepest 10 m step in a 300 m square round the player
			Adds<IMySession>("ground.cliff", "the steepest 10 m step of ground in a 300 m square round the player: foot x,y,z, top x,y,z and the rise in metres", session =>
			{
				Vector3D foot, top;
				double rise = Cliff(MyAPIGateway.Session.Player.GetPosition(), out foot, out top);
				return string.Format("foot {0:0},{1:0},{2:0} top {3:0},{4:0},{5:0} rise {6:0.0} m", foot.X, foot.Y, foot.Z, top.X, top.Y, top.Z, rise);
			});

			On("cliffsite", "cliffsite <unit grid name> <metres before> <bait grid name> <metres beyond> at <x,y,z>", "finds the cliff as ground.cliff does round x,y,z and puts the Unit on the ground that far before its foot, facing it, and the bait grid that far past its top, so the Unit's way to the bait runs up the face", words =>
			{
				const string usage = "usage: cliffsite <unit grid name> <metres before> <bait grid name> <metres beyond> at <x,y,z>";
				int at = words.LastIndexOf("at");
				if (at < 0 || at != words.Count - 2)
					throw new Exception(usage);
				string[] xyz = words[at + 1].Split(',');
				var near = new Vector3D(double.Parse(xyz[0]), double.Parse(xyz[1]), double.Parse(xyz[2]));
				words = words.GetRange(0, at);
				int first = -1, second = -1;
				double before = 0, beyond = 0, number;
				for (int i = 0; i < words.Count; i++)
					if (double.TryParse(words[i], out number))
					{
						if (first < 0) { first = i; before = number; }
						else if (second < 0) { second = i; beyond = number; }
					}
				if (first < 1 || second != words.Count - 1)
					throw new Exception(usage);
				var unit = GridNamed(string.Join(" ", words.GetRange(0, first)));
				var bait = GridNamed(string.Join(" ", words.GetRange(first + 1, second - first - 1)));
				Vector3D foot, top;
				double rise = Cliff(near, out foot, out top);
				var planet = MyGamePruningStructure.GetClosestPlanet(foot);
				var up = Vector3D.Normalize(foot - planet.PositionComp.WorldAABB.Center);
				var across = top - foot;
				var ahead = Vector3D.Normalize(across - Vector3D.Dot(across, up) * up);
				Put(unit, foot - ahead * before, ahead, planet);
				Put(bait, top + ahead * beyond, -ahead, planet);
				cliffTop = Vector3D.Distance(top, planet.PositionComp.WorldAABB.Center);
				foreach (var t in tracks.Values)
					t.OverTop = double.MinValue;
				return string.Format("{0} {1} m before a {2:0} m step, {3} {4} m past it", unit.CustomName, before, rise, bait.CustomName, beyond);
			});

			// Scenarios print only failures: this puts the numbers where setk sim log reads them

			// Scenarios print only failures: this puts the numbers where setk sim log reads them
			On("tracklog", "tracklog <label>", "writes each tracked grid's track.summary to the game log as GVK_Derelicts track <label>: <grid>: <summary>", words =>
			{
				string label = string.Join(" ", words);
				foreach (var t in tracks.Values)
					VRage.Utils.MyLog.Default.WriteLineAndConsole("GVK_Derelicts track " + label + ": " + t.Grid.CustomName + ": " + Summary(t)
						+ (obstacle == null ? "" : "; contacts " + t.Contacts + ", closest " + Math.Round(t.Closest, 1) + " m"));
				return tracks.Count + " logged";
			});

			Adds<IMyCubeGrid>("track.summary", "what track saw: speed along the ground, speed in hard turns, height above ground, tilt", grid =>
			{
				return Summary(Of(grid));
			});
			Adds<IMyCubeGrid>("track.seconds", "how many seconds track sampled the grid", grid => Of(grid).Samples);
			Adds<IMyCubeGrid>("track.turns", "how many samples turned " + HardTurn + " degrees a second or more", grid => Of(grid).Turns);
			Adds<IMyCubeGrid>("track.speed.avg", "average m/s along the ground", grid => Math.Round(Of(grid).SpeedSum / Math.Max(1, Of(grid).Samples), 1));
			Adds<IMyCubeGrid>("track.turnspeed.min", "lowest m/s along the ground in a hard turn, or -1 without one", grid => Of(grid).Turns == 0 ? -1 : Math.Round(Of(grid).TurnSpeedMin, 1));
			Adds<IMyCubeGrid>("track.height.min", "lowest metres from the grid's centre down to the ground", grid => Math.Round(Of(grid).HeightMin, 1));
			Adds<IMyCubeGrid>("track.height.max", "highest metres from the grid's centre down to the ground", grid => Math.Round(Of(grid).HeightMax, 1));
			Adds<IMyCubeGrid>("track.tilt.max", "most degrees between the Remote Control's up and straight up", grid => Math.Round(Of(grid).TiltMax, 1));
			Adds<IMyCubeGrid>("track.stop", "longest run of seconds below 1 m/s along the ground", grid => Of(grid).LongestStop);
			Adds<IMyCubeGrid>("track.overtop", "the most metres the grid's centre rose above the level of the cliff top since cliffsite (negative: it stayed below), or -9999 before a sample after a cliffsite", grid =>
				Of(grid).OverTop == double.MinValue ? -9999 : Math.Round(Of(grid).OverTop, 1));
		}

		// The steepest 10 m step in a 300 m square round a point, sampled every 10 m: its rise, low point and high point
		static double Cliff(Vector3D centre, out Vector3D foot, out Vector3D top)
		{
			var planet = MyGamePruningStructure.GetClosestPlanet(centre);
			var middle = planet.PositionComp.WorldAABB.Center;
			var up = Vector3D.Normalize(centre - middle);
			var east = Vector3D.CalculatePerpendicularVector(up);
			var north = Vector3D.Cross(up, east);
			var points = new Vector3D[31, 31];
			for (int x = 0; x < 31; x++)
				for (int y = 0; y < 31; y++)
				{
					var point = centre + east * ((x - 15) * 10) + north * ((y - 15) * 10);
					points[x, y] = planet.GetClosestSurfacePointGlobal(ref point);
				}
			double rise = 0;
			foot = top = centre;
			for (int x = 0; x < 31; x++)
				for (int y = 0; y < 31; y++)
					for (int d = 0; d < 2; d++)
					{
						int nx = x + (d == 0 ? 1 : 0), ny = y + (d == 1 ? 1 : 0);
						if (nx > 30 || ny > 30)
							continue;
						double a = Vector3D.Distance(points[x, y], middle), b = Vector3D.Distance(points[nx, ny], middle);
						if (Math.Abs(a - b) <= rise)
							continue;
						rise = Math.Abs(a - b);
						foot = a < b ? points[x, y] : points[nx, ny];
						top = a < b ? points[nx, ny] : points[x, y];
					}
			return rise;
		}

		// A grid on the ground at a spot, its forward along the ground, standing still
		static void Put(IMyCubeGrid grid, Vector3D spot, Vector3D forward, MyPlanet planet)
		{
			var ground = planet.GetClosestSurfacePointGlobal(ref spot);
			var up = Vector3D.Normalize(ground - planet.PositionComp.WorldAABB.Center);
			var flat = Vector3D.Normalize(forward - Vector3D.Dot(forward, up) * up);
			double lift = grid.WorldAABB.HalfExtents.Length() * 0.6 + 1;
			if (grid.Physics != null)
			{
				grid.Physics.LinearVelocity = Vector3.Zero;
				grid.Physics.AngularVelocity = Vector3.Zero;
			}
			grid.Teleport(MatrixD.CreateWorld(ground + up * lift, flat, up));
		}

		static IMyCubeGrid GridNamed(string name)
		{
			IMyCubeGrid found = null;
			MyAPIGateway.Entities.GetEntities(null, e =>
			{
				var grid = e as IMyCubeGrid;
				if (grid != null && grid.CustomName == name)
					found = grid;
				return false;
			});
			if (found == null)
				throw new Exception("no grid named " + name);
			return found;
		}

		static string Summary(Track t)
		{
			if (t.Samples == 0)
				return "no samples (closed or no physics)";
			return string.Format("{0} s; speed avg {1:0.0} min {2:0.0} max {3:0.0}; {4} hard turns (max {5:0} deg/s), speed in them avg {6} min {7}; height {8:0.0}-{9:0.0} m; tilt max {10:0} deg; longest stop {11} s",
				t.Samples, t.SpeedSum / Math.Max(1, t.Samples), t.SpeedMin, t.SpeedMax, t.Turns, t.TurnMax,
				t.Turns == 0 ? "-" : (t.TurnSpeedSum / t.Turns).ToString("0.0"), t.Turns == 0 ? "-" : t.TurnSpeedMin.ToString("0.0"),
				t.HeightMin, t.HeightMax, t.TiltMax, t.LongestStop);
		}

		Track Of(IMyCubeGrid grid)
		{
			Track t;
			if (!tracks.TryGetValue(grid.EntityId, out t))
				throw new Exception(grid.CustomName + " is not tracked");
			return t;
		}

		public override void UpdateAfterSimulation()
		{
			if (tracks.Count == 0 || ++tick < 60)
				return;
			tick = 0;
			foreach (var t in tracks.Values)
				if (!t.Grid.MarkedForClose && t.Grid.Physics != null && !t.Remote.MarkedForClose)
					Sample(t);
		}

		void Sample(Track t)
		{
			var position = t.Remote.GetPosition();
			var planet = MyGamePruningStructure.GetClosestPlanet(position);
			if (planet == null)
				return;
			var up = Vector3D.Normalize(position - planet.PositionComp.WorldAABB.Center);
			var velocity = (Vector3D)t.Grid.Physics.LinearVelocity;
			var flat = velocity - Vector3D.Dot(velocity, up) * up;
			double speed = flat.Length();
			var centre = t.Grid.WorldAABB.Center;
			double height = Vector3D.Distance(centre, planet.GetClosestSurfacePointGlobal(ref centre));
			double tilt = MathHelper.ToDegrees(Math.Acos(MathHelper.Clamp(Vector3D.Dot(t.Remote.WorldMatrix.Up, up), -1, 1)));

			t.Samples++;
			if (!double.IsNaN(cliffTop))
				t.OverTop = Math.Max(t.OverTop, Vector3D.Distance(centre, planet.PositionComp.WorldAABB.Center) - cliffTop);
			t.SpeedSum += speed;
			t.SpeedMin = Math.Min(t.SpeedMin, speed);
			t.SpeedMax = Math.Max(t.SpeedMax, speed);
			t.HeightMin = Math.Min(t.HeightMin, height);
			t.HeightMax = Math.Max(t.HeightMax, height);
			t.TiltMax = Math.Max(t.TiltMax, tilt);
			t.Stopped = speed < 1 ? t.Stopped + 1 : 0;
			t.LongestStop = Math.Max(t.LongestStop, t.Stopped);
			if (obstacle != null && !obstacle.MarkedForClose)
			{
				t.Closest = Math.Min(t.Closest, obstacle.WorldAABB.Distance(centre));
				bool touching = obstacle.WorldAABB.Intersects(t.Grid.WorldAABB);
				if (touching && !t.Touching)
					t.Contacts++;
				t.Touching = touching;
			}

			if (speed < 3)
			{
				t.Heading = Vector3D.Zero;
				return;
			}
			var heading = flat / speed;
			if (t.Heading != Vector3D.Zero)
			{
				double turn = MathHelper.ToDegrees(Math.Acos(MathHelper.Clamp(Vector3D.Dot(heading, t.Heading), -1, 1)));
				t.TurnMax = Math.Max(t.TurnMax, turn);
				if (turn >= HardTurn)
				{
					t.Turns++;
					t.TurnSpeedSum += speed;
					t.TurnSpeedMin = Math.Min(t.TurnSpeedMin, speed);
				}
			}
			t.Heading = heading;
		}
	}
}
