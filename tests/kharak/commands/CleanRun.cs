using System;
using System.Collections.Generic;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;

namespace GVKDerelicts.Tests
{
	/// <summary>
	/// Clean runs only (runbook C26, hub #731). setk's physics can crash a hover into the ground or throw it into the air, and
	/// setk loads no Torch plugins, so PhysicsOptimizations' Grid Defender, which blocks crash damage on the live server,
	/// is not there. A run where the Unit took damage says nothing about the turn fix, so the scenario plays the same
	/// block up to cleanrun begin's tries times: cleanrun end throws a damaged try out (one log line with its damage count)
	/// and the first clean try decides the result. Scenarios have no loop or branch, so every try after the deciding one
	/// still runs its quick lines but its waits (cleanwait), its tracklog and its cleanrun lines do nothing. cleanrun verdict fails
	/// when no try was clean. The checks read the clean.* values, which hold the deciding try's numbers.
	/// </summary>
	public partial class Tracking
	{
		// Blocks of the Unit that may be below full integrity or gone and the run still counts as clean: the owner's
		// rule (2026-12-08) filters out crashes (30 to 146 blocks), not scrapes (1 to 3 blocks)
		const int DamagedAllowed = 5;

		// Tries thrown out: how many blocks were damaged or lost, of how many
		readonly List<string> thrownOut = new List<string>();
		string cleanName = "";
		int cleanTries, cleanTry, cleanBy;
		bool cleanBegun, skipping, decided;
		double holdUntil = -1;
		double patrolHeight, patrolTilt;
		double cPatrolHeight = -1, cPatrolTilt = -1, cTurns = -1, cTurnSpeed = -1, cHeight = -1, cTilt = -1, cStop = -1;

		// How many blocks each grid called cleanName had the first time it was seen (blocks lost later count as damage)
		readonly Dictionary<long, int> cleanSeen = new Dictionary<long, int>();
		int watchTick;

		void CleanWatch()
		{
			if (!cleanBegun || skipping || ++watchTick < 30)
				return;
			watchTick = 0;
			MyAPIGateway.Entities.GetEntities(null, e =>
			{
				var grid = e as IMyCubeGrid;
				if (grid != null && !grid.MarkedForClose && grid.CustomName == cleanName && !cleanSeen.ContainsKey(grid.EntityId))
				{
					var found = new List<IMySlimBlock>();
					grid.GetBlocks(found);
					cleanSeen[grid.EntityId] = found.Count;
				}
				return false;
			});
		}

		void RegisterCleanRun()
		{
			On("cleanrun", "cleanrun begin <tries> <grid name> | try <n> | patrol | end | verdict", "plays a scenario block again when the grid took damage: begin starts, try <n> opens each play (a no-op for the rest once one was clean), patrol notes the patrol numbers, end throws the try out when the grid took damage (logging how many blocks) or keeps its numbers as the clean.* values, verdict fails when no try was clean", words =>
			{
				if (words.Count == 0)
					throw new Exception("usage: cleanrun begin <tries> <grid name> | try <n> | patrol | end | verdict");
				switch (words[0])
				{
					case "begin":
						return CleanBegin(words);
					case "try":
						return CleanTry(words);
					case "patrol":
						return CleanPatrol();
					case "end":
						return CleanEnd();
					case "verdict":
						return CleanVerdict();
				}
				throw new Exception("cleanrun: unknown step " + words[0]);
			});

			// Not named hold: setk has its own hold (a key kept down), which runs instead of a command of that name.
			On("cleanwait", "cleanwait <seconds>", "starts a wait that the value held reports (until world held=yes within=<seconds + 10>); nothing to wait for once a clean run decided the result, so the lines after it run at once", words =>
			{
				double seconds;
				if (words.Count != 1 || !double.TryParse(words[0], out seconds))
					throw new Exception("usage: cleanwait <seconds>");
				holdUntil = skipping ? -1 : Now() + seconds;
				return null;
			});
			Adds<IMySession>("held", "yes when the wait started by cleanwait is over (at once when a clean run decided the result), else no and the seconds left", session =>
				Now() >= holdUntil ? "yes" : string.Format("no, {0:0} s left", holdUntil - Now()));

			Adds<IMySession>("clean.try", "which try was the first clean one, or 0", session => decided ? cleanBy : 0);
			Adds<IMySession>("clean.thrown", "how many tries were thrown out for damage", session => thrownOut.Count);
			Adds<IMySession>("clean.patrol.height.min", "the clean try's lowest metres above the ground on patrol, or -1", session => cPatrolHeight);
			Adds<IMySession>("clean.patrol.tilt.max", "the clean try's most degrees of tilt on patrol, or -1", session => cPatrolTilt);
			Adds<IMySession>("clean.turns", "the clean try's hard-turn samples, or -1", session => cTurns);
			Adds<IMySession>("clean.turnspeed.min", "the clean try's lowest m/s in a hard turn, or -1", session => cTurnSpeed);
			Adds<IMySession>("clean.height.min", "the clean try's lowest metres above the ground, or -1", session => cHeight);
			Adds<IMySession>("clean.tilt.max", "the clean try's most degrees of tilt, or -1", session => cTilt);
			Adds<IMySession>("clean.stop", "the clean try's longest stop in seconds, or -1", session => cStop);
		}

