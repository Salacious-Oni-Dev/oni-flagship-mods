using HarmonyLib;
using KSerialization;
using OniFramework;
using System.Collections.Generic;
using UnityEngine;

namespace Mod6RocketInteriors
{
	/// <summary>
	/// The relaunch ladder's step, the engine repair. The crash landing leaves the lander's engine needing repair: an Operational
	/// flag that a launch condition reads, so the craft is not ready to launch while it is down. A duplicant standing on a
	/// Gantry's floor inside the engine's cells repairs it; no HP change (cluster modules are Invincible,
	/// BuildingTemplates).
	///
	/// One upstream point each:
	/// <list type="bullet">
	/// <item>Every cluster engine gets this component from BuildingTemplates.ExtendBuildingToRocketModuleCluster
	/// (BuildingTemplates), which every cluster module config calls after adding its RocketEngineCluster
	/// (HydrogenEngineClusterConfig). It is inert until armed.</item>
	/// <item>It is armed once, when the craft's engine deck is first stamped (RocketInteriors.OnDeckStamped, the hook
	/// NosePower uses for the landing charge). Only a registered habitat gets decks, and the lander is the only one.</item>
	/// <item>The launch condition is a RocketPrep module condition (RocketModule.AddModuleCondition, RocketModule),
	/// which CraftModuleInterface.CheckPreppedForLaunch and CheckReadyToLaunch evaluate (CraftModuleInterface),
	/// as FuelTank adds ConditionProperlyFueled (FuelTank).</item>
	/// <item>The repair is a vanilla Repair WorkChore (as Repairable) whose work cells are the open cells inside the
	/// engine that stand on a walkable Gantry floor (Grid.FakeFloor; Gantry makes it walkable only when
	/// extended, which needs it operational, Gantry). No Gantry floor, no chore.</item>
	/// </list>
	/// </summary>
	[SerializationConfig(MemberSerialization.OptIn)]
	public sealed class EngineRepair : Workable, ISim1000ms
	{
		public static readonly Operational.Flag RepairedFlag = new Operational.Flag("mod6_engine_repaired", Operational.Flag.Type.Functional);

		private const float WorkSeconds = 20f;

		/// <summary>Set once by the crash landing; a relanded or player-built engine is never armed again.</summary>
		[Serialize]
		public bool Armed;

		[Serialize]
		public bool NeedsRepair;

		private Chore chore;

		internal Chore Chore => chore;

		/// <summary>The cells a repairing duplicant may stand in, absolute; empty while there is no Gantry floor.</summary>
		internal readonly List<int> StandCells = new List<int>();

		protected override void OnPrefabInit()
		{
			base.OnPrefabInit();
			attributeConverter = Db.Get().AttributeConverters.ConstructionSpeed;
			skillExperienceSkillGroup = Db.Get().SkillGroups.Building.Id;
			multitoolContext = "build";
			multitoolHitEffectTag = EffectConfigs.BuildSplashId;
			showProgressBar = true;
			SetWorkTime(WorkSeconds);
		}

		protected override void OnSpawn()
		{
			base.OnSpawn();
			GetComponent<RocketModule>().AddModuleCondition(ProcessCondition.ProcessConditionType.RocketPrep, new ConditionEngineRepaired(this));
			Apply();
		}

		/// <summary>RocketInteriors.OnDeckStamped: the crash landing damages the engine, once per engine.</summary>
		internal static void DeckStamped(DeckInfo deck)
		{
			EngineRepair repair = deck == null || deck.Kind != DeckKind.Engine || deck.Module == null ? null
				: deck.Module.GetComponent<EngineRepair>();
			if (repair == null || repair.Armed)
			{
				return;
			}
			repair.Armed = true;
			repair.NeedsRepair = true;
			repair.Apply();
			Debug.Log("[Mod6RocketInteriors] ENGINE-REPAIR " + repair.GetComponent<KPrefabID>().PrefabTag.Name + " at cell "
				+ Grid.PosToCell(repair) + " needs repair after the landing");
		}

