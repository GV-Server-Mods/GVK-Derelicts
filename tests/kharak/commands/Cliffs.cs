// Engine-only test command: reads and sets MES autopilot state across mod assemblies by reflection (excluded from Test-Live.ps1, never shipped in the mod).
#pragma warning disable MDK01
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using VRage.Game.Components;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRageMath;

namespace GVKDerelicts.Tests
{
	/// <summary>
	/// C27 (b), hub #731: find a steep voxel face on Kharak and lead a Unit across it. cliffscan samples the ground round the
	/// player and lists the steepest faces (45 degrees or more, 30 m high or more) with the GPS of their foot and top.
	/// patrolto puts a Unit's MES waypoint at a point (the first leg only: MES re-picks its own from there). It reaches MES's
	/// autopilot by reflection, which the game's script whitelist forbids, so this file runs in setk's engine only (like
	/// MesTargets.cs); Test-Live.ps1 would have to leave it out of the real game.
	/// Test code only: setk compiles it into its engine copy of the mod and never into the published one.
	/// </summary>
	[MySessionComponentDescriptor(MyUpdateOrder.AfterSimulation)]
	public class Cliffs : SETestKit.ModCommands
	{
		static readonly BindingFlags Open = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

		// The face C27 (b) leads a Unit across: its foot and top, the horizontal way from one to the other, and its length
		Vector3D faceFoot, faceTop, faceAxis, faceMiddle;
		double faceLength, footRadius;
		bool faceSet;

		// What the watched grid did against it
		string watchName = "";
		bool watching;
		double watchStart, nextSample, bandSeconds, stuckRun, longestStuck, climbMax = -1000, crossedAt = -1, lastChangeAt, lastWait;
		int changes, abandons, bandChanges;
		Vector3D lastWaypoint;
		bool inBand, wasInBand;
		double enteredAt = -1, longestInBand, nextProgress;
		string pendingName;
		Vector3D pendingPoint;
		double pendingSince;
		bool patrolSet;
		int blocksAtStart = -1, damageNow, damageAtBand = -1, stuckDamage;
		string patrolWhy = "waiting";
		string abandonTimer = "?";
		double abandonSeconds = -1;
		readonly List<string> events = new List<string>();
		// First change of MES's waypoint after the watch began, first hard turn, and first time the grid left the ground (how fast, how far from the foot)
		string firstChange = "none", firstTurn = "none", firstAir = "never";
		Vector3D lastHeading;
		double lastHeadingSpeed;

		class Face
		{
			public Vector3D Foot, Top, Start;
			public double Rise, Run, Degrees;
			public int Steps, Dx, Dy;
		}

