using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.Definitions;
using Sandbox.ModAPI;
using VRage.Game.Components;
using VRage.Game.Entity;
using VRage.Game.ModAPI;

namespace GVKDerelicts.Tests
{
	/// <summary>
	/// Which mod defines a weapon block and how WeaponCore runs it (hub GVK-Settings#871: GVK_Weapons defines every Kharak gun,
	/// Kharak Arsenal's included; Kharak never loads the public mod). Kharak Arsenal tests/live/commands/WeaponCoreCommands.cs
	/// has the same values.
	/// Test code only: setk compiles it into its engine copy of the mod and never into the published one.
	/// </summary>
	[MySessionComponentDescriptor(MyUpdateOrder.NoUpdate)]
	public class WeaponParts : SETestKit.ModCommands
	{
		// WeaponCore's mod API handshake (Api/CoreSystemsApiBase.cs in Ash-LikeSnow/WeaponCore 6e01748)
		const long WcChannel = 67549756549;
		Func<IMyTerminalBlock, IDictionary<string, int>, bool> blockWeaponMap;
		Func<MyEntity, int, MyEntity> aiFocus;

		void WcMessage(object message)
		{
			var api = message as IReadOnlyDictionary<string, Delegate>;
			Delegate d;
			if (api != null && api.TryGetValue("GetBlockWeaponMap", out d))
				blockWeaponMap = d as Func<IMyTerminalBlock, IDictionary<string, int>, bool>;
			if (api != null && api.TryGetValue("GetAiFocusBase", out d))
				aiFocus = d as Func<MyEntity, int, MyEntity>;
		}

		protected override void UnloadData()
		{
			MyAPIGateway.Utilities.UnregisterMessageHandler(WcChannel, WcMessage);
			base.UnloadData();
		}

		protected override void Register()
		{
			MyAPIGateway.Utilities.RegisterMessageHandler(WcChannel, WcMessage);
			MyAPIGateway.Utilities.SendModMessage(WcChannel, "ApiEndpointRequest");

			// One name per WeaponCore part on the block: a block registered by two mods under different PartNames shows both
			Adds<IMyTerminalBlock>("wc.parts", "the WeaponCore PartNames on the block, sorted, or none",
				block =>
				{
					if (blockWeaponMap == null) throw new Exception("WeaponCore's API did not answer: WeaponCore did not load");
					var map = new Dictionary<string, int>();
					if (!blockWeaponMap(block, map) || map.Count == 0) return "none";
					return string.Join(", ", map.Keys.OrderBy(k => k));
				});
			// MES sets the focus from the behavior's target (WeaponSystem.FireWeapons); a drone bay launches only at it (hub GVK-Settings#924)
			Adds<IMyCubeGrid>("wc.focus", "the grid's WeaponCore focus target, or none",
				grid =>
				{
					if (aiFocus == null) throw new Exception("WeaponCore's API did not answer: WeaponCore did not load");
					var target = aiFocus((MyEntity)grid, 0);
					return target == null ? "none" : target.DisplayName;
				});
			Adds<IMyTerminalBlock>("def.mod","the mod whose definition the block uses",
				block =>
				{
					var def = block.SlimBlock.BlockDefinition;
					return def.Context == null || def.Context.IsBaseGame ? "game" : def.Context.ModName;
				});

			// The G menu's text search (MyGuiScreenToolbarConfigBase.AddCubeDefinitionsToBlocks, MySearchByStringCondition): one icon per
			// BlockPairName that has a Public, enabled block whose name holds every word. GuiVisible and variant groups are not checked.
			On("gmenu-search", "gmenu-search <icons> <word>...", "fails unless the G menu's text search for the words draws exactly that many icons (hub GVK-Settings#869)", words =>
			{
				int expected = int.Parse(words[0]);
				var terms = words.Skip(1).ToList();
				var icons = new Dictionary<string, string>();
				foreach (var def in MyDefinitionManager.Static.GetAllDefinitions().OfType<MyCubeBlockDefinition>())
				{
					var name = def.DisplayNameText;
					if (!def.Public || !def.Enabled || name == null || !terms.All(t => name.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0))
						continue;
					var key = string.IsNullOrEmpty(def.BlockPairName) ? def.Id.ToString() : def.BlockPairName;
					icons[key] = def.Id.SubtypeName + " \"" + name + "\"";
				}
				var found = string.Join("; ", icons.Values.OrderBy(v => v));
				if (icons.Count != expected)
					throw new Exception("search \"" + string.Join(" ", terms) + "\" draws " + icons.Count + " icons, not " + expected + ": " + found);
				return icons.Count + " icon(s): " + found;
			});

			// A tab draws every listed block as its own icon (StrictSearch), so a block in a variant group must not be listed
			On("gmenu-tab", "gmenu-tab <tab name> <TypeId/SubtypeId> <listed|absent>", "fails unless the tab lists (or leaves out) the block", words =>
			{
				MyGuiBlockCategoryDefinition tab;
				if (!MyDefinitionManager.Static.GetCategories().TryGetValue(words[0], out tab))
					throw new Exception("no tab " + words[0]);
				bool listed = tab.ItemIds.Contains(words[1]);
				if (listed != (words[2] == "listed"))
					throw new Exception("tab " + words[0] + (listed ? " lists " : " does not list ") + words[1]);
				return "tab " + words[0] + (listed ? " lists " : " leaves out ") + words[1];
			});

			On("in-group", "in-group <subtype> <variant group>", "fails unless the block is in that variant group, as the game resolved it", words =>
			{
				var def = MyDefinitionManager.Static.GetAllDefinitions().OfType<MyCubeBlockDefinition>().FirstOrDefault(d => d.Id.SubtypeName == words[0]);
				if (def == null)
					throw new Exception("no block definition " + words[0]);
				var group = def.BlockVariantsGroup == null ? "none" : def.BlockVariantsGroup.Id.SubtypeName;
				if (group != words[1])
					throw new Exception(words[0] + " is in variant group " + group + ", not " + words[1]);
				return words[0] + " is in " + group;
			});
		}
	}
}
