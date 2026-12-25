// Engine-only test command: reaches internal MyStoreBlock methods by reflection (excluded from Test-Live.ps1, never shipped in the mod).
#pragma warning disable MDK01
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Game.Components;
using VRage.Game.ModAPI;
using VRage.Game.ObjectBuilders.Definitions;
using VRage.ModAPI;
using VRageMath;

namespace GVKDerelicts.Tests
{
	/// <summary>
	/// Buying at a store block as the player does on its screen, without the screen. The Buy button calls the store's internal
	/// MyStoreBlock.CreateBuyRequest(offer id, amount, target entity id, last economy tick, callback) with the target the
	/// screen's arrows picked; the arrows step through the player's suit and what CreateGetConnectedGridInventoriesRequest
	/// returns: the inventories of the player's grids docked to a Trade-mode connector on the store's own grid
	/// (MyStoreBlockViewModel.OnBuy, OnGetInventories; MyStoreBlock.GetConnectedGridInventories). Both are reached by
	/// reflection, which the game's script whitelist forbids, so this runs in setk's engine only: Test-Live.ps1 leaves it out
	/// of the commands it compiles into the real game. Test code only: never in the published mod.
	/// </summary>
	[MySessionComponentDescriptor(MyUpdateOrder.NoUpdate)]
	public class StoreBuy : SETestKit.ModCommands
	{
		static readonly BindingFlags Open = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
		const string Usage = "usage: storebuy <item> <amount> at <grid>/<store> to <suit|grid/block>";
		string lastResult = "none";
		readonly Dictionary<long, List<long>> targets = new Dictionary<long, List<long>>();

		// The store's answer to a buy: MyStoreBuyItemResult.Result by name (Success, WrongInventory, NotEnoughSpaceInTank...).
		// A prefab answers once it has spawned (MyStoreBlock.BuyPrefabInternal), so later than the request.
		void Bought(object result)
		{
			lastResult = result.GetType().GetProperty("Result", Open).GetValue(result, null).ToString();
		}

		static IMyCubeGrid GridNamed(string name)
		{
			IMyCubeGrid found = null;
			MyAPIGateway.Entities.GetEntities(null, e =>
			{
				var grid = e as IMyCubeGrid;
				if (grid != null && grid.CustomName == name && found == null)
					found = grid;
				return false;
			});
			if (found == null)
				throw new Exception("no grid named " + name);
			return found;
		}

		// "<grid>/<block>": every terminal block of that name on the grid (a store grid can have several stores of one name)
		static List<IMyTerminalBlock> BlocksNamed(string path)
		{
			int slash = path.LastIndexOf('/');
			if (slash < 1)
				throw new Exception("not <grid>/<block>: " + path);
			string gridName = path.Substring(0, slash);
			string name = path.Substring(slash + 1);
			var blocks = new List<IMySlimBlock>();
			GridNamed(gridName).GetBlocks(blocks, b => b.FatBlock is IMyTerminalBlock && ((IMyTerminalBlock)b.FatBlock).CustomName == name);
			var list = new List<IMyTerminalBlock>();
			foreach (var block in blocks)
				list.Add((IMyTerminalBlock)block.FatBlock);
			if (list.Count == 0)
				throw new Exception("no block " + name + " on " + gridName);
			return list;
		}

		static string ItemName(IMyStoreItem item)
		{
			switch (item.ItemType)
			{
				case ItemTypes.Oxygen:
					return "Oxygen";
				case ItemTypes.Hydrogen:
					return "Hydrogen";
				case ItemTypes.Grid:
					return item.PrefabName;
				default:
					return item.Item.HasValue ? item.Item.Value.TypeIdString.Replace("MyObjectBuilder_", "") + "/" + item.Item.Value.SubtypeName : item.ItemType.ToString();
			}
		}

		static List<IMyStoreItem> Offers(IMyStoreBlock store)
		{
			return Listed(store, StoreItemTypes.Offer);
		}

		static List<IMyStoreItem> Listed(IMyStoreBlock store, StoreItemTypes side)
		{
			var items = new List<IMyStoreItem>();
			store.GetStoreItems(items);
			items.RemoveAll(i => i.StoreItemType != side || i.Amount <= 0);
			return items;
		}