		protected override void Register()
		{
			On("cliffscan", "cliffscan <half width m> <step m> <min height m> <max height m> <min degrees> <max degrees> <approach m> [tolerance m]", "samples the ground in a square round the player and logs faces of that height and slope with level ground (within 20 m of the foot's height) for the approach metres before the foot and 50 m on top, as GPS of the foot and the top and the way to start from", words =>
			{
				double half, step, min, max, low, high, approach, tolerance = 20;
				if ((words.Count != 7 && words.Count != 8) || (words.Count == 8 && !double.TryParse(words[7], out tolerance)) || !double.TryParse(words[0], out half) || !double.TryParse(words[1], out step) || step < 1
					|| !double.TryParse(words[2], out min) || !double.TryParse(words[3], out max) || !double.TryParse(words[4], out low) || !double.TryParse(words[5], out high) || !double.TryParse(words[6], out approach))
					throw new Exception("usage: cliffscan <half width m> <step m> <min height m> <max height m> <min degrees> <max degrees> <approach m>");
				return Scan(half, step, min, max, low, high, approach, tolerance);
			});

			On("cliffprofile", "cliffprofile <x,y,z> <x,y,z> <step m>", "logs the ground height along the line between two points, every step metres, as metres above the first point's ground", words =>
			{
				Vector3D a, b;
				double step;
				if (words.Count != 3 || !Point(words[0], out a) || !Point(words[1], out b) || !double.TryParse(words[2], out step) || step < 1)
					throw new Exception("usage: cliffprofile <x,y,z> <x,y,z> <step m>");
				var planet = MyGamePruningStructure.GetClosestPlanet(a);
				var middle = planet.PositionComp.WorldAABB.Center;
				double length = Vector3D.Distance(a, b), baseHeight = 0;
				var parts = new List<string>();
				var points = new List<string>();
				for (double d = 0; d <= length; d += step)
				{
					var point = Vector3D.Lerp(a, b, d / length);
					point = middle + Vector3D.Normalize(point - middle) * (Vector3D.Distance(a, middle) + 600);
					var found = planet.GetClosestSurfacePointGlobal(ref point);
					double height = Vector3D.Distance(found, middle);
					if (d == 0)
						baseHeight = height;
					parts.Add(string.Format("{0:0}:{1:0}", d, height - baseHeight));
					if (length / step <= 40 || d % (step * 5) == 0)
						points.Add(string.Format("{0:0}={1:0},{2:0},{3:0}", d, found.X, found.Y, found.Z));
				}
				var upHere = Vector3D.Normalize(a - middle);
				string line = "profile: " + string.Join(" ", parts);
				string ground = "ground points: " + string.Join(" ", points) + "; up " + string.Format("{0:0.0000},{1:0.0000},{2:0.0000}", upHere.X, upHere.Y, upHere.Z);
				VRage.Utils.MyLog.Default.WriteLineAndConsole("GVK_Derelicts " + line);
				return line + "\n" + ground;
			});

			On("cliff", "cliff <foot x,y,z> <top x,y,z>", "sets the face cliffwatch measures against: its foot and its top", words =>
			{
				Vector3D foot, top;
				if (words.Count != 2 || !Point(words[0], out foot) || !Point(words[1], out top))
					throw new Exception("usage: cliff <foot x,y,z> <top x,y,z>");
				var planet = MyGamePruningStructure.GetClosestPlanet(foot);
				faceMiddle = planet.PositionComp.WorldAABB.Center;
				// The points are snapped to the ground: they come from cliffscan's samples, a few metres off it
				faceFoot = planet.GetClosestSurfacePointGlobal(ref foot);
				faceTop = planet.GetClosestSurfacePointGlobal(ref top);
				footRadius = Vector3D.Distance(faceFoot, faceMiddle);
				var up = Vector3D.Normalize(faceFoot - faceMiddle);
				var flat = faceTop - faceFoot;
				flat -= Vector3D.Dot(flat, up) * up;
				faceLength = flat.Length();
				faceAxis = flat / faceLength;
				faceSet = true;
				return string.Format("face: {0:0} m across, {1:0} m high", faceLength, Vector3D.Distance(faceTop, faceMiddle) - footRadius);
			});

			On("cliffwatch", "cliffwatch <grid name>", "from now on samples the grid twice a second against the face set by cliff: seconds in the band round it, longest stop in it, highest climb, whether it crossed, and every change of its MES waypoint", words =>
			{
				if (!faceSet)
					throw new Exception("cliffwatch: set the face first (cliff <foot> <top>)");
				watchName = string.Join(" ", words);
				watching = true;
				watchStart = Now();
				nextSample = 0;
				nextProgress = 0;
				blocksAtStart = -1;
				damageNow = stuckDamage = 0;
				damageAtBand = -1;
				bandSeconds = stuckRun = longestStuck = longestInBand = 0;
				climbMax = -1000;
				crossedAt = -1;
				changes = abandons = bandChanges = 0;
				lastWaypoint = Vector3D.Zero;
				lastChangeAt = Now();
				inBand = wasInBand = false;
				enteredAt = -1;
				events.Clear();
				abandonTimer = "?";
				abandonSeconds = -1;
				firstChange = firstTurn = "none";
				firstAir = "never";
				lastHeading = Vector3D.Zero;
				return "watching " + watchName;
			});

			Adds<IMyCubeGrid>("cliff.band", "cliffwatch: seconds the grid spent in the band round the face (40 m before its foot to its top, 60 m either side)", grid => Math.Round(bandSeconds, 1));
			Adds<IMyCubeGrid>("cliff.longest", "cliffwatch: the longest single visit to the band, in seconds", grid => Math.Round(longestInBand, 1));
			Adds<IMyCubeGrid>("cliff.stuck", "cliffwatch: the longest run of seconds in the band below 1 m/s along the ground (sitting against the face)", grid => Math.Round(longestStuck, 1));
			Adds<IMyCubeGrid>("cliff.climb", "cliffwatch: the most metres the grid rose above the foot of the face (negative: it never got that high)", grid => Math.Round(climbMax, 1));
			Adds<IMyCubeGrid>("cliff.crossed", "cliffwatch: yes and the second the grid first got past the top of the face, or no", grid => crossedAt < 0 ? "no" : "yes, at +" + Math.Round(crossedAt) + " s");
			Adds<IMyCubeGrid>("cliff.changes", "cliffwatch: how many times its MES waypoint changed", grid => changes);
			Adds<IMyCubeGrid>("cliff.abandons", "cliffwatch: how many of those came one abandon timer after the last one, with the grid short of the waypoint", grid => abandons);
			Adds<IMyCubeGrid>("cliff.bandchanges", "cliffwatch: waypoint changes that happened while the grid was in the band", grid => bandChanges);
			Adds<IMyCubeGrid>("cliff.firstchange", "cliffwatch: speed and distance to the foot of the face when MES first moved its waypoint after the watch began", grid => firstChange);
			Adds<IMyCubeGrid>("cliff.firstturn", "cliffwatch: speed and distance to the foot of the face when the grid first turned hard (15 degrees a second or more at over 3 m/s)", grid => firstTurn);
			Adds<IMyCubeGrid>("cliff.air", "cliffwatch: when the grid first got more than 8 m above the ground, with its speed and distance to the foot (a wheeled rover thrown into the air)", grid => firstAir);
			Adds<IMyCubeGrid>("cliff.abandontimer", "cliffwatch: the abandon timer of the autopilot profile it runs, in seconds", grid => abandonTimer);

			On("cliffreport", "cliffreport <label>", "writes what cliffwatch saw to the game log as GVK_Derelicts cliff <label>: ..., events first", words =>
			{
				string label = string.Join(" ", words);
				foreach (string line in events)
					Log("cliff " + label + ": " + watchName + ": " + line);
				// The game log cuts a line at about 225 characters, so the report goes out as short lines
				string[] lines =
				{
					string.Format("{0:0.0} s in the band (longest visit {1:0.0} s, longest stop {2:0.0} s with {3} blocks damaged), climb {4:0} m, crossed {5}", bandSeconds, longestInBand, longestStuck, stuckDamage, climbMax, crossedAt < 0 ? "no" : "at +" + Math.Round(crossedAt) + " s"),
					string.Format("{0} waypoint changes ({1} at the abandon timer of {2} s, {3} in the band); blocks damaged or lost: {4} on reaching the band, {5} at the end", changes, abandons, abandonTimer, bandChanges, damageAtBand < 0 ? "never reached it" : damageAtBand.ToString(), damageNow),
					"first waypoint change " + firstChange,
					"first hard turn " + firstTurn,
					"first more than 8 m off the ground " + firstAir
				};
				foreach (string line in lines)
					Log("cliff " + label + ": " + watchName + ": " + line);
				return string.Join("; ", lines);
			});

			On("cliffplace", "cliffplace <grid name> <x,y,z> <metres up> <x,y,z> <m/s>", "puts the grid, with its wheels, on the ground at the first point, that many metres up, facing the second point (about up, so it keeps level) and moving that fast along the ground in that direction", words =>
			{
				Vector3D ground, facing;
				double up, speed;
				if (words.Count < 5 || !Point(words[words.Count - 4], out ground) || !double.TryParse(words[words.Count - 3], out up) || !Point(words[words.Count - 2], out facing) || !double.TryParse(words[words.Count - 1], out speed))
					throw new Exception("usage: cliffplace <grid name> <x,y,z> <metres up> <x,y,z> <m/s>");
				return Place(string.Join(" ", words.GetRange(0, words.Count - 4)), ground, up, facing, speed);
			});

			On("patrolto", "patrolto <grid name> <x,y,z>", "once the grid's MES behavior is patrolling, puts its MES waypoint at that point (its patrol centre and a zero offset), so its first leg crosses whatever lies between; later legs are MES's own, patrolling round the top of the face set by cliff; patrol.set reports when it took", words =>
			{
				if (words.Count < 2)
					throw new Exception("usage: patrolto <grid name> <x,y,z>");
				if (!Point(words[words.Count - 1], out pendingPoint))
					throw new Exception("patrolto: not a point: " + words[words.Count - 1]);
				pendingName = string.Join(" ", words.GetRange(0, words.Count - 1));
				pendingSince = Now();
				patrolSet = false;
				return "waiting for " + pendingName + " to patrol";
			});
			Adds<IMyCubeGrid>("patrol.set", "patrolto: yes once the waypoint was put in place, else no", grid => patrolSet ? "yes" : "no, " + patrolWhy);
		}