		internal bool Repaired => GetComponent<Operational>().GetFlag(RepairedFlag);

		private void Apply()
		{
			GetComponent<Operational>().SetFlag(RepairedFlag, !NeedsRepair);
		}

		public void Sim1000ms(float dt)
		{
			if (!NeedsRepair)
			{
				return;
			}
			FindStandCells();
			if (StandCells.Count == 0)
			{
				if (chore != null)
				{
					chore.Cancel("no Gantry floor at the engine");
					chore = null;
				}
				return;
			}
			if (chore == null)
			{
				int origin = Grid.PosToCell(this);
				Grid.CellToXY(origin, out int ox, out int oy);
				CellOffset[] offsets = new CellOffset[StandCells.Count];
				for (int i = 0; i < offsets.Length; i++)
				{
					Grid.CellToXY(StandCells[i], out int x, out int y);
					offsets[i] = new CellOffset(x - ox, y - oy);
				}
				SetOffsets(offsets);
				chore = new WorkChore<EngineRepair>(Db.Get().ChoreTypes.Repair, this, null, run_until_complete: true, null, null, null,
					allow_in_red_alert: true, null, ignore_schedule_block: false, only_when_operational: false);
				Debug.Log("[Mod6RocketInteriors] ENGINE-REPAIR chore at cell " + origin + ", " + offsets.Length + " Gantry floor cell(s)");
			}
		}

		private void FindStandCells()
		{
			StandCells.Clear();
			Extents ex = GetComponent<Building>().GetExtents();
			for (int y = ex.y; y < ex.y + ex.height; y++)
			{
				for (int x = ex.x; x < ex.x + ex.width; x++)
				{
					int c = Grid.XYToCell(x, y);
					int below = Grid.CellBelow(c);
					if (!Grid.IsValidCell(below) || Grid.Solid[c] || !Grid.FakeFloor[below])
					{
						continue;
					}
					GameObject g = Grid.Objects[below, (int)ObjectLayer.Gantry];
					Operational op = g == null ? null : g.GetComponent<Operational>();
					if (op != null && op.IsOperational)
					{
						StandCells.Add(c);
					}
				}
			}
		}

		protected override void OnCompleteWork(WorkerBase worker)
		{
			base.OnCompleteWork(worker);
			NeedsRepair = false;
			Apply();
			chore = null;
			Debug.Log("[Mod6RocketInteriors] ENGINE-REPAIR repaired at cell " + Grid.PosToCell(this) + " by " + worker.GetProperName());
		}
	}

	/// <summary>RocketPrep: Failure while the engine's repaired flag is down.</summary>
	internal sealed class ConditionEngineRepaired : ProcessCondition
	{
		private readonly EngineRepair repair;

		public ConditionEngineRepaired(EngineRepair repair)
		{
			this.repair = repair;
		}

		public override Status EvaluateCondition() => repair != null && !repair.Repaired ? Status.Failure : Status.Ready;

		public override bool ShowInUI() => true;

		public override string GetStatusMessage(Status status) => status == Status.Ready ? "Engine repaired" : "Engine needs repair";

		public override string GetStatusTooltip(Status status) => status == Status.Ready
			? "The engine is in working order."
			: "The landing damaged the engine. Build a Gantry beside it: a duplicant on the Gantry's floor repairs it.";
	}

	[HarmonyPatch(typeof(BuildingTemplates), nameof(BuildingTemplates.ExtendBuildingToRocketModuleCluster))]
	internal static class BuildingTemplates_ExtendBuildingToRocketModuleCluster_EngineRepair
	{
		private static void Postfix(GameObject template)
		{
			if (template != null && template.GetComponent<RocketEngineCluster>() != null)
			{
				template.AddOrGet<EngineRepair>();
			}
		}
	}
}