		// Every plushie offer on every Store-VendingMachine block, as name and price pairs.
		static List<KeyValuePair<string, int>> VendingPlushies(out int machines)
		{
			int count = 0;
			var found = new List<KeyValuePair<string, int>>();
			MyAPIGateway.Entities.GetEntities(null, e =>
			{
				var grid = e as IMyCubeGrid;
				if (grid == null)
					return false;
				var blocks = new List<IMySlimBlock>();
				grid.GetBlocks(blocks, b => b.FatBlock is IMyStoreBlock && ((IMyTerminalBlock)b.FatBlock).CustomName == "Store-VendingMachine");
				foreach (var b in blocks)
				{
					count++;
					foreach (var item in Offers((IMyStoreBlock)b.FatBlock))
					{
						string name = ItemName(item);
						if (name.IndexOf("Plushie", StringComparison.OrdinalIgnoreCase) >= 0)
							found.Add(new KeyValuePair<string, int>(name, item.PricePerUnit));
					}
				}
				return false;
			});
			machines = count;
			return found;
		}

		static string Describe(List<IMyStoreItem> offers)
		{
			var list = new List<string>();
			foreach (var item in offers)
				list.Add(ItemName(item) + " x" + item.Amount + " @" + item.PricePerUnit);
			return list.Count == 0 ? "none" : string.Join(", ", list);
		}

		static string NameOf(long entityId)
		{
			IMyEntity entity;
			if (!MyAPIGateway.Entities.TryGetEntityById(entityId, out entity))
				return "gone " + entityId;
			if (entity is IMyCharacter)
				return "suit";
			var block = entity as IMyTerminalBlock;
			return block != null ? block.CubeGrid.CustomName + "/" + block.CustomName : entity.DisplayName;
		}

		// What the screen's target arrows step through: the suit, then the docked inventories (OnGetInventories passes
		// includeCharacterInventory: true). The request is the screen's own; "waiting" until the store answers.
		string Targets(IMyStoreBlock store)
		{
			long id = store.EntityId;
			targets.Remove(id);
			Action<List<long>> callback = list => targets[id] = new List<long>(list);
			store.GetType().GetMethod("CreateGetConnectedGridInventoriesRequest", Open).Invoke(store, new object[] { callback });
			List<long> found;
			if (!targets.TryGetValue(id, out found))
				return "waiting";
			var names = new List<string> { "suit" };
			foreach (long inventory in found)
				names.Add(NameOf(inventory));
			return string.Join(", ", names);
		}

		// A connector's face is its Forward: the ship's grid moves so its connector faces the station's, a block apart
		static void Dock(IMyShipConnector ship, IMyShipConnector station)
		{
			double gap = (ship.CubeGrid.GridSize + station.CubeGrid.GridSize) / 2;
			MatrixD at = station.WorldMatrix;
			MatrixD face = MatrixD.CreateWorld(at.Translation + at.Forward * gap, -at.Forward, at.Up);
			MatrixD local = ship.LocalMatrix;
			ship.CubeGrid.Teleport(MatrixD.Invert(local) * face);
			if (ship.CubeGrid.Physics != null)
			{
				ship.CubeGrid.Physics.LinearVelocity = Vector3.Zero;
				ship.CubeGrid.Physics.AngularVelocity = Vector3.Zero;
			}
		}