		static double Now()
		{
			return MyAPIGateway.Session.ElapsedPlayTime.TotalSeconds;
		}

		static void Log(string text)
		{
			VRage.Utils.MyLog.Default.WriteLineAndConsole("GVK_Derelicts " + text);
		}

		public override void UpdateAfterSimulation()
		{
			if (pendingName != null)
				TryPatrolTo();
			if (!watching || !faceSet)
				return;
			double now = Now();
			if (now < nextSample)
				return;
			nextSample = now + 0.5;
			IMyCubeGrid grid = null;
			MyAPIGateway.Entities.GetEntities(null, e =>
			{
				var g = e as IMyCubeGrid;
				if (g != null && !g.MarkedForClose && g.CustomName.Contains(watchName) && g.Physics != null)
					grid = g;
				return false;
			});
			if (grid == null)
				return;
			double dt = Math.Min(1, now - lastWait);
			lastWait = now;
			var position = grid.GetPosition();
			var up = Vector3D.Normalize(position - faceMiddle);
			var velocity = (Vector3D)grid.Physics.LinearVelocity;
			double speed = (velocity - Vector3D.Dot(velocity, up) * up).Length();
			var relative = position - faceFoot;
			double along = Vector3D.Dot(relative, faceAxis);
			double side = Vector3D.Cross(relative - Vector3D.Dot(relative, up) * up, faceAxis).Length();
			double altitude = Vector3D.Distance(position, faceMiddle) - footRadius;
			var blocks = new List<IMySlimBlock>();
			grid.GetBlocks(blocks);
			if (blocksAtStart < 0)
				blocksAtStart = blocks.Count;
			damageNow = Math.Max(0, blocksAtStart - blocks.Count);
			foreach (var block in blocks)
				if (block.Integrity < block.MaxIntegrity)
					damageNow++;
			inBand = along >= -40 && along <= faceLength && side <= 60;
			if (inBand && damageAtBand < 0)
				damageAtBand = damageNow;
			if (altitude > climbMax)
				climbMax = altitude;
			if (crossedAt < 0 && along > faceLength && side <= 60)
				crossedAt = now - watchStart;
			if (inBand)
			{
				bandSeconds += dt;
				if (!wasInBand)
					enteredAt = now;
				longestInBand = Math.Max(longestInBand, now - enteredAt);
				stuckRun = speed < 1 ? stuckRun + dt : 0;
				if (stuckRun > longestStuck)
				{
					longestStuck = stuckRun;
					stuckDamage = damageNow;
				}
			}
			else
				stuckRun = 0;
			wasInBand = inBand;

			double toFoot = Math.Sqrt(along * along + side * side);
			string where = string.Format("{0:0.0} m/s, {1:0} m from the foot of the face ({2:0} m along, {3:0} m to the side), altitude {4:+0;-0} m", speed, toFoot, along, side, altitude);
			var heading = velocity - Vector3D.Dot(velocity, up) * up;
			if (speed > 3 && lastHeading != Vector3D.Zero && lastHeadingSpeed > 3 && firstTurn == "none")
			{
				double rate = MathHelper.ToDegrees(Math.Acos(MathHelper.Clamp(Vector3D.Dot(Vector3D.Normalize(heading), Vector3D.Normalize(lastHeading)), -1, 1))) / Math.Max(0.1, dt);
				if (rate >= 15)
				{
					firstTurn = string.Format("+{0:0.0} s: {1}, turning {2:0} degrees a second", now - watchStart, where, rate);
					events.Add("first hard turn " + firstTurn);
					Log("cliff " + watchName + ": first hard turn " + firstTurn);
				}
			}
			lastHeading = heading;
			lastHeadingSpeed = speed;
			if (firstAir == "never")
			{
				var ground = position;
				var planet = MyGamePruningStructure.GetClosestPlanet(position);
				if (planet != null)
				{
					var surface = planet.GetClosestSurfacePointGlobal(ref ground);
					if (Vector3D.Distance(position, surface) > 8)
					{
						firstAir = string.Format("+{0:0.0} s: {1}", now - watchStart, where);
						events.Add("first off the ground " + firstAir);
						Log("cliff " + watchName + ": first more than 8 m off the ground " + firstAir);
					}
				}
			}

			if (now >= nextProgress)
			{
				nextProgress = now + 5;
				string note = string.Format("+{0:0} s: {1:0} m along the way to the face (foot 0, top {2:0}), {3:0} m to the side, {4:+0;-0} m up from its foot, {5:0.0} m/s, {7} blocks damaged or lost{6}", now - watchStart, along, faceLength, side, altitude, speed, inBand ? ", in the band" : "", damageNow);
				events.Add(note);
				Log("cliff " + watchName + ": " + note);
			}

			// MES's own waypoint: AutoPilot._calculatedOffsetWaypoint is the one /MES.IGGB shows as the Offset Waypoint
			object auto = Autopilot(grid);
			if (auto == null)
				return;
			if (abandonSeconds < 0)
			{
				var data = Member(auto, "Data");
				abandonSeconds = Convert.ToDouble(Member(data, "WaypointAbandonTimeTrigger"));
				abandonTimer = abandonSeconds.ToString("0");
			}
			var waypoint = (Vector3D)Member(auto, "_calculatedOffsetWaypoint");
			if (waypoint == Vector3D.Zero)
				return;
			if (lastWaypoint == Vector3D.Zero)
			{
				lastWaypoint = waypoint;
				lastChangeAt = now;
				Log("cliff " + watchName + ": +" + Math.Round(now - watchStart) + " s: first waypoint " + Gps("waypoint", waypoint));
				return;
			}
			if (Vector3D.DistanceSquared(waypoint, lastWaypoint) > 25)
			{
				changes++;
				double age = now - lastChangeAt;
				double short_ = Vector3D.Distance(position, lastWaypoint);
				double tolerance = Convert.ToDouble(Member(Member(auto, "Data"), "WaypointTolerance"));
				// The abandon timer starts when MES last picked a waypoint, so a change about that long after the last one, with the grid not there, is the timer
				bool timer = Math.Abs(age - abandonSeconds) <= 2 && short_ > tolerance;
				if (timer)
					abandons++;
				if (inBand)
					bandChanges++;
				string line = string.Format("+{0:0.0} s: waypoint changed after {1:0.0} s ({2}) at {3:0.0} m/s, {4:0} m short of the old one, {5}, altitude {6:+0;-0} m",
					now - watchStart, age, timer ? "the abandon timer of " + abandonSeconds + " s" : short_ <= tolerance ? "an arrival" : "a re-pick before the timer", speed, short_,
					inBand ? "in the band " + Math.Round(along) + " m along" : "outside the band, " + Math.Round(along) + " m along", altitude);
				events.Add(line);
				Log("cliff " + watchName + ": " + line);
				// The first 2 s are MES settling on the waypoint patrolto put there: not a pick of its own
				if (firstChange == "none" && now - watchStart >= 2)
				{
					firstChange = string.Format("+{0:0.0} s: {1}", now - watchStart, where);
					Log("cliff " + watchName + ": first waypoint change " + firstChange);
				}
				lastWaypoint = waypoint;
				lastChangeAt = now;
			}
		}

