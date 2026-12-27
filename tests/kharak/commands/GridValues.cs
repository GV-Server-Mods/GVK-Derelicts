using System.Collections.Generic;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using Sandbox.ModAPI.Interfaces;
using VRage.Game.Components;
using VRage.Game.ModAPI;
using VRage.Utils;
using VRageMath;

namespace GVKDerelicts.Tests
{
	/// <summary>
	/// Grid values the Kharak scenarios read: setk's own expect checks every matched block, and these need "at least one", or
	/// facts setk doesn't read (a faction's economy type, whether a grinder may touch a grid).
	/// Test code only: setk compiles it into its engine copy of the mod and never into the published one.
	/// </summary>
	[MySessionComponentDescriptor(MyUpdateOrder.NoUpdate)]
	public class GridValues : SETestKit.ModCommands
	{
		readonly List<IMySlimBlock> blocks = new List<IMySlimBlock>();

		protected override void Register()
		{
			// MES's [GridsAreEditable:] sets it (GeneralManipulations.cs:40). Hand and ship grinders skip a grid that is not
			// editable (MyAngleGrinder.cs:297, MyShipGrinder.cs:252); setk's construct grind does not ask, so it can't stand in.
			Adds<IMyCubeGrid>("editable", "whether grinders may take blocks off the grid", grid => ((MyCubeGrid)grid).Editable);

			Adds<IMyCubeGrid>("loot.blocks", "blocks holding items that are not weapons, power or gas blocks (what loot profiles fill)", grid =>
			{
				int found = 0;
				foreach (var block in Blocks(grid))
				{
					var fat = block.FatBlock;
					if (fat == null || !fat.HasInventory || fat is IMyUserControllableGun || fat is IMyPowerProducer
						|| fat is IMyGasGenerator || fat is IMyGasTank)
						continue;
					for (int i = 0; i < fat.InventoryCount; i++)
						if (fat.GetInventory(i).ItemCount > 0)
						{
							found++;
							break;
						}
				}
				return found;
			});
			Adds<IMyCubeGrid>("loot.flarestock", "flare boxes in the cargo containers that hold nothing else (the guaranteed crate, hub #947)", grid =>
			{
				double boxes = 0;
				foreach (var block in Blocks(grid))
				{
					var crate = block.FatBlock as IMyCargoContainer;
					if (crate == null)
						continue;
					var items = crate.GetInventory().GetItems();
					if (items.Count == 1 && items[0].Content.SubtypeName == "FlareBox")
						boxes += (double)items[0].Amount;
				}
				return boxes;
			});
			Adds<IMyCubeGrid>("loot.noncargo","non-cargo inventory blocks holding items (production, beds, bodies, connectors, cockpits, galleys, freight)", grid =>
			{
				int found = 0;
				foreach (var block in Blocks(grid))
				{
					var fat = block.FatBlock;
					if (fat == null || !fat.HasInventory || fat is IMyCargoContainer || fat is IMyUserControllableGun
						|| fat is IMyPowerProducer || fat is IMyGasGenerator || fat is IMyGasTank)
						continue;
					for (int i = 0; i < fat.InventoryCount; i++)
						if (fat.GetInventory(i).ItemCount > 0)
						{
							found++;
							break;
						}
				}
				return found;
			});
			Adds<IMyCubeGrid>("loot.datapads", "Datapad items placed in lootable blocks on the grid", grid =>
			{
				int found = 0;
				foreach (var block in Blocks(grid))
				{
					var fat = block.FatBlock;
					if (fat == null || !fat.HasInventory || fat is IMyUserControllableGun
						|| fat is IMyPowerProducer || fat is IMyGasGenerator || fat is IMyGasTank)
						continue;
					for (int i = 0; i < fat.InventoryCount; i++)
						foreach (var item in fat.GetInventory(i).GetItems())
							if (item.Content.SubtypeName == "Datapad")
								found++;
				}
				return found;
			});
			Adds<IMyCubeGrid>("loot.datapad.titles", "titles of Datapad items in lootable blocks, joined by ' | ', or none", grid =>
			{
				var titles = new List<string>();
				foreach (var block in Blocks(grid))
				{
					var fat = block.FatBlock;
					if (fat == null || !fat.HasInventory || fat is IMyUserControllableGun
						|| fat is IMyPowerProducer || fat is IMyGasGenerator || fat is IMyGasTank)
						continue;
					for (int i = 0; i < fat.InventoryCount; i++)
						foreach (var item in fat.GetInventory(i).GetItems())
						{
							var pad = item.Content as Sandbox.Common.ObjectBuilders.Definitions.MyObjectBuilder_Datapad;
							if (pad != null)
								titles.Add((pad.Name ?? "").Trim());
						}
				}
				return titles.Count == 0 ? "none" : string.Join(" | ", titles);
			});

			Adds<IMyCubeGrid>("owner.type", "the economy type (Builder, Miner, Trader...) of the faction that owns most of the grid", grid =>
			{
				if (grid.BigOwners.Count == 0)
					return "nobody";
				var faction = MyAPIGateway.Session.Factions.TryGetPlayerFaction(grid.BigOwners[0]);
				if (faction == null)
					return "none";
				foreach (var saved in MyAPIGateway.Session.Factions.GetObjectBuilder().Factions)
					if (saved.Tag == faction.Tag)
						return saved.FactionType.ToString();
				return "none";
			});

			// WeaponCore's Weapon Range slider runs up to the weapon's own maximum: the smaller of the hardpoint's MaxTargetDistance
			// and the active ammo's MaxTrajectory, the largest over the block's weapons (WeaponCore WeaponUi.GetMaxRange and
			// WeaponState.GetMaxWeaponRange). MES's [SetWeaponsToMaxRange:true] and RandomizedWeaponsUseFullRange should set it there.
			Adds<IMyCubeGrid>("ranges", "every WeaponCore weapon's Weapon Range and its maximum, as name=range/max", grid =>
			{
				var list = new List<string>();
				foreach (var weapon in Weapons(grid))
					list.Add(weapon.CustomName + "=" + Range(weapon, false).ToString("0") + "/" + Range(weapon, true).ToString("0"));
				return list.Count == 0 ? "none" : string.Join(", ", list);
			});
			Adds<IMyCubeGrid>("ranges.short", "the WeaponCore weapons whose Weapon Range is not their maximum, or whose maximum is 0, as name=range/max", grid =>
			{
				var list = new List<string>();
				foreach (var weapon in Weapons(grid))
				{
					float range = Range(weapon, false), max = Range(weapon, true);
					if (max <= 0 || System.Math.Abs(range - max) > 1)
						list.Add(weapon.CustomName + "=" + range.ToString("0") + "/" + max.ToString("0"));
				}
				return list.Count == 0 ? "none" : string.Join(", ", list);
			});
			Adds<IMyCubeGrid>("weapons", "how many blocks have a WeaponCore Weapon Range", grid => Weapons(grid).Count);
			Adds<IMyCubeGrid>("weapons.functional", "how many WeaponCore weapons are built past their critical component", grid =>
			{
				int found = 0;
				foreach (var weapon in Weapons(grid))
					if (weapon.IsFunctional)
						found++;
				return found;
			});
			Adds<IMyCubeGrid>("blocks.damaged", "how many of the grid's blocks are below full integrity", grid =>
			{
				int found = 0;
				foreach (var block in Blocks(grid))
					if (block.Integrity < block.MaxIntegrity)
						found++;
				return found;
			});
			Adds<IMyCubeGrid>("blocks.cores", "how many NPC core beacons are on the grid", grid =>
			{
				int found = 0;
				foreach (var block in Blocks(grid))
				{
					var fat = block.FatBlock;
					if (fat == null)
						continue;
					string sub = fat.BlockDefinition.SubtypeName;
					if (sub == "LargeBlockBeacon_NPC" || sub == "SmallBlockBeacon_NPC"
						|| sub == "LargeBlockBeacon_NPCNoConceal" || sub == "SmallBlockBeacon_NPCNoConceal"
						|| sub == "DisposableNpcBeaconLarge" || sub == "DisposableNpcBeaconSmall")
						found++;
				}
				return found;
			});
			// A few armor blocks and one functional block, each to half its integrity, as a player's grinder or guns leave them
			// (A7: what Restore Base repairs). Remote Controls and weapons are left alone, so the behavior and defenses carry on.
			On("ownby", "ownby <faction tag> <grid name>", "gives every block of the grid to the faction's founder", words =>
			{
				var faction = MyAPIGateway.Session.Factions.TryGetFactionByTag(words[0]);
				if (faction == null)
					throw new System.Exception("no faction " + words[0]);
				string name = string.Join(" ", words.GetRange(1, words.Count - 1));
				IMyCubeGrid grid = null;
				MyAPIGateway.Entities.GetEntities(null, e =>
				{
					var found = e as IMyCubeGrid;
					if (found != null && found.CustomName == name)
						grid = found;
					return false;
				});
				if (grid == null)
					throw new System.Exception("no grid named " + name);
				grid.ChangeGridOwnership(faction.FounderId, VRage.Game.MyOwnershipShareModeEnum.None);
				return name + " owned by " + faction.Tag;
			});

			On("killremote", "killremote <grid name>", "destroys the grid's Remote Control (the block MES runs the grid from)", words =>
			{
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
					throw new System.Exception("no grid named " + name);
				foreach (var block in Blocks(grid))
					if (block.FatBlock is IMyRemoteControl)
					{
						block.DoDamage(block.MaxIntegrity * 10, MyStringHash.GetOrCompute("Bullet"), true);
						return ((IMyRemoteControl)block.FatBlock).CustomName + " destroyed";
					}
				throw new System.Exception(name + " has no Remote Control");
			});

			On("damageblocks", "damageblocks <grid name>", "damages 3 armor blocks and 1 functional block on the grid to half integrity", words =>
			{
				var grid = GridNamed(string.Join(" ", words));
				var weapons = Weapons(grid);
				int armor = 0, functional = 0;
				foreach (var block in new List<IMySlimBlock>(Blocks(grid)))
				{
					var fat = block.FatBlock;
					bool isArmor = fat == null;
					if (isArmor ? armor >= 3 : functional >= 1 || fat is IMyRemoteControl || fat is IMyUserControllableGun
						|| weapons.Contains(fat as IMyTerminalBlock))
						continue;
					block.DoDamage(block.Integrity - block.MaxIntegrity * 0.5f, VRage.Utils.MyStringHash.GetOrCompute("Grind"), true);
					block.ApplyAccumulatedDamage();
					if (isArmor)
						armor++;
					else
						functional++;
				}
				return armor + " armor and " + functional + " functional blocks damaged";
			});

			// Game seconds, not wall time: the engine runs faster than the game, so this is what a wait costs in a live run
			Adds<IMySession>("played", "seconds of game time since the world loaded", session => System.Math.Round(MyAPIGateway.Session.ElapsedPlayTime.TotalSeconds));
			Adds<IMySession>("grids.all", "every grid's name, sorted, or none", session =>
			{
				var names = new List<string>();
				MyAPIGateway.Entities.GetEntities(null, e =>
				{
					var grid = e as IMyCubeGrid;
					if (grid != null)
						names.Add(grid.CustomName);
					return false;
				});
				names.Sort();
				return names.Count == 0 ? "none" : string.Join(", ", names);
			});
			Adds<IMySession>("grids.count", "number of main grids (10+ blocks) currently in the world", session =>
			{
				int count = 0;
				MyAPIGateway.Entities.GetEntities(null, e =>
				{
					var grid = e as IMyCubeGrid;
					if (grid != null && Blocks(grid).Count >= 10)
						count++;
					return false;
				});
				return count;
			});
			On("gridcount", "gridcount <n> <exact grid name>", "fails unless exactly n grids have that exact CustomName", words =>
			{
				int expected = int.Parse(words[0]);
				string name = string.Join(" ", words.GetRange(1, words.Count - 1));
				int found = 0;
				MyAPIGateway.Entities.GetEntities(null, e =>
				{
					var grid = e as IMyCubeGrid;
					if (grid != null && grid.CustomName == name)
						found++;
					return false;
				});
				if (found != expected)
					throw new System.Exception(found + " grids named " + name + ", expected " + expected);
				return found + " grids named " + name;
			});
			Adds<IMySession>("npc.units", "how many grids named NUN [ (GVK Units) have 10 or more blocks", session => Units().Count);
			Adds<IMySession>("npc.subgrids", "how many grids the NUN [ Units hold by rotor, piston or wheel", session =>
			{
				int subgrids = 0;
				foreach (var grid in Units())
					subgrids += MyAPIGateway.GridGroups.GetGroup(grid, GridLinkTypeEnum.Mechanical).Count - 1;
				return subgrids;
			});
			// F3 (hub #728): a grid split runs MES's GridSystem.GridSplit, which refreshes the behavior's ConnectedGrids on the game
			// thread while MES's background pass may be refreshing it too. Splitting the outermost armor block off each grid is the
			// smallest split there is; it leaves the grid, its subgrids and its Remote Control in one piece.
			On("splitnpcs", "splitnpcs <grid name start>", "splits the outermost armor block off every grid whose name starts with that", words =>
			{
				string start = string.Join(" ", words);
				var grids = new List<IMyCubeGrid>();
				MyAPIGateway.Entities.GetEntities(null, e =>
				{
					var grid = e as IMyCubeGrid;
					if (grid != null && grid.CustomName != null && grid.CustomName.StartsWith(start) && !grid.MarkedForClose)
						grids.Add(grid);
					return false;
				});
				int split = 0;
				foreach (var grid in grids)
				{
					IMySlimBlock outer = null;
					double far = -1;
					var centre = grid.WorldAABB.Center;
					// Pieces split off earlier may carry the name: leave them
					if (Blocks(grid).Count < 10)
						continue;
					foreach (var block in Blocks(grid))
					{
						if (block.FatBlock != null)
							continue;
						double distance = Vector3D.DistanceSquared(grid.GridIntegerToWorld(block.Position), centre);
						if (distance > far)
						{
							far = distance;
							outer = block;
						}
					}
					if (outer != null && grid.Split(new List<IMySlimBlock> { outer }, true) != null)
						split++;
				}
				return split + " of " + grids.Count + " grids split";
			});

			// MES's weapon randomizer swaps the block and its name goes, so a scenario names the weapons to reach them.
			On("nameweapons", "nameweapons <grid name> as <name>", "names every WeaponCore weapon on the grid", words =>
			{
				string[] parts = string.Join(" ", words).Split(new[] { " as " }, System.StringSplitOptions.None);
				var grid = GridNamed(parts[0]);
				var list = Weapons(grid);
				foreach (var weapon in list)
					weapon.CustomName = parts[1];
				return list.Count + " named";
			});
			// The randomizer picks the weapon, each with its own integrity and the grid's damage modifier on top, so this damages in
			// small steps down to a tenth of its integrity: below every weapon's critical component, still a block to weld.
			On("breakweapons", "breakweapons <grid name>", "damages each WeaponCore weapon on the grid to a tenth of its integrity", words =>
			{
				var grid = GridNamed(string.Join(" ", words));
				int broken = 0;
				foreach (var weapon in Weapons(grid))
				{
					var slim = weapon.SlimBlock;
					// DoDamage only accumulates; ApplyAccumulatedDamage takes it off the integrity now
					for (int i = 0; i < 2000 && slim.Integrity > slim.MaxIntegrity * 0.1f; i++)
					{
						slim.DoDamage(slim.MaxIntegrity * 0.01f, VRage.Utils.MyStringHash.GetOrCompute("Bullet"), true);
						slim.ApplyAccumulatedDamage();
					}
					if (slim.IsDestroyed || slim.Integrity > slim.MaxIntegrity * 0.1f)
						throw new System.Exception(weapon.CustomName + (slim.IsDestroyed ? " was destroyed" : " kept its integrity"));
					broken++;
				}
				return broken + " broken";
			});

			// The Freighter's cache spawner (GVK-Freighter-SOBAN-Spawner-CargoCache) drops one of two groups 50-100 m out:
			// two Cargo Caches or one Ammo Cache. The Freighter flies on and then goes once its Remote Control dies, so dropsite
			// watches the grid and keeps where its Remote Control was when it was destroyed; these world values count the caches
			// within 300 m of that drop site.
			On("dropsite", "dropsite <grid name>", "remembers where the grid's Remote Control is destroyed, for the caches values", words =>
			{
				string name = string.Join(" ", words);
				IMyCubeGrid found = null;
				MyAPIGateway.Entities.GetEntities(null, e =>
				{
					var grid = e as IMyCubeGrid;
					if (grid != null && grid.CustomName == name)
						found = grid;
					return false;
				});
				if (found == null)
					throw new System.Exception("no grid named " + name);
				site = found.WorldAABB.Center;
				if (watched != null)
					watched.OnBlockRemoved -= RemoteGone;
				watched = found;
				found.OnBlockRemoved += RemoteGone;
				return "watching " + name;
			});
			Adds<IMySession>("caches", "the Cargo and Ammo Caches within 300 m of the drop site, as <n> Cargo <n> Ammo", session =>
			{
				int cargo, ammo;
				Count(out cargo, out ammo);
				return cargo + " Cargo " + ammo + " Ammo";
			});
			Adds<IMySession>("caches.listed", "whether the caches within 300 m of the drop site are one of the two drops the spawner lists", session =>
			{
				int cargo, ammo;
				Count(out cargo, out ammo);
				return (cargo == 2 && ammo == 0) || (cargo == 0 && ammo == 1);
			});
			Adds<IMySession>("caches.owner", "the faction tags that own the caches within 300 m of the drop site", session =>
			{
				var tags = new List<string>();
				foreach (var cache in Caches())
				{
					var faction = cache.BigOwners.Count == 0 ? null : MyAPIGateway.Session.Factions.TryGetPlayerFaction(cache.BigOwners[0]);
					string tag = faction == null ? "nobody" : faction.Tag;
					if (!tags.Contains(tag))
						tags.Add(tag);
				}
				return tags.Count == 0 ? "none" : string.Join(",", tags);
			});
			Adds<IMySession>("caches.distance", "how far out the farthest cache is from the drop site, in metres along the ground", session =>
			{
				float strength;
				Vector3D up = -MyAPIGateway.Physics.CalculateNaturalGravityAt(site, out strength);
				if (up.LengthSquared() > 0)
					up.Normalize();
				double far = 0;
				foreach (var cache in Caches())
				{
					var offset = cache.WorldAABB.Center - site;
					far = System.Math.Max(far, (offset - up * offset.Dot(up)).Length());
				}
				return far;
			});

			// /MES.Debug.ChangeCounter adds to a counter (LoggerTools.ChangeCounter) and the world keeps it, so set it outright.
			On("counter", "counter <name> <value>", "sets an MES sandbox counter", words =>
			{
				MyAPIGateway.Utilities.SetVariable(words[0], int.Parse(words[1]));
				return words[0] + "=" + words[1];
			});
			On("expectcounter", "expectcounter <name> <value>", "fails unless the MES sandbox counter equals value (0 when unset)", words =>
			{
				int expected = int.Parse(words[1]);
				int actual;
				if (!MyAPIGateway.Utilities.GetVariable(words[0], out actual))
					actual = 0;
				if (actual != expected)
					throw new System.Exception(words[0] + " is " + actual + ", expected " + expected);
				return words[0] + "=" + actual;
			});

			// setk's world chat value lists each line once; these count them. The counts come from setk's engine, as its own chat
			// value gets them (SETestKitBridge Modding.Shown: mod message 5354446977), and chatmark sets the zero.
			On("chatmark", "chatmark", "counts chat lines from now on (chatcount)", words =>
			{
				chatBase = ChatLines();
				return "marked";
			});
			On("chatcount", "chatcount <n> <text>", "fails unless exactly n chat lines since chatmark hold the text", words =>
			{
				int wanted = int.Parse(words[0]);
				string text = string.Join(" ", words.GetRange(1, words.Count - 1));
				int found = 0;
				foreach (var pair in ChatLines())
				{
					int before;
					chatBase.TryGetValue(pair.Key, out before);
					if (pair.Key.Contains(text))
						found += pair.Value - before;
				}
				if (found != wanted)
					throw new System.Exception(found + " lines hold " + text);
				return found + " lines";
			});

			// A player's press runs MyButtonPanel.ActivateButton, which raises ButtonPressedTerminalName before the toolbar slot;
			// MES's ButtonPress triggers listen only to that (Watchers/EventWatcher.cs). setk's toolbar trigger runs the slot alone.
			On("pressbutton", "pressbutton <index> <grid name>", "presses button <index> (from 0) of the grid's NPC Button as the player", words =>
			{
				int index = int.Parse(words[0]);
				var grid = GridNamed(string.Join(" ", words.GetRange(1, words.Count - 1)));
				var list = new List<SpaceEngineers.Game.ModAPI.IMyButtonPanel>();
				MyAPIGateway.TerminalActionsHelper.GetTerminalSystemForGrid(grid).GetBlocksOfType(list, panel => panel.CustomName == "NPC Button");
				if (list.Count == 0)
					throw new System.Exception("no NPC Button on " + grid.CustomName);
				var pressed = Sandbox.Game.MyVisualScriptLogicProvider.ButtonPressedTerminalName;
				if (pressed == null)
					throw new System.Exception("nothing listens to button presses");
				pressed(list[0].CustomName, index, MyAPIGateway.Session.Player.IdentityId, list[0].EntityId);
				return "pressed " + index;
			});

			// setk places relative to a grid's own axes, and an installation can stand at any heading: this measures along the ground.
			On("bring", "bring <grid name> to <metres> from <grid name>", "moves the first grid onto the ground that far from the second, on the side it is on now", words =>
			{
				string[] parts = string.Join(" ", words).Split(new[] { " to ", " from " }, System.StringSplitOptions.None);
				if (parts.Length != 3)
					throw new System.Exception("usage: bring <grid name> to <metres> from <grid name>");
				var moved = GridNamed(parts[0]);
				var anchor = GridNamed(parts[2]).WorldAABB.Center;
				var planet = MyGamePruningStructure.GetClosestPlanet(anchor);
				if (planet == null)
					throw new System.Exception("no planet");
				var up = Vector3D.Normalize(anchor - planet.PositionComp.GetPosition());
				var away = moved.WorldAABB.Center - anchor;
				away -= up * away.Dot(up);
				var spot = planet.GetClosestSurfacePointGlobal(anchor + Vector3D.Normalize(away) * double.Parse(parts[1]));
				var matrix = moved.WorldMatrix;
				matrix.Translation = spot + Vector3D.Normalize(spot - planet.PositionComp.GetPosition()) * 3;
				moved.Teleport(matrix);
				return "moved";
			});

			// bring keeps the side the grid is on; jump puts it on a chosen bearing, for a target that goes round a Unit (runbook C26).
			// setk's own move ... ground puts a grid on the ground under the player, not under the grid, so it cannot do this.
			On("jump", "jump <grid name> to <metres> from <grid name> at <degrees>", "moves the first grid onto the ground that many metres from the second, on that bearing about up (0 = the way the second grid faces, 90 = its right); fails when it lands within 100 m of it", words =>
			{
				string[] parts = string.Join(" ", words).Split(new[] { " to ", " from ", " at " }, System.StringSplitOptions.None);
				if (parts.Length != 4)
					throw new System.Exception("usage: jump <grid name> to <metres> from <grid name> at <degrees>");
				var moved = GridNamed(parts[0]);
				var around = GridNamed(parts[2]);
				var anchor = around.WorldAABB.Center;
				var planet = MyGamePruningStructure.GetClosestPlanet(anchor);
				if (planet == null)
					throw new System.Exception("no planet");
				var up = Vector3D.Normalize(anchor - planet.PositionComp.GetPosition());
				var heading = around.WorldMatrix.Forward;
				heading -= up * heading.Dot(up);
				var turn = MatrixD.CreateFromAxisAngle(up, MathHelper.ToRadians(double.Parse(parts[3])));
				var way = Vector3D.Normalize(Vector3D.TransformNormal(Vector3D.Normalize(heading), turn));
				var spot = planet.GetClosestSurfacePointGlobal(anchor + way * double.Parse(parts[1]));
				var matrix = moved.WorldMatrix;
				matrix.Translation = spot + Vector3D.Normalize(spot - planet.PositionComp.GetPosition()) * 3;
				moved.Teleport(matrix);
				double apart = Vector3D.Distance(moved.WorldAABB.Center, anchor);
				if (apart < 100)
					throw new System.Exception(moved.CustomName + " landed " + System.Math.Round(apart) + " m from " + around.CustomName);
				return "moved " + System.Math.Round(apart) + " m";
			});

			On("removeall", "removeall <text>", "removes every grid whose name holds the text (setk's remove takes one grid)", words =>
			{
				string text = string.Join(" ", words);
				var all = new List<IMyCubeGrid>();
				MyAPIGateway.Entities.GetEntities(null, e =>
				{
					var grid = e as IMyCubeGrid;
					if (grid != null && grid.CustomName.Contains(text))
						all.Add(grid);
					return false;
				});
				foreach (var grid in all)
					grid.Close();
				return all.Count + " removed";
			});

			On("rename", "rename <text> as <name>", "renames the one grid whose name holds the text (MES picks one of several prefabs)", words =>
			{
				string[] parts = string.Join(" ", words).Split(new[] { " as " }, System.StringSplitOptions.None);
				if (parts.Length != 2)
					throw new System.Exception("usage: rename <text> as <name>");
				var found = new List<IMyCubeGrid>();
				MyAPIGateway.Entities.GetEntities(null, e =>
				{
					var grid = e as IMyCubeGrid;
					if (grid != null && grid.CustomName.Contains(parts[0]))
						found.Add(grid);
					return false;
				});
				if (found.Count != 1)
					throw new System.Exception(found.Count + " grids hold " + parts[0]);
				found[0].CustomName = parts[1];
				return "renamed";
			});

			On("number", "number <grid name>", "renames the grids with that exact name to <name> 1, <name> 2... so each can be named (MES spawns several of one prefab)", words =>
			{
				string name = string.Join(" ", words);
				var found = new List<IMyCubeGrid>();
				MyAPIGateway.Entities.GetEntities(null, e =>
				{
					var grid = e as IMyCubeGrid;
					if (grid != null && grid.CustomName == name)
						found.Add(grid);
					return false;
				});
				if (found.Count == 0)
					throw new System.Exception("no grid named " + name);
				found.Sort((a, b) => a.EntityId.CompareTo(b.EntityId));
				for (int i = 0; i < found.Count; i++)
					found[i].CustomName = name + " " + (i + 1);
				return found.Count + " renamed";
			});
		}

