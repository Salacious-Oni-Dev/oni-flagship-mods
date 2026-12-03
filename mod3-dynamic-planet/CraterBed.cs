using HarmonyLib;
using UnityEngine;

namespace Mod3DynamicPlanet
{
	/// <summary>
	/// CRATER BED LOOK: on the Lander Launch Pad
	/// (<see cref="LanderGating"/> variant of LaunchPad) the hidden, unselectable look is DERIVED from the pad's saved hit
	/// points, so it comes back on load with nothing else saved. BuildingHP.hitpoints is serialized (BuildingHP)
	/// and IsBroken is hitpoints == 0.
	/// <list type="bullet">
	/// <item>OnSpawn: broken -> hidden + unselectable. BuildingHP.OnSpawn raises BuildingBroken (774203113) for a
	/// 0 HP pad, but this component is added after BuildingHP (DoPostConfigureComplete), so its OnSpawn
	/// runs later and reads IsBroken directly.</item>
	/// <item>BuildingBroken (774203113, damaged.Enter:210): hidden + unselectable. MarsDescent's arm point only calls
	/// DoDamage; this is what makes the crater bed look like one.</item>
	/// <item>BuildingFullyRepaired (-1735440190:314-316): shown + selectable again (the ladder 6c platform).</item>
	/// </list>
	/// Hide = <c>KBatchedAnimController.enabled = false</c>, the vanilla hide (LaunchableRocketCluster).
	/// Unselectable = <c>KSelectable.enabled = false</c> (IsSelectable reads isActiveAndEnabled, KSelectable).
	/// </summary>
	public class CraterBed : KMonoBehaviour
	{
		private const int BuildingBroken = 774203113;

		private const int BuildingFullyRepaired = -1735440190;

		protected override void OnSpawn()
		{
			base.OnSpawn();
			Subscribe(BuildingBroken, _ => Apply(true, "broken"));
			Subscribe(BuildingFullyRepaired, _ => Apply(false, "repaired"));
			BuildingHP hp = GetComponent<BuildingHP>();
			if (hp != null && hp.IsBroken)
			{
				Apply(true, "spawned broken");
			}
		}

		private void Apply(bool hidden, string why)
		{
			KBatchedAnimController anim = GetComponent<KBatchedAnimController>();
			if (anim != null) anim.enabled = !hidden;
			KSelectable selectable = GetComponent<KSelectable>();
			if (selectable != null) selectable.enabled = !hidden;
			// The gantry. Vanilla's
			// LaunchPadTower builds one "LaunchPadTowerRow" child per rocket row, each with its own anim controller on
			// rocket_launchpad_tower_kanim (LaunchPad), when the landed rocket is assembled on the pad
			// (RebuildLaunchTowerHeight, LaunchPad), i.e. before MarsDescent breaks the pad, and it never
			// removes a row (RemoveTowerRow is empty:55-57). So the rows are hidden here with the pad, by the same
			// switch, and come back with it on repair. On load LaunchPad.OnSpawn rebuilds them before this
			// component's OnSpawn, which then hides them again.
			int rows = 0;
			foreach (Transform child in transform)
			{
				if (child.name != "LaunchPadTowerRow") continue;
				KBatchedAnimController row = child.GetComponent<KBatchedAnimController>();
				if (row != null) { row.enabled = !hidden; rows++; }
			}
			BuildingHP hp = GetComponent<BuildingHP>();
			Debug.Log("[Mod3DynamicPlanet] CraterBed: " + gameObject.PrefabID().Name + " at cell " + Grid.PosToCell(this) + " "
				+ why + ": anim enabled " + (anim != null && anim.enabled) + ", selectable "
				+ (selectable != null && selectable.IsSelectable) + ", tower rows " + rows + (hidden ? " hidden" : " shown") + ", HP "
				+ (hp == null ? "none" : hp.HitPoints + "/" + hp.MaxHitPoints));
		}

		/// <summary>True when <paramref name="selected"/> is a module of a craft whose pad is a broken crater bed.</summary>
		internal static bool InCrater(GameObject selected)
		{
			if (selected == null) return false;
			RocketModuleCluster module = selected.GetComponent<RocketModuleCluster>();
			LaunchPad pad = module == null || module.CraftInterface == null ? null : module.CraftInterface.CurrentPad;
			if (pad == null || pad.GetComponent<CraterBed>() == null) return false;
			BuildingHP hp = pad.GetComponent<BuildingHP>();
			return hp != null && hp.IsBroken;
		}
	}

	/// <summary>
	/// No launch-path column over a crashed lander. The column is vanilla's clear-path-to-space preview: HabitatModuleSmall/MediumConfig add a
	/// RocketLaunchConditionVisualizer (HabitatModuleSmallConfig, HabitatModuleMediumConfig), and the
	/// camera's RocketLaunchConditionVisualizerEffect draws it in OnPostRender whenever the selected object is that
	/// module or any module of its craft (RocketLaunchConditionVisualizerEffect). A column with any solid cell
	/// between the module and the world top is Obstructed (HasClearPathToSpace:208-222) and is drawn in
	/// highlightColor2 (1, 0.32, 0) -- the red-orange column. The pad under the lander is a broken CraterBed, so
	/// the craft cannot launch and the preview has nothing to show. It comes back once the pad is repaired (ladder
	/// step), when CraterBed shows the pad again, because both read the same saved hit points.
	/// </summary>
	[HarmonyPatch(typeof(RocketLaunchConditionVisualizerEffect), "OnPostRender")]
	internal static class NoLaunchPathInCrater
	{
		private static bool Prefix()
		{
			return SelectTool.Instance == null || !CraterBed.InCrater(SelectTool.Instance.selected == null ? null
				: SelectTool.Instance.selected.gameObject);
		}
	}
}