		object Autopilot(IMyCubeGrid grid)
		{
			foreach (object behavior in Behaviors())
			{
				var remote = Member(behavior, "RemoteControl") as IMyRemoteControl;
				if (remote != null && remote.CubeGrid != null && !remote.Closed && remote.CubeGrid.EntityId == grid.EntityId)
					return Member(behavior, "AutoPilot");
			}
			return null;
		}

		string Scan(double half, double step, double minRise, double maxRise, double minDeg, double maxDeg, double approach, double tolerance)
		{
			var centre = MyAPIGateway.Session.Player.GetPosition();
			var planet = MyGamePruningStructure.GetClosestPlanet(centre);
			var middle = planet.PositionComp.WorldAABB.Center;
			var up = Vector3D.Normalize(centre - middle);
			var east = Vector3D.Normalize(Vector3D.CalculatePerpendicularVector(up));
			var north = Vector3D.Cross(up, east);
			int n = (int)(2 * half / step) + 1;
			var surface = new Vector3D[n, n];
			var height = new double[n, n];
			// Samples are taken from the same height over the planet's middle everywhere, so the closest surface point is the one below
			double radius = Vector3D.Distance(centre, middle) + 400;
			for (int x = 0; x < n; x++)
				for (int y = 0; y < n; y++)
				{
					var flat = centre + east * (x * step - half) + north * (y * step - half);
					var point = middle + Vector3D.Normalize(flat - middle) * radius;
					var found = planet.GetClosestSurfacePointGlobal(ref point);
					surface[x, y] = found;
					height[x, y] = Vector3D.Distance(found, middle);
				}

			int[] dx = { 1, 0, 1, 1, -1, 0, -1, -1 };
			int[] dy = { 0, 1, 1, -1, 0, -1, -1, 1 };
			var faces = new List<Face>();
			int reach = (int)Math.Ceiling(70 / step);
			for (int x = 0; x < n; x++)
				for (int y = 0; y < n; y++)
					for (int d = 0; d < 8; d++)
					{
						Face best = null;
						for (int k = 1; k <= reach; k++)
						{
							int tx = x + dx[d] * k, ty = y + dy[d] * k;
							if (tx < 0 || ty < 0 || tx >= n || ty >= n)
								break;
							double rise = height[tx, ty] - height[x, y];
							double run = Vector3D.Distance(Flatten(surface[tx, ty], middle, height[x, y]), surface[x, y]);
							// The face is the stretch between foot and top: 45 degrees or more over 30 m of height or more
							if (rise >= minRise && rise <= maxRise && rise >= run && (best == null || rise / run > best.Rise / best.Run))
								best = new Face { Foot = surface[x, y], Top = surface[tx, ty], Rise = rise, Run = run, Degrees = MathHelper.ToDegrees(Math.Atan2(rise, run)), Steps = k, Dx = dx[d], Dy = dy[d] };
						}
						// A usable face has level ground to drive up to (within 12 m of the foot's height over the 50 m before it) and a level top (within 15 m over the 50 m beyond)
						if (best != null)
						{
							if (best.Degrees < minDeg || best.Degrees > maxDeg)
								continue;
							int span = (int)Math.Ceiling(50 / step);
							int top = best.Steps;
							bool level = true;
							double unit = (dx[d] != 0 && dy[d] != 0 ? 1.414 : 1) * step;
							for (int k = 1; k <= span && level; k++)
							{
								int px = x + dx[d] * (top + k), py = y + dy[d] * (top + k);
								if (px < 0 || py < 0 || px >= n || py >= n)
									level = false;
								else
									level = Math.Abs(height[px, py] - height[x + dx[d] * top, y + dy[d] * top]) <= 15;
							}
							// Level ground to drive up to: every sample from 150 m to the approach distance before the foot is within 20 m of the foot's height
							int far = (int)Math.Ceiling(approach / unit), near = (int)Math.Ceiling(150 / unit);
							for (int k = 1; k <= far && level; k++)
							{
								int bx = x - dx[d] * k, by = y - dy[d] * k;
								if (bx < 0 || by < 0 || bx >= n || by >= n)
									level = false;
								else if (k >= near || k * unit <= 50)
									level = Math.Abs(height[bx, by] - height[x, y]) <= tolerance && (k * unit > 50 || Math.Abs(height[bx, by] - height[x, y]) <= 12);
							}
							if (level)
							{
								best.Start = surface[x - dx[d] * far, y - dy[d] * far];
								faces.Add(best);
							}
						}
					}

			faces.Sort((a, b) => (b.Rise * b.Degrees).CompareTo(a.Rise * a.Degrees));
			var lines = new List<string>();
			var kept = new List<Face>();
			foreach (var face in faces)
			{
				bool near = false;
				foreach (var other in kept)
					if (Vector3D.DistanceSquared(face.Foot, other.Foot) < 150 * 150)
					{
						near = true;
						break;
					}
				if (near)
					continue;
				kept.Add(face);
				lines.Add(string.Format("cliff {0}: {1:0} m high over {2:0} m run ({3:0} deg); foot {4}; top {5}; start {6}", kept.Count, face.Rise, face.Run, face.Degrees, Gps("foot" + kept.Count, face.Foot), Gps("top" + kept.Count, face.Top), Gps("start" + kept.Count, face.Start)));
				if (kept.Count == 12)
					break;
			}
			foreach (string line in lines)
				VRage.Utils.MyLog.Default.WriteLineAndConsole("GVK_Derelicts " + line);
			return faces.Count + " steep samples; " + lines.Count + " faces:\n" + string.Join("\n", lines);
		}

