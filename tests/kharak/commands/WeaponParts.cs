using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.ModAPI;
using VRage.Game.Components;

namespace GVKDerelicts.Tests
{
	/// <summary>
	/// Which mod defines a weapon block and how WeaponCore runs it (hub GVK-Settings#864: the player Sentinel moved to Kharak
	/// Arsenal, its NPC copy stayed in GVK_Weapons). Kharak Arsenal tests/live/commands/WeaponCoreCommands.cs has the same values.
	/// Test code only: setk compiles it into its engine copy of the mod and never into the published one.
	/// </summary>
	[MySessionComponentDescriptor(MyUpdateOrder.NoUpdate)]
	public class WeaponParts : SETestKit.ModCommands
	{
		// WeaponCore's mod API handshake (Api/CoreSystemsApiBase.cs in Ash-LikeSnow/WeaponCore 6e01748)
		const long WcChannel = 67549756549;
		Func<IMyTerminalBlock, IDictionary<string, int>, bool> blockWeaponMap;

		void WcMessage(object message)
		{
			var api = message as IReadOnlyDictionary<string, Delegate>;
			Delegate d;
			if (api != null && api.TryGetValue("GetBlockWeaponMap", out d))
				blockWeaponMap = d as Func<IMyTerminalBlock, IDictionary<string, int>, bool>;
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
			Adds<IMyTerminalBlock>("def.mod", "the mod whose definition the block uses",
				block =>
				{
					var def = block.SlimBlock.BlockDefinition;
					return def.Context == null || def.Context.IsBaseGame ? "game" : def.Context.ModName;
				});
		}
	}
}
