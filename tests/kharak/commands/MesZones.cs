using System;
using System.Collections.Generic;
using Sandbox.ModAPI;
using VRage.Game.Components;
using VRageMath;

namespace GVKDerelicts.Tests
{
	/// <summary>
	/// Known Player Locations (KPLs) through MES's API: the zone a non-COALITION Unit makes when it engages
	/// (GVK-Unit-All-TriggerGroup-CombatKPL), placed here without a fight.
	/// Test code only: setk compiles it into its engine copy of the mod and never into the published one.
	/// </summary>
	[MySessionComponentDescriptor(MyUpdateOrder.NoUpdate)]
	public class MesZones : SETestKit.ModCommands
	{
		const long MesApiId = 1521905890;
		Action<Vector3D, string, double, int, int, int> addKpl;
		Func<Vector3D, bool, string, bool> insideKpl;

		public override void LoadData()
		{
			MyAPIGateway.Utilities.RegisterMessageHandler(MesApiId, OnMesApi);
		}

		protected override void UnloadData()
		{
			MyAPIGateway.Utilities.UnregisterMessageHandler(MesApiId, OnMesApi);
		}

		void OnMesApi(object data)
		{
			var api = data as Dictionary<string, Delegate>;
			if (api == null || addKpl != null)
				return;
			addKpl = (Action<Vector3D, string, double, int, int, int>)api["AddKnownPlayerLocation"];
			insideKpl = (Func<Vector3D, bool, string, bool>)api["IsPositionInKnownPlayerLocation"];
		}

		static Vector3D Parse(string text)
		{
			var parts = text.Split(',');
			return new Vector3D(double.Parse(parts[0]), double.Parse(parts[1]), double.Parse(parts[2]));
		}

		protected override void Register()
		{
			On("kpl", "kpl <faction> <radius m> <minutes> <x,y,z>", "MES makes a Known Player Location of that faction there, as a Unit's CombatKPL trigger does", words =>
			{
				if (addKpl == null)
					throw new Exception("MES did not hand over its API");
				addKpl(Parse(words[3]), words[0], double.Parse(words[1]), int.Parse(words[2]), -1, -1);
				return words[0] + " KPL at " + words[3];
			});

			On("inkpl", "inkpl <faction> <x,y,z>", "fails unless the point is inside a Known Player Location of that faction", words =>
			{
				if (insideKpl == null)
					throw new Exception("MES did not hand over its API");
				if (!insideKpl(Parse(words[1]), true, words[0]))
					throw new Exception("no " + words[0] + " KPL covers " + words[1]);
				return words[0] + " KPL covers " + words[1];
			});
		}
	}
}