		/// <summary>The point's horizontal place at another height, to measure a run along the ground and not through the air.</summary>
		static Vector3D Flatten(Vector3D point, Vector3D middle, double radius)
		{
			return middle + Vector3D.Normalize(point - middle) * radius;
		}

		static bool Point(string text, out Vector3D point)
		{
			point = Vector3D.Zero;
			string[] parts = text.Split(',');
			double x, y, z;
			if (parts.Length != 3 || !double.TryParse(parts[0], out x) || !double.TryParse(parts[1], out y) || !double.TryParse(parts[2], out z))
				return false;
			point = new Vector3D(x, y, z);
			return true;
		}

		static string Gps(string name, Vector3D p)
		{
			return string.Format("GPS:{0}:{1:0}:{2:0}:{3:0}:", name, p.X, p.Y, p.Z);
		}

		/// <summary>MES's live behaviors. setk's engine can hold more than one copy of MES's types, so the copy with behaviors in it counts.</summary>
		static List<object> Behaviors()
		{
			var found = new List<object>();
			foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
			{
				Type manager = assembly.GetType("ModularEncountersSystems.Behavior.BehaviorManager", false);
				if (manager == null)
					continue;
				var list = manager.GetField("Behaviors", Open).GetValue(null) as IEnumerable;
				if (list != null)
					foreach (object behavior in list)
						if (behavior != null)
							found.Add(behavior);
			}
			return found;
		}