		protected override void Register()
		{
			Adds<IMyStoreBlock>("store.offers", "the store's offers as its screen lists them, <item> x<amount> @<price> (Hydrogen, Oxygen, a prefab name or Type/Subtype), or none", store => Describe(Offers(store)));
			Adds<IMyStoreBlock>("store.orders", "what the store buys from players, as store.offers lists its offers, or none", store => Describe(Listed(store, StoreItemTypes.Order)));
			Adds<IMyStoreBlock>("store.targets", "what the store screen's target arrows step through: suit, then each docked inventory as <grid>/<block>; waiting until the store answers", store => Targets(store));
			Adds<IMyGasTank>("gas.room", "whole units of gas (1,000 L each, as a store sells them) the tank has room for", tank => Math.Floor((1 - tank.FilledRatio) * tank.Capacity / 1000));
			Adds<IMySession>("store.result", "the store's answer to the last storebuy (Success, WrongInventory, NotEnoughSpaceInTank...), waiting, or none", session => lastResult);

			// D17 (hub #804): the plushie offers on every Store-VendingMachine in the world. MES rolls 8 to 10 offers per refresh, so a given
			// plushie is not on every machine every time: scenarios wait on vending.plushies across refreshes, then read vending.badprices.
			Adds<IMySession>("vending.plushies", "machines=<n> and every plushie offered on the Store-VendingMachine blocks, <item>@<price>, or none", session =>
			{
				int machines;
				var plushies = VendingPlushies(out machines);
				return "machines=" + machines + " " + (plushies.Count == 0 ? "none" : string.Join(", ", plushies.Select(p => p.Key + "@" + p.Value)));
			});
			Adds<IMySession>("vending.badprices", "the plushie offers priced outside 17,250-20,250 SC (115-135% of 15,000), or none", session =>
			{
				int machines;
				var bad = VendingPlushies(out machines).Where(p => p.Value < 17250 || p.Value > 20250).Select(p => p.Key + "@" + p.Value).ToList();
				return bad.Count == 0 ? "none" : string.Join(", ", bad);
			});

			On("storeprice", "storeprice <sells|buys> <item> <low>-<high> at <grid>/<store>", "fails unless the store lists the item that way and every price is in the range", words =>
			{
				if (words.Count < 6 || words[3] != "at" || words[0] != "sells" && words[0] != "buys")
					throw new Exception("usage: storeprice <sells|buys> <item> <low>-<high> at <grid>/<store>");
				string[] range = words[2].Split('-');
				int low = int.Parse(range[0]), high = int.Parse(range[1]);
				var prices = new List<int>();
				foreach (var block in BlocksNamed(string.Join(" ", words.GetRange(4, words.Count - 4))))
					if (block is IMyStoreBlock)
						foreach (var item in Listed((IMyStoreBlock)block, words[0] == "sells" ? StoreItemTypes.Offer : StoreItemTypes.Order))
							if (ItemName(item) == words[1])
								prices.Add(item.PricePerUnit);
				string text = words[0] + " " + words[1] + " at " + (prices.Count == 0 ? "no price: it is not listed" : string.Join(", ", prices));
				if (prices.Count == 0 || prices.Exists(p => p < low || p > high))
					throw new Exception(text + ", expected " + words[2]);
				return text;
			});

			On("storebuy", "storebuy <item> <amount> at <grid>/<store> to <suit|grid/block>",
				"buys an offer as the store screen's Buy button does, into the suit or a block; store.result has the store's answer", words =>
			{
				string text = string.Join(" ", words);
				int at = text.IndexOf(" at ", StringComparison.Ordinal);
				int to = text.LastIndexOf(" to ", StringComparison.Ordinal);
				if (at < 0 || to < at)
					throw new Exception(Usage);
				string head = text.Substring(0, at);
				int space = head.LastIndexOf(' ');
				int amount;
				if (space < 1 || !int.TryParse(head.Substring(space + 1), out amount))
					throw new Exception(Usage);
				string itemName = head.Substring(0, space);
				string storePath = text.Substring(at + 4, to - at - 4);
				string targetPath = text.Substring(to + 4);
				long target = targetPath == "suit" ? MyAPIGateway.Session.Player.Character.EntityId : BlocksNamed(targetPath)[0].EntityId;

				// The first store of that name that offers the item
				foreach (var block in BlocksNamed(storePath))
				{
					var store = block as IMyStoreBlock;
					if (store == null)
						continue;
					foreach (var item in Offers(store))
					{
						if (ItemName(item) != itemName)
							continue;
						var request = store.GetType().GetMethod("CreateBuyRequest", Open);
						if (request == null)
							throw new Exception("the game has no MyStoreBlock.CreateBuyRequest (game changed? see StoreBuy.cs)");
						var callback = Delegate.CreateDelegate(request.GetParameters()[4].ParameterType, this, GetType().GetMethod("Bought", Open));
						lastResult = "waiting";
						// The economy tick is only read for Keen's own economy stations (BuyFromStation)
						request.Invoke(store, new object[] { item.Id, amount, target, 0.0, callback });
						return "storebuy " + amount + " " + itemName + " at " + item.PricePerUnit + " each to " + targetPath + ": " + lastResult;
					}
				}
				throw new Exception("no store " + storePath + " offers " + itemName);
			});

			On("dock", "dock <grid>/<connector> at <grid>/<connector>",
				"moves the first connector's grid so the two connectors face each other a block apart, ready to lock", words =>
			{
				string text = string.Join(" ", words);
				int at = text.IndexOf(" at ", StringComparison.Ordinal);
				if (at < 0)
					throw new Exception("usage: dock <grid>/<connector> at <grid>/<connector>");
				var ship = BlocksNamed(text.Substring(0, at))[0] as IMyShipConnector;
				var station = BlocksNamed(text.Substring(at + 4))[0] as IMyShipConnector;
				if (ship == null || station == null)
					throw new Exception("both must be connectors");
				Dock(ship, station);
				return ship.CubeGrid.CustomName + " at " + station.CubeGrid.CustomName + "/" + station.CustomName;
			});
		}
	}
}
