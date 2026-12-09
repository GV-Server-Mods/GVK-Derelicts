using System;
using System.Collections.Generic;
using Sandbox.Game;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Game.Components;
using VRage.Game.ModAPI;
using VRage.ModAPI;

namespace GVKDerelicts.Tests
{
	/// <summary>
	/// MES missions on a contract block, by title, as a player takes them at the block: AcceptContract runs the same checks as the
	/// Accept button, MES's CustomCanActivateContract among them (MES Mission/InGameContractManager.cs), and raises ContractAccepted,
	/// which starts the mission's event group. contracts.ended records how each contract from the grid ended.
	/// Test code only: setk compiles it into its engine copy of the mod and never into the published one.
	/// </summary>
	[MySessionComponentDescriptor(MyUpdateOrder.NoUpdate)]
	public class Contracts : SETestKit.ModCommands
	{
		static readonly string[] ConvoyBooleans = { "GVK_ConvoyContractActive", "GVK_TransportArrived_A", "GVK_TransportLost_A",
			"GVK_TransportArrived_A_Double", "GVK_TransportLost_A_Lead", "GVK_TransportLost_A_Tail", "GVK_TransportArrived_B",
			"GVK_TransportLost_B", "GVK_TransportArrived_E", "GVK_TransportLost_E" };
		readonly Dictionary<long, string> titles = new Dictionary<long, string>();
		readonly List<Ended> ended = new List<Ended>();

		struct Ended
		{
			public long Block;
			public string Text;
		}

		public override void LoadData()
		{
			MyVisualScriptLogicProvider.ContractAccepted += Accepted;
			MyVisualScriptLogicProvider.ContractFinished += Finished;
			MyVisualScriptLogicProvider.ContractFailed += Failed;
			MyVisualScriptLogicProvider.ContractAbandoned += Abandoned;
		}

		protected override void UnloadData()
		{
			MyVisualScriptLogicProvider.ContractAccepted -= Accepted;
			MyVisualScriptLogicProvider.ContractFinished -= Finished;
			MyVisualScriptLogicProvider.ContractFailed -= Failed;
			MyVisualScriptLogicProvider.ContractAbandoned -= Abandoned;
		}

		void Accepted(long id, MyDefinitionId definition, long player, bool playerMade, long block, long faction, long station)
		{
			titles[id] = TitleOf(MyAPIGateway.ContractSystem.GetContractById(id));
		}

		void Finished(long id, MyDefinitionId definition, long player, bool playerMade, long block, long faction, long station)
		{
			Record(id, block, "finished");
		}

		// An abandon raises ContractFailed with IsAbandon and then ContractAbandoned: only the second counts.
		void Failed(long id, MyDefinitionId definition, long player, bool playerMade, long block, long faction, long station, bool abandon)
		{
			if (!abandon)
				Record(id, block, "failed");
		}

		void Abandoned(long id, MyDefinitionId definition, long player, bool playerMade, long block, long faction, long station)
		{
			Record(id, block, "abandoned");
		}

		void Record(long id, long block, string how)
		{
			string title;
			// After a reload the title is read from the contract, which is still listed while its end events run
			if (!titles.TryGetValue(id, out title))
				title = TitleOf(MyAPIGateway.ContractSystem.GetContractById(id));
			ended.Add(new Ended { Block = block, Text = title + " " + how });
		}

		static string TitleOf(IMyContract contract)
		{
			var custom = contract as IMyContractCustom;
			return custom != null ? custom.Name : contract == null ? "none" : "contract " + contract.Id;
		}

		static List<IMyContract> Available(IMyCubeGrid grid)
		{
			var list = new List<IMyContract>();
			var blocks = new List<IMySlimBlock>();
			grid.GetBlocks(blocks, b => b.FatBlock != null);
			foreach (var block in blocks)
			{
				// A block with no contracts gets an empty list (ListReader turns the game's null into one)
				foreach (var contract in MyAPIGateway.ContractSystem.GetAvailableContractsForBlock(block.FatBlock.EntityId))
					list.Add(contract);
			}
			return list;
		}

		// ActiveContracts keeps a contract that has failed or been abandoned until the game disposes of it: only Active counts
		static List<IMyContract> Active(IMyCubeGrid grid)
		{
			var list = new List<IMyContract>();
			foreach (var contract in MyAPIGateway.ContractSystem.ActiveContracts)
			{
				if (MyAPIGateway.ContractSystem.GetContractState(contract.Id) != MyCustomContractStateEnum.Active)
					continue;
				IMyEntity block;
				if (MyAPIGateway.Entities.TryGetEntityById(contract.StartBlockId, out block) && ((IMyCubeBlock)block).CubeGrid == grid)
					list.Add(contract);
			}
			return list;
		}

		static string Titles(List<IMyContract> list)
		{
			var names = new List<string>();
			foreach (var contract in list)
				names.Add(TitleOf(contract));
			return names.Count == 0 ? "none" : string.Join(", ", names);
		}

		// "<title> at <grid name>": the contract offered on that grid with that title.
		static IMyContract Offered(List<string> words)
		{
			string[] parts = string.Join(" ", words).Split(new[] { " at " }, StringSplitOptions.None);
			if (parts.Length != 2)
				throw new Exception("usage: <title> at <grid name>");
			var grid = GridNamed(parts[1]);
			foreach (var contract in Available(grid))
				if (TitleOf(contract) == parts[0])
					return contract;
			throw new Exception("no contract " + parts[0] + " on " + parts[1] + " (offered: " + Titles(Available(grid)) + ")");
		}