		string Place(string name, Vector3D groundPoint, double metresUp, Vector3D facing, double speed)
		{
			foreach (object behavior in Behaviors())
			{
				var remote = Member(behavior, "RemoteControl") as IMyRemoteControl;
				if (remote == null || remote.CubeGrid == null || remote.Closed || remote.CubeGrid.MarkedForClose || !remote.CubeGrid.CustomName.Contains(name))
					continue;
				var main = remote.CubeGrid;
				var planet = MyGamePruningStructure.GetClosestPlanet(groundPoint);
				var middle = planet.PositionComp.WorldAABB.Center;
				var up = Vector3D.Normalize(groundPoint - middle);
				Vector3D surface = groundPoint;
				surface = planet.GetClosestSurfacePointGlobal(ref surface);
				// Where the main grid goes, and how far it turns about up to face the point
				var target = surface + up * metresUp;
				var heading = remote.WorldMatrix.Forward;
				heading -= Vector3D.Dot(heading, up) * up;
				var want = facing - surface;
				want -= Vector3D.Dot(want, up) * up;
				double angle = Math.Atan2(Vector3D.Dot(Vector3D.Cross(heading, want), up), Vector3D.Dot(heading, want));
				var turn = MatrixD.CreateFromAxisAngle(up, angle);
				var pivot = main.GetPosition();
				var group = new List<IMyCubeGrid>();
				MyAPIGateway.GridGroups.GetGroup(main, GridLinkTypeEnum.Mechanical, group);
				// Every matrix is worked out before the first grid moves: wheels follow their grid, and would be read twice
				var matrices = new List<MatrixD>();
				foreach (var grid in group)
				{
					var matrix = grid.WorldMatrix;
					var moved = Vector3D.Transform(matrix.Translation - pivot, turn) + target;
					matrix = matrix * turn;
					matrix.Translation = moved;
					matrices.Add(matrix);
				}
				for (int i = 0; i < group.Count; i++)
				{
					group[i].Teleport(matrices[i]);
					if (group[i].Physics != null)
					{
						group[i].Physics.LinearVelocity = (Vector3)(Vector3D.Normalize(want) * speed);
						group[i].Physics.AngularVelocity = Vector3.Zero;
					}
				}
				var names = new List<string>();
				foreach (var grid in group)
					names.Add(grid.CustomName);
				return "placed " + main.CustomName + " with " + (group.Count - 1) + " grids attached (" + string.Join(", ", names) + "), turned " + Math.Round(MathHelper.ToDegrees(angle)) + " degrees at " + Gps("at", target);
			}
			throw new Exception("cliffplace: no live MES behavior on a grid called " + name);
		}

