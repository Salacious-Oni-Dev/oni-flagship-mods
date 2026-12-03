using System.Collections.Generic;
using Database;
using HarmonyLib;

namespace Mod3DynamicPlanet
{
	/// <summary>
	/// NO BIONIC DUPLICANTS ON MARS, for now.: "disable bionics from being dupes
	/// for mars (for now) maybe we add them later, but for now its too hard to balance around both them
	/// and normal dupes". A Bionic lands with its own 240 kg oxygen tank (BionicOxygenTankMonitor,
	/// :341) and runs on electrobanks, so the lander's air, water and power budget would have two answers.
	///
	/// ONE FILTER, AT THE ROOT. Every random duplicant goes through Personalities.GetAll: the three
	/// GetRandom overloads behind every MinionStartingStats constructor that rolls (Personalities,
	/// MinionStartingStats), which is what the crew screen's shuffle and model filter use
	/// (CharacterContainer). GetAll already drops what a save's DLC cannot have
	/// (Personalities); this drops the Bionic model the same way while a Mars world exists.
	/// The crew screen's model drop-down is hidden as vanilla hides it without DLC3
	/// (CharacterContainer.SetReshufflingState, CharacterContainer): picking "Bionic" would ask
	/// for a model with no personality left.
	/// </summary>
	internal static class MarsCrew
	{
		internal static void Install(Harmony harmony)
		{
			// step: declared in the patch table under Klei's id for this mod; was harmony.Patch.
			OniFramework.PatchTable.Declare(harmony.Id, typeof(Personalities), "GetAll", null, OniFramework.PatchKind.Postfix,
				typeof(MarsCrew), nameof(GetAllPostfix));
			OniFramework.PatchTable.Declare(harmony.Id, typeof(CharacterContainer), "SetReshufflingState", null, OniFramework.PatchKind.Postfix,
				typeof(MarsCrew), nameof(ReshufflingPostfix));
		}

		/// <summary>A Mars world exists in the loaded cluster (the name Mars.cs's own world patch tests).</summary>
		internal static bool OnMars()
		{
			if (ClusterManager.Instance == null)
			{
				return false;
			}
			foreach (WorldContainer world in ClusterManager.Instance.WorldContainers)
			{
				if (world != null && world.worldName == Mars.WorldName)
				{
					return true;
				}
			}
			return false;
		}

		private static void GetAllPostfix(List<Personality> __result)
		{
			if (__result != null && OnMars())
			{
				__result.RemoveAll(p => p.model == GameTags.Minions.Models.Bionic);
			}
		}

		private static void ReshufflingPostfix(CharacterContainer __instance)
		{
			if (!OnMars())
			{
				return;
			}
			DropDown model = Traverse.Create(__instance).Field<DropDown>("modelDropDown").Value;
			if (model != null)
			{
				model.transform.parent.gameObject.SetActive(false);
			}
		}
	}
}