		static IMyContract ActiveTitled(string title)
		{
			foreach (var contract in MyAPIGateway.ContractSystem.ActiveContracts)
				if (TitleOf(contract) == title && MyAPIGateway.ContractSystem.GetContractState(contract.Id) == MyCustomContractStateEnum.Active)
					return contract;
			throw new Exception("no active contract " + title);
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

		protected override void Register()
		{
			Adds<IMyCubeGrid>("contracts.offered", "titles of the contracts the grid's contract blocks offer, or none", grid => Titles(Available(grid)));
			Adds<IMyCubeGrid>("contracts.count", "how many contracts the grid's contract blocks offer, one per listing, so a title offered twice counts twice", grid => Available(grid).Count);
			Adds<IMyCubeGrid>("contracts.active","titles of the accepted contracts from the grid's blocks, or none", grid => Titles(Active(grid)));
			Adds<IMyCubeGrid>("contracts.minutes", "minutes left on the grid's accepted contract with the most time left, or -1", grid =>
			{
				int most = -1;
				foreach (var contract in Active(grid))
					most = Math.Max(most, contract.Duration);
				return most;
			});
			Adds<IMyCubeGrid>("contracts.ended", "how each contract from the grid's blocks ended (finished, failed, abandoned), in order, or none", grid =>
			{
				var list = new List<string>();
				foreach (var entry in ended)
				{
					IMyEntity block;
					if (MyAPIGateway.Entities.TryGetEntityById(entry.Block, out block) && ((IMyCubeBlock)block).CubeGrid == grid)
						list.Add(entry.Text);
				}
				return list.Count == 0 ? "none" : string.Join(", ", list);
			});

			On("acceptcontract", "acceptcontract <title> at <grid name>", "the player accepts the contract; fails unless it is accepted", words =>
			{
				var contract = Offered(words);
				var result = MyAPIGateway.ContractSystem.AcceptContract(MyAPIGateway.Session.Player.IdentityId, contract.Id);
				if (result != MyActivationResults.Success)
					throw new Exception(TitleOf(contract) + " refused: " + result);
				return TitleOf(contract) + " accepted";
			});
			On("refusecontract", "refusecontract <title> at <grid name>", "the player tries to accept the contract; fails if it is accepted", words =>
			{
				var contract = Offered(words);
				var result = MyAPIGateway.ContractSystem.AcceptContract(MyAPIGateway.Session.Player.IdentityId, contract.Id);
				if (result == MyActivationResults.Success)
					throw new Exception(TitleOf(contract) + " was accepted");
				return TitleOf(contract) + " refused: " + result;
			});
			On("abandoncontract", "abandoncontract <title>", "the player abandons the active contract", words =>
			{
				var contract = ActiveTitled(string.Join(" ", words));
				if (!MyAPIGateway.ContractSystem.TryAbandonCustomContract(contract.Id, MyAPIGateway.Session.Player.IdentityId))
					throw new Exception("could not abandon " + TitleOf(contract));
				return TitleOf(contract) + " abandoned";
			});
			// MES event booleans (ChangeBooleans, CheckTrueBooleans) are sandbox variables; these are the ones the convoy board
			// clears when it refreshes (GVK-ConvoyContracts-Action-RefreshBoard).
			Adds<IMySession>("convoy.booleans", "the convoy contract sandbox booleans that are true, or none", session =>
			{
				var list = new List<string>();
				foreach (string name in ConvoyBooleans)
				{
					bool value;
					if (MyAPIGateway.Utilities.GetVariable(name, out value) && value)
						list.Add(name);
				}
				return list.Count == 0 ? "none" : string.Join(", ", list);
			});
			// Checks that throw, so fails can hold a known finding (fails inverts a command that throws, not an expect)
			On("contractended", "contractended <finished|failed|abandoned> <title>", "fails unless the contract has ended that way", words =>
			{
				string text = string.Join(" ", words.GetRange(1, words.Count - 1)) + " " + words[0];
				foreach (var entry in ended)
					if (entry.Text == text)
						return text;
				var list = new List<string>();
				foreach (var entry in ended)
					list.Add(entry.Text);
				throw new Exception("not " + text + " (ended: " + (list.Count == 0 ? "none" : string.Join(", ", list)) + ")");
			});
			On("convoyflag", "convoyflag <name>", "fails unless the sandbox boolean is true", words =>
			{
				string name = string.Join(" ", words);
				bool value;
				if (!MyAPIGateway.Utilities.GetVariable(name, out value) || !value)
					throw new Exception(name + " is not true");
				return name + " is true";
			});
			On("dropcontract", "dropcontract <title>", "abandons the contract if it is still active, for cleanup", words =>
			{
				string title = string.Join(" ", words);
				foreach (var contract in MyAPIGateway.ContractSystem.ActiveContracts)
					if (TitleOf(contract) == title && MyAPIGateway.ContractSystem.GetContractState(contract.Id) == MyCustomContractStateEnum.Active)
					{
						if (!MyAPIGateway.ContractSystem.TryAbandonCustomContract(contract.Id, MyAPIGateway.Session.Player.IdentityId))
							throw new Exception("could not abandon " + title + " (state " + MyAPIGateway.ContractSystem.GetContractState(contract.Id) + ")");
						return title + " abandoned";
					}
				return title + " not active";
			});
			// The game's timeout (MyContract.TimeRanOut_Internal) calls the same Fail() as this.
			On("timeoutcontract", "timeoutcontract <title>", "fails the active contract the way its time running out does", words =>
			{
				var contract = ActiveTitled(string.Join(" ", words));
				if (!MyAPIGateway.ContractSystem.TryFailCustomContract(contract.Id))
					throw new Exception("could not fail " + TitleOf(contract));
				return TitleOf(contract) + " timed out";
			});
		}
	}
}
