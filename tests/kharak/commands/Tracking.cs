using System;
using System.Collections.Generic;
using ProtoBuf;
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
	/// block MES steers by) and the ground below it, and the track.* values sum them up. obstacle and pathwall put a wall
	/// in a Unit's way; from then on every tick counts its contacts with it, box against box, each turned with its grid.
	/// pathwall (C27 (c)) reads the Unit's MES waypoint twice a second: it asks MES for /MES.IGGB through MES's API and
	/// reads the report off MES's own network channel, where MES sends it back for the player's clipboard (the game's
	/// script whitelist refuses the reflection MesTargets.cs uses). Each /MES.IGGB also puts the report on the Windows
	/// clipboard and a notice on screen. waypoints (C27 (a)) reads the same way for a set time and sorts each waypoint change.
	/// Test code only: setk compiles it into its engine copy of the mod and never into the published one.
	/// </summary>
	[MySessionComponentDescriptor(MyUpdateOrder.AfterSimulation)]
	public partial class Tracking : SETestKit.ModCommands
	{
		// A turn counts as hard from this many degrees of heading a second, measured only above 3 m/s
		const double HardTurn = 15;

		// MES: API mod message id, Sync/SyncManager.cs NetworkId, and Sync/SyncContainer.cs SyncMode.ChatCommand
		const long MesApiId = 1521905890;
		const ushort MesNetwork = 42007;
		const int MesChatCommand = 3;

		// C27 (c). A Patrol Unit re-rolls its waypoint once its velocity line meets a grid less than [CollisionTimeTrigger:]
		// seconds out (3 on the LAV, hub #731) and that line runs within 15 deg of its waypoint (MES Behavior/Patrol.cs,
		// AutoPilotSystem.IsWaypointThroughVelocityCollision). Patrol checks once a second and pathwall reads every half
		// second, so a change at the trigger is taken as 0.75 to 4.5 s before the wall.
		const double TriggerSeconds = 3;
		const double LeadMin = 0.75, LeadMax = 4.5;
		// Degrees the Unit's heading must turn in the 3 s after its waypoint changes
		const double TurnAway = 20;
		// GVK-Unit-All-Autopilot-LAV-Passive: WaypointAbandonTimeTrigger and WaypointTolerance
		const double AbandonSeconds = 10, ArrivalMetres = 75;
		// The wall goes down only where the ground is this close to the ground under the Unit, so its velocity line meets it
		const double GroundStep = 4;
		// Times pathwall puts the wall down, counting again after a waypoint change that was not the wall's doing
		const int MaxPlacements = 4;
		// C27 (a): a waypoint change that is neither an arrival nor the abandon timer, below this speed, is a dune re-pick
		const double SlowSpeed = 25;

		readonly Dictionary<long, Track> tracks = new Dictionary<long, Track>();
		readonly Vector3D[] corners = new Vector3D[8];
		IMyCubeGrid obstacle;
		int tick, askTick;

		// pathwall
		Action<string, MatrixD, long, ulong> mesChat;
		bool listening, armed, blind;
		Track pathUnit;
		IMyCubeGrid pathWall;
		double pathMetres, armedAt, placedAt = -1, lastChangeAt = -1, windowAt = -1;
		int placements, readings;
		// waypoints
		bool watching;
		double watchUntil, moving;
		int arrivals, abandons, slowRepicks, fastRepicks;
		string repickList = "";
		string waiting = "no waypoint from MES yet", note = "";
		Vector3D ahead;
		Reading last;
		Reaction reaction;

		class Track
		{
			public IMyCubeGrid Grid;
			public IMyTerminalBlock Remote;
			public int Samples, Turns, Stopped, LongestStop, Contacts;
			public bool Touching;
			public double LastTouch = double.MinValue;
			public double Closest = double.MaxValue;
			public double SpeedSum, SpeedMin = double.MaxValue, SpeedMax, TurnSpeedSum, TurnSpeedMin = double.MaxValue;
			public double HeightMin = double.MaxValue, HeightMax, TiltMax, TurnMax;
			public Vector3D Heading;
		}

		/// <summary>The pathwall Unit every half second: its MES waypoints (from /MES.IGGB) and its own state.</summary>
		class Reading
		{
			public double Time, Speed, TimeToWall = -1, Gap = -1;
			public Vector3D Position, Heading, Current, Offset;
			public int Contacts;
		}

		/// <summary>The first waypoint change with the wall close ahead, and how far the Unit turned after it.</summary>
		class Reaction
		{
			public double At, Lead, Gap, Speed, SinceChange = -1, Turn, TurnBeforeContact, HitAt = -1, HitSpeed, LastSpeed;
			public int Contacts;
			public Vector3D Heading;
		}

		/// <summary>MES's SyncContainer and ChatMessage: the fields read here, with MES's own ProtoMember numbers.</summary>
		[ProtoContract]
		public class MesSync
		{
			[ProtoMember(1)] public int Mode;
			[ProtoMember(2)] public byte[] Data;
		}

		[ProtoContract]
		public class MesChat
		{
			[ProtoMember(6)] public string ClipboardPayload;
		}

		public override void LoadData()
		{
			MyAPIGateway.Utilities.RegisterMessageHandler(MesApiId, OnMesApi);
		}

		protected override void UnloadData()
		{
			MyAPIGateway.Utilities.UnregisterMessageHandler(MesApiId, OnMesApi);
			if (listening)
				MyAPIGateway.Multiplayer.UnregisterSecureMessageHandler(MesNetwork, OnMesNetwork);
		}

		void OnMesApi(object data)
		{
			var api = data as Dictionary<string, Delegate>;
			Delegate chat;
			if (api != null && mesChat == null && api.TryGetValue("ChatCommand", out chat))
				mesChat = chat as Action<string, MatrixD, long, ulong>;
		}

		protected override void Register()
		{
			On("track", "track <grid name start>", "samples every grid whose name starts so (10 blocks or more, with a Remote Control) once a second from now on", words =>
			{
				string start = string.Join(" ", words);
				tracks.Clear();
				obstacle = null;
				ResetPath();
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

			On("obstacle", "obstacle <tracked grid name> <metres> <obstacle grid name>", "puts the obstacle grid on the ground that many metres ahead of the tracked grid, across its heading, and counts the tracked grid's contacts with it from now on", words =>
			{
				Track unit;
				double metres;
				IMyCubeGrid wall;
				Parse(words, "obstacle", out unit, out metres, out wall);
				var position = unit.Remote.GetPosition();
				var up = Up(position);
				var heading = Flat(unit.Grid.Physics.LinearVelocity, up);
				if (heading.LengthSquared() < 1)
					heading = Flat(unit.Remote.WorldMatrix.Forward, up);
				PutDown(wall, position, Vector3D.Normalize(heading), up, metres);
				obstacle = wall;
				foreach (var t in tracks.Values)
					ResetContacts(t);
				return wall.CustomName + " " + metres + " m ahead of " + unit.Grid.CustomName;
			});

			On("pathwall", "pathwall <tracked grid name> <metres> <wall grid name>", "reads the tracked grid's MES waypoint twice a second (/MES.IGGB) and puts the wall across its path to that waypoint, metres ahead, once it heads for a fresh waypoint far enough away; logs every reading (tracklog adds the result)", words =>
			{
				Track unit;
				double metres;
				IMyCubeGrid wall;
				Parse(words, "pathwall", out unit, out metres, out wall);
				Listen();
				ResetPath();
				obstacle = null;
				pathUnit = unit;
				pathWall = wall;
				pathMetres = metres;
				armed = true;
				armedAt = Now();
				return "waiting to put " + wall.CustomName + " " + metres + " m ahead of " + unit.Grid.CustomName + " on its path";
			});

			On("waypoints", "waypoints <tracked grid name> <seconds>", "reads the tracked grid's MES waypoint twice a second (/MES.IGGB) for that many seconds and sorts each change: an arrival, its abandon timer, or a re-pick; logs every change (tracklog adds the result)", words =>
			{
				double seconds;
				if (words.Count < 2 || !double.TryParse(words[words.Count - 1], out seconds))
					throw new Exception("usage: waypoints <tracked grid name> <seconds>");
				string name = string.Join(" ", words.GetRange(0, words.Count - 1));
				Track unit = null;
				foreach (var t in tracks.Values)
					if (t.Grid.CustomName == name)
						unit = t;
				if (unit == null)
					throw new Exception(name + " is not tracked");
				Listen();
				ResetPath();
				obstacle = null;
				pathUnit = unit;
				watching = true;
				armedAt = Now();
				watchUntil = armedAt + seconds;
				return "reading " + name + "'s waypoints for " + seconds + " s";
			});
			Adds<IMyCubeGrid>("track.watched", "waypoints: yes once its time is up, else no and how long is left", grid =>
				!Watched(grid) ? "no, waypoints not run for this grid"
				: Now() >= watchUntil ? "yes" : string.Format("no, {0:0} s left", watchUntil - Now()));
			Adds<IMyCubeGrid>("track.repicks", "waypoints: changes below " + SlowSpeed + " m/s that were neither an arrival nor its " + AbandonSeconds + " s abandon timer (dune re-picks)", grid => Watched(grid) ? slowRepicks : -1);
			Adds<IMyCubeGrid>("track.judged", "waypoints: waypoint changes sorted (all but the first, whose age is unknown)", grid => Watched(grid) ? arrivals + abandons + slowRepicks + fastRepicks : -1);
			Adds<IMyCubeGrid>("track.moving", "waypoints: seconds of readings at 5 m/s or more", grid => Watched(grid) ? Math.Round(moving) : -1);

			Adds<IMyCubeGrid>("track.contacts", "how many times the grid's box met the obstacle's since the obstacle last went down (apart 1 s or more in between)", grid => Of(grid).Contacts);
			Adds<IMyCubeGrid>("track.closest", "metres between the grid's box and the obstacle's box at the closest tick since the obstacle last went down", grid => Math.Round(Of(grid).Closest, 1));
			Adds<IMyCubeGrid>("track.placed", "pathwall: yes once the wall is down on the grid's path, else no and what it waits for", grid => OnPath(grid) && placedAt >= 0 ? "yes" : "no, " + waiting);
			Adds<IMyCubeGrid>("track.done", "pathwall: yes 15 s after the wall last went down", grid =>
			{
				if (!OnPath(grid))
					return "no, pathwall not run for this grid";
				if (placedAt < 0)
					return "no, waiting to put the wall down: " + waiting;
				double since = Now() - placedAt;
				return since >= 15 ? "yes" : string.Format("no, {0:0.0} s since the wall went down", since);
			});
			Adds<IMyCubeGrid>("track.staged", "pathwall: yes when the wall is down and the grid, heading at it, came within " + TriggerSeconds + " s of it (MES's window opened), its waypoint changed with the wall close ahead, or it touched the wall; else no, not staged, and why", grid => OnPath(grid) ? Staged() : "no, pathwall not run for this grid");
			Adds<IMyCubeGrid>("track.reaction", "pathwall: yes when its waypoint changed " + LeadMin + "-" + LeadMax + " s before it would have reached the wall, before touching it, and its heading then turned " + TurnAway + " deg or more (moving 3 m/s or more, within 3 s) before it touched the wall; else why not (partial when MES sent no waypoint)", grid => OnPath(grid) ? Verdict() : "no, pathwall not run for this grid");
			Adds<IMyCubeGrid>("track.lead", "pathwall: seconds before the projected contact that its waypoint changed, or -1", grid => OnPath(grid) && reaction != null ? Math.Round(reaction.Lead, 2) : -1);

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

			// Scenarios print only failures: this puts the numbers where setk sim log reads them
			On("tracklog", "tracklog <label>", "writes each tracked grid's track.summary to the game log as GVK_Derelicts track <label>: <grid>: <summary>, and the pathwall result", words =>
			{
				if (skipping)
					return "skipped: a clean run already decided";
				string label = string.Join(" ", words);
				foreach (var t in tracks.Values)
				{
					Log("track " + label + ": " + t.Grid.CustomName + ": " + Summary(t)
						+ (obstacle == null ? "" : "; contacts " + t.Contacts + ", closest " + Math.Round(t.Closest, 1) + " m"));
					if (!t.Grid.MarkedForClose)
					{
						string list, lost;
						Log("track " + label + ": " + t.Grid.CustomName + ": " + Intact(t.Grid, out list, out lost));
						if (list != "")
							Log("track " + label + ": " + t.Grid.CustomName + ": damaged: " + list);
						if (lost != "")
							Log("track " + label + ": " + t.Grid.CustomName + ": lost since first logged: " + lost);
					}
				}
				// Three lines: setk live log cuts a line at 240 characters
				if (pathUnit != null && watching)
				{
					string head = "track " + label + ": " + pathUnit.Grid.CustomName + ": waypoints";
					Log(head + ": " + WatchSummary());
					if (repickList != "")
						Log(head + " re-picks: " + repickList);
				}
				else if (pathUnit != null)
				{
					string head = "track " + label + ": " + pathUnit.Grid.CustomName + ": pathwall";
					Log(head + ": " + PathSummary());
					Log(head + " turn: " + PathTurn());
					Log(head + " result: " + PathResult());
				}
				return tracks.Count + " logged";
			});

			Adds<IMyCubeGrid>("track.summary", "what track saw: speed along the ground, speed in hard turns, height above ground, tilt", grid =>
			{
				return Summary(Of(grid));
			});
			Adds<IMyCubeGrid>("track.seconds", "how many seconds track sampled the grid", grid => Of(grid).Samples);
			Adds<IMyCubeGrid>("track.wheels", "suspensions on the grid with a wheel on them", grid => Wheels(grid));
			Adds<IMyCubeGrid>("track.turns", "how many samples turned " + HardTurn + " degrees a second or more", grid => Of(grid).Turns);
			Adds<IMyCubeGrid>("track.speed.avg", "average m/s along the ground", grid => Math.Round(Of(grid).SpeedSum / Math.Max(1, Of(grid).Samples), 1));
			Adds<IMyCubeGrid>("track.turnspeed.min", "lowest m/s along the ground in a hard turn, or -1 without one", grid => Of(grid).Turns == 0 ? -1 : Math.Round(Of(grid).TurnSpeedMin, 1));
			Adds<IMyCubeGrid>("track.height.min", "lowest metres from the grid's centre down to the ground", grid => Math.Round(Of(grid).HeightMin, 1));
			Adds<IMyCubeGrid>("track.height.max", "highest metres from the grid's centre down to the ground", grid => Math.Round(Of(grid).HeightMax, 1));
			Adds<IMyCubeGrid>("track.tilt.max", "most degrees between the Remote Control's up and straight up", grid => Math.Round(Of(grid).TiltMax, 1));
			Adds<IMyCubeGrid>("track.stop", "longest run of seconds below 1 m/s along the ground", grid => Of(grid).LongestStop);
			RegisterCleanRun();
		}

		void Parse(List<string> words, string verb, out Track unit, out double metres, out IMyCubeGrid wall)
		{
			int split = -1;
			metres = 0;
			for (int i = 0; i < words.Count && split < 0; i++)
				if (double.TryParse(words[i], out metres))
					split = i;
			if (split < 1)
				throw new Exception("usage: " + verb + " <tracked grid name> <metres> <obstacle grid name>");
			string unitName = string.Join(" ", words.GetRange(0, split)), wallName = string.Join(" ", words.GetRange(split + 1, words.Count - split - 1));
			unit = null;
			foreach (var t in tracks.Values)
				if (t.Grid.CustomName == unitName)
					unit = t;
			if (unit == null)
				throw new Exception(unitName + " is not tracked");
			IMyCubeGrid found = null;
			MyAPIGateway.Entities.GetEntities(null, e =>
			{
				var grid = e as IMyCubeGrid;
				if (grid != null && grid.CustomName == wallName)
					found = grid;
				return false;
			});
			if (found == null)
				throw new Exception("no grid named " + wallName);
			wall = found;
		}

		/// <summary>
		/// Puts the wall on the ground across a path: its forward faces back along the path, so its width (left-right) lies
		/// across it; its near face is metres from <paramref name="from"/>, and its bottom 1 m in the ground so nothing passes
		/// under it on uneven ground.
		/// </summary>
		static void PutDown(IMyCubeGrid wall, Vector3D from, Vector3D ahead, Vector3D up, double metres)
		{
			BoundingBoxD box = wall.LocalAABB;
			var spot = from + ahead * (metres + box.HalfExtents.Z);
			var planet = MyGamePruningStructure.GetClosestPlanet(spot);
			var ground = planet.GetClosestSurfacePointGlobal(ref spot);
			var matrix = MatrixD.CreateWorld(Vector3D.Zero, -ahead, up);
			var anchor = new Vector3D(box.Center.X, box.Min.Y, box.Center.Z);
			matrix.Translation = ground - up - Vector3D.TransformNormal(anchor, matrix);
			wall.Physics.LinearVelocity = Vector3.Zero;
			wall.Teleport(matrix);
		}

		static void ResetContacts(Track t)
		{
			t.Contacts = 0;
			t.Touching = false;
			t.LastTouch = double.MinValue;
			t.Closest = double.MaxValue;
		}

		void ResetPath()
		{
			pathUnit = null;
			pathWall = null;
			armed = blind = false;
			placedAt = lastChangeAt = windowAt = -1;
			placements = readings = 0;
			waiting = "no waypoint from MES yet";
			note = "";
			last = null;
			reaction = null;
			watching = false;
			moving = 0;
			arrivals = abandons = slowRepicks = fastRepicks = 0;
			repickList = "";
		}

		void Listen()
		{
			if (listening)
				return;
			MyAPIGateway.Multiplayer.RegisterSecureMessageHandler(MesNetwork, OnMesNetwork);
			listening = true;
		}

		bool OnPath(IMyCubeGrid grid)
		{
			return pathUnit != null && pathUnit.Grid == grid && !watching;
		}

		bool Watched(IMyCubeGrid grid)
		{
			return pathUnit != null && pathUnit.Grid == grid && watching;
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

		static int Wheels(IMyCubeGrid grid)
		{
			var found = new List<IMySlimBlock>();
			grid.GetBlocks(found, b =>
			{
				var suspension = b.FatBlock as IMyMotorSuspension;
				return suspension != null && suspension.IsAttached;
			});
			return found.Count;
		}

		// Whether the grid is still whole: a grid thrown about or wrecked loses wheels and integrity
		// Block counts by type when Intact first saw each grid, to name what broke off later
		static readonly Dictionary<long, Dictionary<string, int>> firstCounts = new Dictionary<long, Dictionary<string, int>>();

		static string Intact(IMyCubeGrid grid, out string list, out string lost)
		{
			var found = new List<IMySlimBlock>();
			grid.GetBlocks(found);
			int damaged = 0;
			var names = new List<string>();
			var counts = new Dictionary<string, int>();
			foreach (var block in found)
			{
				string type = block.BlockDefinition.Id.SubtypeName;
				if (type == "")
					type = block.BlockDefinition.Id.TypeId.ToString();
				int count;
				counts.TryGetValue(type, out count);
				counts[type] = count + 1;
				if (block.Integrity < block.MaxIntegrity)
				{
					damaged++;
					if (names.Count < 12)
						names.Add(string.Format("{0} {1:0}%", type, 100 * block.Integrity / block.MaxIntegrity));
				}
			}
			list = string.Join(", ", names);
			var gone = new List<string>();
			Dictionary<string, int> first;
			if (!firstCounts.TryGetValue(grid.EntityId, out first))
				firstCounts[grid.EntityId] = counts;
			else
				foreach (var pair in first)
				{
					int now;
					counts.TryGetValue(pair.Key, out now);
					if (now < pair.Value)
						gone.Add(pair.Key + " " + (pair.Value - now));
				}
			lost = string.Join(", ", gone);
			return string.Format("intact: {0} of {1} blocks damaged, {2} wheels on", damaged, found.Count, Wheels(grid));
		}

		Track Of(IMyCubeGrid grid)
		{
			Track t;
			if (!tracks.TryGetValue(grid.EntityId, out t))
				throw new Exception(grid.CustomName + " is not tracked");
			return t;
		}

		static bool Live(Track t)
		{
			return t != null && !t.Grid.MarkedForClose && t.Grid.Physics != null && !t.Remote.MarkedForClose;
		}

		static double Now()
		{
			return MyAPIGateway.Session.ElapsedPlayTime.TotalSeconds;
		}

		static Vector3D Up(Vector3D position)
		{
			var planet = MyGamePruningStructure.GetClosestPlanet(position);
			return planet == null ? Vector3D.Up : Vector3D.Normalize(position - planet.PositionComp.WorldAABB.Center);
		}

		static Vector3D Flat(Vector3D v, Vector3D up)
		{
			return v - Vector3D.Dot(v, up) * up;
		}

		/// <summary>Degrees from one heading to the other about up, plus to the left.</summary>
		static double Yaw(Vector3D from, Vector3D to, Vector3D up)
		{
			return MathHelper.ToDegrees(Math.Atan2(Vector3D.Dot(Vector3D.Cross(from, to), up), Vector3D.Dot(from, to)));
		}

		static void Log(string text)
		{
			VRage.Utils.MyLog.Default.WriteLineAndConsole("GVK_Derelicts " + text);
		}

		public override void UpdateAfterSimulation()
		{
			double now = Now();
			CleanWatch();
			if (obstacle != null && !obstacle.MarkedForClose)
				foreach (var t in tracks.Values)
					if (Live(t))
						Touch(t, now);
			if (Live(pathUnit))
				FollowPath(now);
			if (tracks.Count == 0 || ++tick < 60)
				return;
			tick = 0;
			foreach (var t in tracks.Values)
				if (Live(t))
					Sample(t);
		}

		void Touch(Track t, double now)
		{
			var grid = new MyOrientedBoundingBoxD(t.Grid.LocalAABB, t.Grid.WorldMatrix);
			var wall = new MyOrientedBoundingBoxD(obstacle.LocalAABB, obstacle.WorldMatrix);
			bool touching = grid.Intersects(ref wall);
			t.Closest = Math.Min(t.Closest, touching ? 0 : Gap(t.Grid, obstacle));
			if (touching)
			{
				if (!t.Touching && now - t.LastTouch > 1)
					t.Contacts++;
				t.LastTouch = now;
			}
			t.Touching = touching;
		}

		// Metres between two grids' boxes, from the nearest corner of either to the other's box
		double Gap(IMyEntity a, IMyEntity b)
		{
			return Math.Min(CornerGap(a, b), CornerGap(b, a));
		}

		double CornerGap(IMyEntity from, IMyEntity to)
		{
			BoundingBoxD fromBox = from.LocalAABB, toBox = to.LocalAABB;
			var toLocal = from.WorldMatrix * to.WorldMatrixNormalizedInv;
			fromBox.GetCorners(corners);
			double best = double.MaxValue;
			foreach (var corner in corners)
				best = Math.Min(best, toBox.Distance(Vector3D.Transform(corner, toLocal)));
			return best;
		}

		/// <summary>Seconds until the Remote Control, going on along the ground as now, reaches the wall's footprint, or -1.</summary>
		double TimeToWall(Vector3D position, Vector3D heading, double speed)
		{
			if (obstacle == null || speed < 1)
				return -1;
			var inverse = obstacle.WorldMatrixNormalizedInv;
			BoundingBoxD box = obstacle.LocalAABB;
			// Any height: only the track along the ground matters (the wall's up is the planet's)
			box.Min.Y -= 1000;
			box.Max.Y += 1000;
			var hit = box.Intersects(new RayD(Vector3D.Transform(position, inverse), Vector3D.Normalize(Vector3D.TransformNormal(heading, inverse))));
			return hit.HasValue ? hit.Value / speed : -1;
		}

		Reading Measure(double now)
		{
			var position = pathUnit.Remote.GetPosition();
			var up = Up(position);
			var velocity = Flat(pathUnit.Grid.Physics.LinearVelocity, up);
			double speed = velocity.Length();
			var reading = new Reading { Time = now, Position = position, Speed = speed, Contacts = pathUnit.Contacts };
			reading.Heading = speed < 0.1 ? Vector3D.Zero : velocity / speed;
			if (placedAt >= 0 && obstacle == pathWall)
			{
				reading.TimeToWall = TimeToWall(position, reading.Heading, speed);
				reading.Gap = pathUnit.Touching ? 0 : Gap(pathUnit.Grid, obstacle);
			}
			return reading;
		}

		void FollowPath(double now)
		{
			if (reaction != null && now - reaction.At <= 3)
				Turn(now);
			bool asking = armed || (placedAt >= 0 && now - placedAt <= 20) || (watching && now < watchUntil);
			if (!asking || ++askTick < 30)
				return;
			askTick = 0;
			if (!blind && armed && readings == 0 && now - armedAt > 15)
			{
				blind = true;
				Log("pathwall " + pathUnit.Grid.CustomName + ": no waypoint from MES in 15 s (" + (mesChat == null ? "no MES API" : "no /MES.IGGB reply") + "): the wall goes down along its heading instead, a partial test");
			}
			if (blind)
			{
				Blind(Measure(now));
				return;
			}
			if (mesChat == null)
				return;
			var player = MyAPIGateway.Session.Player;
			if (player == null)
				return;
			// /MES.IGGB reports the first NPC grid whose box crosses the camera line: here from the Unit's centre straight up
			var centre = pathUnit.Grid.WorldAABB.Center;
			var up = Up(centre);
			mesChat("/MES.IGGB", MatrixD.CreateWorld(centre, up, Vector3D.CalculatePerpendicularVector(up)), player.IdentityId, player.SteamUserId);
		}

		void OnMesNetwork(ushort id, byte[] data, ulong sender, bool fromServer)
		{
			if (pathUnit == null || data == null || !Live(pathUnit))
				return;
			string text;
			try
			{
				var sync = MyAPIGateway.Utilities.SerializeFromBinary<MesSync>(data);
				if (sync == null || sync.Mode != MesChatCommand || sync.Data == null)
					return;
				var chat = MyAPIGateway.Utilities.SerializeFromBinary<MesChat>(sync.Data);
				text = chat == null ? null : chat.ClipboardPayload;
			}
			catch (Exception e)
			{
				Log("pathwall: unreadable MES message: " + e.Message);
				return;
			}
			if (text != null && text.Contains("GPS:Current Waypoint:"))
				Read(text);
		}

		void Read(string text)
		{
			Vector3D position, current, offset;
			if (!Gps(text, "Position", out position) || !Gps(text, "Current Waypoint", out current))
				return;
			if (Vector3D.Distance(position, pathUnit.Remote.GetPosition()) > 50)
				return;
			if (!Vector3D.TryParse(LineAfter(text, "Offset Waypoint:"), out offset))
				offset = Vector3D.Zero;
			var reading = Measure(Now());
			reading.Current = current;
			reading.Offset = offset;
			readings++;
			if (watching)
			{
				Watch(reading);
				return;
			}
			bool changed = last != null && Changed(last, reading);
			double since = lastChangeAt < 0 ? -1 : reading.Time - lastChangeAt;
			if (changed)
				lastChangeAt = reading.Time;
			if (armed)
			{
				TryPlace(reading);
				if (placedAt == reading.Time)
				{
					reading.TimeToWall = TimeToWall(reading.Position, reading.Heading, reading.Speed);
					reading.Gap = Gap(pathUnit.Grid, obstacle);
				}
			}
			else if (changed && placedAt >= 0 && reaction == null)
				Judge(last, reading, since);
			Window(reading);
			Write(reading, changed);
			last = reading;
		}

		// track.staged: the first reading after the wall went down that heads at it with TriggerSeconds or less to go
		void Window(Reading r)
		{
			if (windowAt < 0 && placedAt >= 0 && r.Time >= placedAt && r.TimeToWall >= 0 && r.TimeToWall <= TriggerSeconds)
				windowAt = r.Time;
		}

		/// <summary>
		/// waypoints: sorts a waypoint change. Patrol (MES Behavior/Patrol.cs) gives a new waypoint on arriving within
		/// WaypointTolerance of it, when its abandon timer runs out, or when its velocity line meets something within
		/// [CollisionTimeTrigger:] seconds; only the last re-picks on dunes.
		/// </summary>
		void Watch(Reading r)
		{
			if (last != null && r.Speed >= 5)
				moving += Math.Min(1, r.Time - last.Time);
			// Patrol heads for its offset waypoint; it stands still at the current waypoint only while it waits at one
			if (last == null || r.Offset == Vector3D.Zero || last.Offset == Vector3D.Zero || Vector3D.Distance(last.Offset, r.Offset) <= 10)
			{
				last = r;
				return;
			}
			var up = Up(r.Position);
			double since = lastChangeAt < 0 ? -1 : r.Time - lastChangeAt;
			double left = Flat(last.Offset - r.Position, up).Length();
			string kind;
			if (since < 0)
				kind = "first seen, age unknown";
			else if (left <= ArrivalMetres + 5)
			{
				kind = "arrival";
				arrivals++;
			}
			else if (since >= AbandonSeconds - 0.7)
			{
				kind = "abandon timer";
				abandons++;
			}
			else if (last.Speed < SlowSpeed)
			{
				kind = "RE-PICK";
				slowRepicks++;
				repickList += string.Format("{0}{1:0.0} s at {2:0.0} m/s, {3:0} m short", repickList == "" ? "" : "; ", since, last.Speed, left);
			}
			else
			{
				kind = "re-pick at speed";
				fastRepicks++;
			}
			lastChangeAt = r.Time;
			Log(string.Format("waypoints {0}: +{1:0.0} s: changed after {2} s at {3:0.0} m/s, {4:0} m short of the old one: {5}",
				pathUnit.Grid.CustomName, r.Time - armedAt, since < 0 ? "?" : since.ToString("0.0"), last.Speed, left, kind));
			last = r;
		}

		string WatchSummary()
		{
			if (readings == 0)
				return "no waypoint from MES (" + (mesChat == null ? "no MES API" : "no /MES.IGGB reply") + ")";
			return string.Format("{0} readings, {1:0} s moving 5 m/s or more; {2} changes sorted: {3} arrivals, {4} abandon timer, {5} re-picks below {6:0} m/s, {7} at speed",
				readings, moving, arrivals + abandons + slowRepicks + fastRepicks, arrivals, abandons, slowRepicks, SlowSpeed, fastRepicks);
		}

		// MES writes each one as GPS:<name>:x:y:z:#FF82F175:
		static bool Gps(string text, string name, out Vector3D at)
		{
			at = Vector3D.Zero;
			string start = "GPS:" + name + ":";
			int i = text.IndexOf(start, StringComparison.Ordinal);
			if (i < 0)
				return false;
			var parts = text.Substring(i + start.Length).Split(':');
			double x, y, z;
			if (parts.Length < 3 || !double.TryParse(parts[0], out x) || !double.TryParse(parts[1], out y) || !double.TryParse(parts[2], out z))
				return false;
			at = new Vector3D(x, y, z);
			return true;
		}

		static string LineAfter(string text, string label)
		{
			int i = text.IndexOf(label, StringComparison.Ordinal);
			if (i < 0)
				return "";
			i += label.Length;
			int end = text.IndexOf('\n', i);
			return (end < 0 ? text.Substring(i) : text.Substring(i, end - i)).Trim();
		}

		// A new waypoint: the offset waypoint (where Patrol is headed) moved, or without one the line to the current waypoint swung
		static bool Changed(Reading before, Reading after)
		{
			if (before.Offset != Vector3D.Zero && after.Offset != Vector3D.Zero)
				return Vector3D.Distance(before.Offset, after.Offset) > 10;
			var up = Up(after.Position);
			return Math.Abs(Yaw(Flat(before.Current - before.Position, up), Flat(after.Current - after.Position, up), up)) > 20;
		}

		void TryPlace(Reading r)
		{
			var up = Up(r.Position);
			var toWaypoint = Flat(r.Current - r.Position, up);
			double toOffset = r.Offset == Vector3D.Zero ? double.MaxValue : Flat(r.Offset - r.Position, up).Length();
			double off = r.Speed < 1 ? 180 : Math.Abs(Yaw(r.Heading, toWaypoint, up));
			double since = r.Time - lastChangeAt;
			// Seconds until it is TriggerSeconds from the wall, plus 1.5 s for MES to see it: all before its abandon timer
			// re-rolls the waypoint
			double needed = r.Speed < 1 ? double.MaxValue : (pathMetres - TriggerSeconds * r.Speed) / r.Speed + 1.5;
			if (toWaypoint.LengthSquared() < 1)
			{
				waiting = "no current waypoint";
				return;
			}
			if (lastChangeAt < 0)
			{
				waiting = "no waypoint change seen yet, so its abandon timer could re-roll the waypoint any moment";
				return;
			}
			if (r.Speed < 10)
			{
				waiting = string.Format("moving {0:0.0} m/s", r.Speed);
				return;
			}
			if (off > 8)
			{
				waiting = string.Format("heading {0:0} deg off its waypoint", off);
				return;
			}
			if (toOffset < pathMetres + ArrivalMetres + 30)
			{
				waiting = string.Format("its waypoint is {0:0} m away, too close to pass the wall first", toOffset);
				return;
			}
			if (since + needed > AbandonSeconds)
			{
				waiting = string.Format("{0:0.0} s since its waypoint changed: the {1:0} s abandon timer would re-roll it before the wall", since, AbandonSeconds);
				return;
			}
			ahead = Vector3D.Normalize(toWaypoint);
			var planet = MyGamePruningStructure.GetClosestPlanet(r.Position);
			var centre = planet.PositionComp.WorldAABB.Center;
			var spot = r.Position + ahead * pathMetres;
			var here = r.Position;
			double step = Vector3D.Distance(planet.GetClosestSurfacePointGlobal(ref spot), centre) - Vector3D.Distance(planet.GetClosestSurfacePointGlobal(ref here), centre);
			if (Math.Abs(step) > GroundStep)
			{
				waiting = string.Format("the ground where the wall would go is {0:0.0} m off the ground under it", step);
				return;
			}
			Place(r, up, string.Format("waypoint {0:0} m on, {1:0.0} s since it changed, heading {2:0} deg off it, {3:0.0} m/s", toOffset, since, off, r.Speed));
		}

		void Place(Reading r, Vector3D up, string why)
		{
			PutDown(pathWall, r.Position, ahead, up, pathMetres);
			obstacle = pathWall;
			ResetContacts(pathUnit);
			placedAt = r.Time;
			windowAt = -1;
			placements++;
			armed = false;
			reaction = null;
			waiting = "the wall is down";
			Log(string.Format("pathwall {0}: wall down {1:0} m ahead on its path (placement {2}): {3}", pathUnit.Grid.CustomName, pathMetres, placements, why));
		}

		/// <summary>The first waypoint change after the wall went down: the wall's doing, or the wall goes down again.</summary>
		void Judge(Reading before, Reading after, double since)
		{
			string not = null;
			var up = Up(after.Position);
			if (before.Time < placedAt)
				not = "at once";
			else if (before.TimeToWall < 0)
				not = string.Format("while it headed {0:0} deg off the wall, {1:0} m from it", Yaw(ahead, before.Heading, up), before.Gap);
			else if (before.TimeToWall > LeadMax + 0.5)
				not = string.Format("{0:0.0} s before it would have reached the wall", before.TimeToWall);
			else if (since >= AbandonSeconds - 0.7)
				not = string.Format("{0:0.0} s after the one before, when its abandon timer runs out", since);
			else if (before.Offset != Vector3D.Zero && Flat(before.Offset - after.Position, up).Length() <= ArrivalMetres + 5)
				not = "on reaching it";
			if (not != null && after.Contacts == 0 && placements < MaxPlacements)
			{
				note = "its waypoint changed " + not + ", so the wall went down again";
				Log("pathwall " + pathUnit.Grid.CustomName + ": " + note);
				armed = true;
				placedAt = -1;
				waiting = "a fresh waypoint after it changed " + not;
				return;
			}
			if (not != null)
			{
				note = "its waypoint changed " + not;
				return;
			}
			reaction = new Reaction
			{
				At = after.Time,
				Lead = before.TimeToWall - (after.Time - before.Time) / 2,
				Gap = after.Gap,
				Speed = before.Speed,
				SinceChange = since,
				Contacts = after.Contacts,
				Heading = before.Heading,
			};
		}

		// Its turn after the waypoint changed, until it touches the wall: a bounce off the wall or a stop against it is no turn
		void Turn(double now)
		{
			var up = Up(pathUnit.Remote.GetPosition());
			var heading = Flat(pathUnit.Grid.Physics.LinearVelocity, up);
			if (reaction.HitAt < 0 && pathUnit.Contacts > reaction.Contacts)
			{
				reaction.HitAt = now;
				reaction.HitSpeed = reaction.LastSpeed;
			}
			reaction.LastSpeed = heading.Length();
			// Below 3 m/s its heading is noise
			if (heading.LengthSquared() < 9)
				return;
			reaction.Turn = Math.Max(reaction.Turn, Math.Abs(Yaw(reaction.Heading, heading, up)));
			if (reaction.HitAt < 0)
				reaction.TurnBeforeContact = reaction.Turn;
		}

		// Without waypoints (partial): the wall goes down along its heading, and a turn of TurnAway degrees off the wall,
		// before touching it, stands in for the waypoint change
		void Blind(Reading r)
		{
			if (armed)
			{
				if (r.Speed < 10)
				{
					waiting = string.Format("moving {0:0.0} m/s", r.Speed);
					return;
				}
				ahead = r.Heading;
				Place(r, Up(r.Position), string.Format("along its heading (no waypoint), {0:0.0} m/s", r.Speed));
				return;
			}
			if (placedAt >= 0 && reaction == null && last != null && last.Time >= placedAt && r.Contacts == 0
				&& Math.Abs(Yaw(ahead, r.Heading, Up(r.Position))) >= TurnAway && last.TimeToWall >= 0)
				reaction = new Reaction { At = r.Time, Lead = last.TimeToWall, Gap = r.Gap, Speed = last.Speed, Heading = last.Heading };
			Window(r);
			Write(r, false);
			last = r;
		}

		// One log line a reading. Angles are degrees to the left (minus: right) of the line the wall went across, or before
		// that of the Unit's heading.
		void Write(Reading r, bool changed)
		{
			var up = Up(r.Position);
			var toWaypoint = Flat(r.Current - r.Position, up);
			string waypoint = blind ? "no waypoint" : string.Format("waypoint {0:+0;-0;0} deg {1:0} m (offset {2:0} m)",
				Yaw(placements == 0 ? r.Heading : ahead, toWaypoint, up), toWaypoint.Length(),
				r.Offset == Vector3D.Zero ? -1 : Flat(r.Offset - r.Position, up).Length());
			string line;
			if (placedAt < 0)
				line = string.Format("waiting {0:0.0} s: {1:0.0} m/s, {2}{3}; {4}", r.Time - armedAt, r.Speed, waypoint, changed ? " [changed]" : "", waiting);
			else
				line = string.Format("+{0:0.0} s: {1:0.0} m/s, gap {2:0.0} m, wall in {3}, heading {4:+0;-0;0} deg, {5}, contacts {6}{7}",
					r.Time - placedAt, r.Speed, r.Gap, r.TimeToWall < 0 ? "-" : r.TimeToWall.ToString("0.00") + " s",
					Yaw(ahead, r.Heading, up), waypoint, r.Contacts, changed ? " [changed]" : "");
			Log("pathwall " + pathUnit.Grid.CustomName + ": " + line);
		}

		string Staged()
		{
			if (placements == 0)
				return "no, not staged: the wall never went down (" + waiting + ")";
			if (placedAt < 0)
				return "no, not staged: waiting to put the wall down again (" + waiting + ")";
			// A waypoint change with the wall close ahead (reaction) can come a moment before a reading inside the window
			if (windowAt < 0 && pathUnit.Contacts == 0 && reaction == null)
				return string.Format("no, not staged: never headed at the wall with {0:0} s or less to go (closest {1:0.0} m)", TriggerSeconds, pathUnit.Closest);
			return "yes";
		}

		string Verdict()
		{
			if (placedAt < 0)
				return "no, the wall is not down (" + waiting + ")";
			if (blind)
				return reaction == null
					? string.Format("partial: no waypoint from MES; its heading never turned {0:0} deg off the wall before touching it (closest {1:0.0} m, contacts {2})", TurnAway, pathUnit.Closest, pathUnit.Contacts)
					: string.Format("partial: no waypoint from MES; its heading turned {0:0} deg off the wall {1:0.0} s before it would have reached it, {2:0.0} m out at {3:0.0} m/s (closest {4:0.0} m, contacts {5})", TurnAway, reaction.Lead, reaction.Gap, reaction.Speed, pathUnit.Closest, pathUnit.Contacts);
			if (reaction == null)
				return string.Format("no, its waypoint did not change with the wall ahead{0} (closest {1:0.0} m, contacts {2})", note == "" ? "" : "; " + note, pathUnit.Closest, pathUnit.Contacts);
			if (reaction.Contacts > 0)
				return "no, its waypoint changed only after it touched the wall";
			if (reaction.Lead < LeadMin || reaction.Lead > LeadMax)
				return string.Format("no, its waypoint changed {0:0.0} s before it would have reached the wall", reaction.Lead);
			if (Now() - reaction.At < 3)
				return "no, still watching it turn";
			if (reaction.TurnBeforeContact < TurnAway)
				return reaction.HitAt >= 0
					? string.Format("no, it hit the wall at {0:0.0} m/s {1:0.0} s after its waypoint changed, its heading turned only {2:0} deg first", reaction.HitSpeed, reaction.HitAt - reaction.At, reaction.TurnBeforeContact)
					: string.Format("no, its heading turned only {0:0} deg in the 3 s after its waypoint changed", reaction.TurnBeforeContact);
			return "yes";
		}

		string PathSummary()
		{
			string text = string.Format("{0} placement(s) of the wall {1:0} m ahead", placements, pathMetres);
			if (reaction != null)
				return text + string.Format("; {0} {1:0.00} s before the projected contact, {2:0.0} m out at {3:0.0} m/s, {4}",
					blind ? "heading turned off the wall" : "waypoint changed", reaction.Lead, reaction.Gap, reaction.Speed,
					reaction.SinceChange < 0 ? "no earlier change seen" : reaction.SinceChange.ToString("0.0") + " s after its previous change");
			return note == "" ? text : text + "; " + note;
		}

		string PathTurn()
		{
			if (reaction == null)
				return "no reaction";
			return string.Format("heading turned {0:0} deg before touching the wall{1}", reaction.TurnBeforeContact,
				reaction.HitAt < 0 ? ", no touch within 3 s" : string.Format(", hit it at {0:0.0} m/s {1:0.0} s after the change", reaction.HitSpeed, reaction.HitAt - reaction.At));
		}

		string PathResult()
		{
			return string.Format("closest {0:0.0} m, contacts {1}; staged: {2}; reaction: {3}", pathUnit.Closest, pathUnit.Contacts, Staged(), Verdict());
		}

		/// <summary>How far the grid named Target Grid is from the Unit, how many of its blocks are damaged (the Unit's shots land there), and how far the Unit is from the player.</summary>
		static string TargetNote(IMyCubeGrid unit)
		{
			IMyCubeGrid target = null;
			MyAPIGateway.Entities.GetEntities(null, e =>
			{
				var grid = e as IMyCubeGrid;
				if (grid != null && !grid.MarkedForClose && grid.CustomName == "Target Grid")
					target = grid;
				return false;
			});
			if (target == null)
				return "no Target Grid";
			var found = new List<IMySlimBlock>();
			target.GetBlocks(found);
			int damaged = 0;
			foreach (var block in found)
				if (block.Integrity < block.MaxIntegrity)
					damaged++;
			return string.Format("Target Grid {0:0} m away with {1} of {2} blocks damaged", Vector3D.Distance(unit.WorldAABB.Center, target.WorldAABB.Center), damaged, found.Count);
		}

		void Sample(Track t)
		{
			var position = t.Remote.GetPosition();
			var planet = MyGamePruningStructure.GetClosestPlanet(position);
			if (planet == null)
				return;
			var up = Vector3D.Normalize(position - planet.PositionComp.WorldAABB.Center);
			var flat = Flat(t.Grid.Physics.LinearVelocity, up);
			double speed = flat.Length();
			var centre = t.Grid.WorldAABB.Center;
			double height = Vector3D.Distance(centre, planet.GetClosestSurfacePointGlobal(ref centre));
			double tilt = MathHelper.ToDegrees(Math.Acos(MathHelper.Clamp(Vector3D.Dot(t.Remote.WorldMatrix.Up, up), -1, 1)));

			t.Samples++;
			t.SpeedSum += speed;
			t.SpeedMin = Math.Min(t.SpeedMin, speed);
			t.SpeedMax = Math.Max(t.SpeedMax, speed);
			t.HeightMin = Math.Min(t.HeightMin, height);
			t.HeightMax = Math.Max(t.HeightMax, height);
			t.TiltMax = Math.Max(t.TiltMax, tilt);
			int stoppedBefore = t.Stopped;
			t.Stopped = speed < 1 ? t.Stopped + 1 : 0;
			t.LongestStop = Math.Max(t.LongestStop, t.Stopped);
			// What the Unit does while it stands still (the C26 stop check): its pose, its spin, how far the target is, and whether the target is being shot
			if (t.Stopped == 5 || t.Stopped == 10 || (stoppedBefore >= 5 && t.Stopped == 0))
				Log("stop " + t.Grid.CustomName + ": " + (t.Stopped == 0 ? "ended after " + stoppedBefore + " s" : "stopped " + t.Stopped + " s") + ", "
					+ string.Format("height {0:0.0} m, tilt {1:0} deg, vertical {2:0.0} m/s, spin {3:0} deg/s, ", height, tilt, Vector3D.Dot(t.Grid.Physics.LinearVelocity, up), MathHelper.ToDegrees(t.Grid.Physics.AngularVelocity.Length()))
					+ TargetNote(t.Grid));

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