		string CleanBegin(List<string> words)
		{
			int tries;
			if (words.Count < 3 || !int.TryParse(words[1], out tries) || tries < 1)
				throw new Exception("usage: cleanrun begin <tries> <grid name>");
			cleanTries = tries;
			cleanName = string.Join(" ", words.GetRange(2, words.Count - 2));
			cleanTry = cleanBy = 0;
			cleanBegun = true;
			skipping = decided = false;
			holdUntil = -1;
			thrownOut.Clear();
			cleanSeen.Clear();
			patrolHeight = patrolTilt = -1;
			cPatrolHeight = cPatrolTilt = cTurns = cTurnSpeed = cHeight = cTilt = cStop = -1;
			return null;
		}

		string CleanTry(List<string> words)
		{
			int number;
			if (!cleanBegun || words.Count != 2 || !int.TryParse(words[1], out number))
				throw new Exception("usage: cleanrun begin <tries> <grid name>, then cleanrun try <n>");
			if (number > cleanTries)
				throw new Exception("cleanrun try " + number + ": begin allowed " + cleanTries + " tries");
			cleanTry = number;
			skipping = decided;
			return skipping ? "try " + number + " skipped: try " + cleanBy + " was clean" : null;
		}

		Track CleanUnit()
		{
			Track found = null;
			foreach (var t in tracks.Values)
				if (t.Grid.CustomName == cleanName)
					found = t;
			return found;
		}

		string CleanPatrol()
		{
			if (skipping)
				return null;
			var t = CleanUnit();
			if (t != null && t.Samples > 0)
			{
				patrolHeight = Math.Round(t.HeightMin, 1);
				patrolTilt = Math.Round(t.TiltMax, 1);
			}
			return null;
		}

		string CleanEnd()
		{
			if (skipping)
				return null;
			var t = CleanUnit();
			int blocks = 0, total = 0, hurt = 0;
			string list = "", why = "";
			if (t == null || t.Grid.MarkedForClose)
			{
				hurt = int.MaxValue;
				why = cleanName + " is gone";
			}
			else
			{
				string lost;
				Intact(t.Grid, out list, out lost);
				var found = new List<IMySlimBlock>();
				t.Grid.GetBlocks(found);
				blocks = found.Count;
				foreach (var block in found)
					if (block.Integrity < block.MaxIntegrity)
						hurt++;
				int first;
				if (!cleanSeen.TryGetValue(t.Grid.EntityId, out first))
					first = blocks;
				hurt += Math.Max(0, first - blocks);
				total = Math.Max(first, blocks);
				why = hurt + " of " + total + " blocks damaged or lost" + (list == "" ? "" : ": " + list) + (lost == "" ? "" : "; lost " + lost);
			}
			if (hurt > DamagedAllowed)
			{
				thrownOut.Add(hurt == int.MaxValue ? "grid gone" : hurt + " of " + total);
				string line = "C26 try " + cleanTry + " of " + cleanTries + " thrown out, " + cleanName + " took damage: " + why;
				Log(line);
				return line;
			}
			decided = true;
			cleanBy = cleanTry;
			cPatrolHeight = patrolHeight;
			cPatrolTilt = patrolTilt;
			cTurns = t.Turns;
			cTurnSpeed = t.Turns == 0 ? -1 : Math.Round(t.TurnSpeedMin, 1);
			cHeight = Math.Round(t.HeightMin, 1);
			cTilt = Math.Round(t.TiltMax, 1);
			cStop = t.LongestStop;
			Log("C26 try " + cleanTry + " of " + cleanTries + " clean (" + why + "): its numbers decide");
			return null;
		}

		string CleanVerdict()
		{
			if (!cleanBegun)
				throw new Exception("cleanrun verdict without cleanrun begin");
			if (!decided)
			{
				string label = cleanName.Contains("] ") ? cleanName.Substring(cleanName.IndexOf("] ") + 2) : cleanName;
				throw new Exception(label + " crashed in all " + cleanTries + " tries (damaged blocks: " + string.Join(", ", thrownOut) + ")");
			}
			return "try " + cleanBy + " of " + cleanTries + " decides; " + thrownOut.Count + " thrown out";
		}
	}
}