		Vector3D site;
		IMyCubeGrid watched;
		Dictionary<string, int> chatBase = new Dictionary<string, int>();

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
				throw new System.Exception("no grid named " + name);
			return found;
		}

		static Dictionary<string, int> ChatLines()
		{
			var counts = new Dictionary<string, int>();
			MyAPIGateway.Utilities.SendModMessage(5354446977, new KeyValuePair<string, Dictionary<string, int>>("chat", counts));
			if (!counts.Remove("*"))
				throw new System.Exception("only setk sim counts chat lines");
			return counts;
		}

		void RemoteGone(IMySlimBlock block)
		{
			if (block.FatBlock is IMyRemoteControl)
				site = block.CubeGrid.GridIntegerToWorld(block.Position);
		}

		protected override void UnloadData()
		{
			if (watched != null)
				watched.OnBlockRemoved -= RemoteGone;
			base.UnloadData();
		}

		List<IMyCubeGrid> Caches()
		{
			var found = new List<IMyCubeGrid>();
			MyAPIGateway.Entities.GetEntities(null, e =>
			{
				var grid = e as IMyCubeGrid;
				if (grid != null && (grid.CustomName.Contains("Cargo Cache") || grid.CustomName.Contains("Ammo Cache"))
					&& Vector3D.DistanceSquared(grid.WorldAABB.Center, site) < 300 * 300)
					found.Add(grid);
				return false;
			});
			return found;
		}