		void TryPatrolTo()
		{
			foreach (object behavior in Behaviors())
			{
				var remote = Member(behavior, "RemoteControl") as IMyRemoteControl;
				if (remote == null || remote.CubeGrid == null || remote.Closed || remote.CubeGrid.MarkedForClose || remote.CubeGrid.Closed || !remote.CubeGrid.CustomName.Contains(pendingName))
					continue;
				// MES's Init pass picks its own first waypoint; after it the behavior is in ApproachWaypoint with a waypoint worked out
				object auto = Member(behavior, "AutoPilot");
				patrolWhy = "its mode is " + Member(behavior, "Mode") + ", its waypoint " + Member(auto, "_calculatedOffsetWaypoint") + ", its target " + TargetName(auto);
				if (Member(behavior, "Mode").ToString() != "ApproachWaypoint" || (Vector3D)Member(auto, "_calculatedOffsetWaypoint") == Vector3D.Zero)
					return;
				var planet = MyGamePruningStructure.GetClosestPlanet(pendingPoint);
				var middle = planet.PositionComp.WorldAABB.Center;
				var up = Vector3D.Normalize(pendingPoint - middle);
				// MES builds its waypoint from the surface under _initialWaypoint plus _offsetDistance along _offsetDirection
				// (AutoPilotSystem.OffsetWaypointGenerator); with a distance of 0 it is that surface point, one altitude up
				Vector3D surfacePoint = pendingPoint;
				surfacePoint = planet.GetClosestSurfacePointGlobal(ref surfacePoint);
				auto.GetType().GetMethod("SetInitialWaypoint", Open).Invoke(auto, new object[] { surfacePoint });
				Set(auto, "_offsetRequiresCalculation", false);
				Set(auto, "_offsetMatrix", MatrixD.CreateWorld(surfacePoint, Vector3D.CalculatePerpendicularVector(up), up));
				Set(auto, "_offsetDirection", Vector3D.Normalize(Vector3D.CalculatePerpendicularVector(up)));
				Set(auto, "_offsetDistance", 0.0);
				// Patrol re-picks once its abandon timer has run since the last pick (Patrol._waypointAbandonTime, set at spawn), so
				// the timer starts again now, or the new waypoint would go at the next tick
				var patrol = Member(behavior, "ActiveBehavior");
				Set(patrol, "_waypointAbandonTime", MyAPIGateway.Session.GameDateTime);
				Set(patrol, "_waypointWaitTime", MyAPIGateway.Session.GameDateTime);
				// From the next arrival (or abandon) it patrols round the top of the face, MES's own random waypoints
				if (faceSet)
					SetMember(Member(behavior, "BehaviorSettings"), "PatrolOverrideLocation", faceTop);
				Log("patrolto " + pendingName + ": waypoint set at " + Gps("waypoint", surfacePoint) + " after " + Math.Round(Now() - pendingSince, 1) + " s");
				pendingName = null;
				patrolSet = true;
				return;
			}
		}

		static string TargetName(object auto)
		{
			var target = Member(Member(auto, "Targeting"), "Target");
			if (target == null)
				return "none";
			var entity = target.GetType().GetMethod("GetEntity", Open).Invoke(target, null) as VRage.ModAPI.IMyEntity;
			return entity == null ? "none" : entity.DisplayName + " at " + entity.GetPosition();
		}

		static object Member(object owner, string name)
		{
			var type = owner.GetType();
			var property = type.GetProperty(name, Open);
			if (property != null)
				return property.GetValue(owner, null);
			var field = type.GetField(name, Open);
			if (field == null)
				throw new Exception("MES has no " + name + " on " + type.FullName + " (MES changed?)");
			return field.GetValue(owner);
		}

		static void SetMember(object owner, string name, object value)
		{
			var property = owner.GetType().GetProperty(name, Open);
			if (property != null && property.CanWrite)
			{
				property.SetValue(owner, value, null);
				return;
			}
			Set(owner, name, value);
		}

		static void Set(object owner, string name, object value)
		{
			var field = owner.GetType().GetField(name, Open);
			if (field == null)
				throw new Exception("MES has no field " + name + " on " + owner.GetType().FullName + " (MES changed?)");
			field.SetValue(owner, value);
		}
	}
}
