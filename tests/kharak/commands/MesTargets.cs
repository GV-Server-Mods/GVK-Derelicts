// Engine-only test command: reads MES live targets across mod assemblies by reflection (excluded from Test-Live.ps1, never shipped in the mod).
#pragma warning disable MDK01
using System;
using System.Collections.Generic;
using System.Reflection;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;
using VRage.ModAPI;

namespace GVKDerelicts.Tests
{
	/// <summary>
	/// npc.target and npc.targets: the target of a grid's MES behavior, read from MES's own objects by reflection. The game's
	/// script whitelist forbids reflection, so this part of MesActions runs in setk's engine only: Test-Live.ps1 leaves this
	/// file out of the commands it compiles into the real game. Without it, MesActions calls no RegisterTargets.
	/// </summary>
	public partial class MesActions
	{
		// MES lives in its own mod assembly, so its objects are reached by name.
		static readonly BindingFlags Open = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

		static object Member(object owner, string name)
		{
			var type = owner.GetType();
			var property = type.GetProperty(name, Open);
			if (property != null)
				return property.GetValue(owner, null);
			var field = type.GetField(name, Open);
			if (field == null)
				throw new Exception("MES has no " + name + " on " + type.FullName + " (MES changed? see MesTargets.CurrentTarget)");
			return field.GetValue(owner);
		}

		string CurrentTarget(IMyCubeGrid grid)
		{
			// The newest copy: a world reloaded in a running engine leaves the old MES loaded, whose behaviors never hold this grid
			Type manager = null;
			var assemblies = AppDomain.CurrentDomain.GetAssemblies();
			for (int i = assemblies.Length - 1; i >= 0 && manager == null; i--)
				manager = assemblies[i].GetType("ModularEncountersSystems.Behavior.BehaviorManager", false);
			if (manager == null)
				throw new Exception("MES's BehaviorManager is not loaded");
			var behaviors = manager.GetField("Behaviors", Open).GetValue(null) as System.Collections.IEnumerable;
			if (behaviors == null)
				throw new Exception("MES's BehaviorManager has no behaviors list");
			// "none" while the grid has no behavior yet, so an until can wait for it (as npc.mode reads unsaved)
			foreach (object behavior in behaviors)
			{
				var remote = Member(behavior, "RemoteControl") as IMyRemoteControl;
				if (remote == null || remote.CubeGrid == null || remote.CubeGrid.EntityId != grid.EntityId)
					continue;
				var target = Member(Member(Member(behavior, "AutoPilot"), "Targeting"), "Target");
				if (target == null)
					continue;
				var entity = target.GetType().GetMethod("GetEntity", Open).Invoke(target, null) as IMyEntity;
				if (entity != null)
					return NameOf(entity);
			}
			return "none";
		}

		partial void RegisterTargets()
		{
			// What /MES.IGGB shows as the target: the behavior's live target. MES's API has no getter for it, and the copy in
			// StoredSettings.CurrentTargetEntityId is only written when the target is cleared (TargetingSystem.Target's setter;
			// AcquireNewTarget sets NormalTarget directly). So CurrentTarget reads it from MES's own objects, as /MES.IGGB does:
			// BehaviorManager.GetBehavior(remote).AutoPilot.Targeting.Target.GetEntity(). It is "none" until the behavior has a target.
			Adds<IMyCubeGrid>("npc.target", "the grid or character (character <name>) the grid's MES behavior targets now, or none", grid => CurrentTarget(grid));
			// The targets the watcher saw at the grid's actions (the target before each action ran), then the current one.
			Adds<IMyCubeGrid>("npc.targets", "every target the grid's MES behavior had at its actions, in the order first seen, then its current target", grid =>
			{
				var list = new List<string>();
				foreach (var entry in RunBy(grid))
					if (entry.Target != "none" && !list.Contains(entry.Target))
						list.Add(entry.Target);
				string current = CurrentTarget(grid);
				if (current != "none" && !list.Contains(current))
					list.Add(current);
				return list.Count == 0 ? "none" : string.Join(", ", list);
			});
		}
	}
}