		void Count(out int cargo, out int ammo)
		{
			cargo = ammo = 0;
			foreach (var cache in Caches())
				if (cache.CustomName.Contains("Cargo Cache"))
					cargo++;
				else
					ammo++;
		}

		List<IMyTerminalBlock> Weapons(IMyCubeGrid grid)
		{
			var list = new List<IMyTerminalBlock>();
			foreach (var block in Blocks(grid))
			{
				var terminal = block.FatBlock as IMyTerminalBlock;
				if (terminal != null && terminal.GetProperty("Weapon Range") != null)
					list.Add(terminal);
			}
			return list;
		}

		static float Range(IMyTerminalBlock weapon, bool max)
		{
			var property = weapon.GetProperty("Weapon Range").As<float>();
			return max ? property.GetMaximum(weapon) : property.GetValue(weapon);
		}

		List<IMyCubeGrid> Units()
		{
			var list = new List<IMyCubeGrid>();
			MyAPIGateway.Entities.GetEntities(null, e =>
			{
				var grid = e as IMyCubeGrid;
				if (grid != null && grid.CustomName != null && grid.CustomName.StartsWith("NUN [") && Blocks(grid).Count >= 10)
					list.Add(grid);
				return false;
			});
			return list;
		}

		List<IMySlimBlock> Blocks(IMyCubeGrid grid)
		{
			blocks.Clear();
			grid.GetBlocks(blocks);
			return blocks;
		}
	}
}
