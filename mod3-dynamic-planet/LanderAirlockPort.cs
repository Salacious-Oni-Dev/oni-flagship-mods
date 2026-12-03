using Klei;
using System.Collections.Generic;
using TUNING;
using UnityEngine;

namespace Mod3DynamicPlanet
{
	/// <summary>
	/// THE AIRLOCK'S WALL PORT (Mod3; "Short wall port (Recommended)", 
	/// CELL PLAN). The lander airlock runs Stationeers' Advanced Airlock board : its exterior
	/// vent at (-6,-3) empties the chamber's Mars air into its own pipe, and that pipe has to end outside. A Stationeers
	/// player runs it through the hull to an outside vent; this hull is welded and the landing template has no outside pipe
	/// (marsLander.yaml NO OUTSIDE VENTS), so the pipe ends here, in the hull cell (-7,-2) above the hatch.
	///
	/// What it is, part for part, all vanilla:
	/// - The hull fitting is <c>RocketInteriorGasInputPortConfig</c>'s (1x1 in the ring, solid, Bunker, not
	/// deconstructable, its kanim), with a plain <see cref="ConduitConsumer"/> into a 1 kg Storage in place of its
	/// <see cref="RocketConduitSender"/>: the module's one gas receiver is the vanilla port's partner already
	/// (RocketConduitSender.FindPartner pairs one per conduit type).
	/// - The Storage is let out as <see cref="HullExhaust"/> lets out the module's: the stock Gas Vent's test (Vent,
	/// GasVentConfig overpressure 2 kg, cell not solid), one pipe's 1 kg/s, Exhaust's own
	/// SimMessages.AddRemoveSubstance with the Storage's mass, temperature and germs. Nothing is created or deleted.
	/// - It lets out into the upper cell behind the hatch (<see cref="LanderHatchMirror.MirrorCells"/>), not into the
	/// Space cell beside the port: those two cells are the ones the hatch mirror mixes with the surface each second, so
	/// what goes out reaches Mars. A Space cell with no mirror would pile up gas for good.
	///
	/// While the hatch has no mirror cell (in flight, or the hull ring not yet stamped) the Storage holds what came in and
	/// the pipe backs up, as a vent on a blocked cell.
	/// </summary>
	public class LanderAirlockPortConfig : IBuildingConfig
	{
		public const string Id = "Mod3LanderAirlockPort";

		/// <summary>Template cell of the port, beside <see cref="LanderAirlock.ExteriorDoor"/>: two above the hatch's origin.</summary>
		internal static readonly Vector2I Cell = new Vector2I(-7, -2);

		public override string[] GetRequiredDlcIds()
		{
			return DlcManager.EXPANSION1;
		}

		public override BuildingDef CreateBuildingDef()
		{
			BuildingDef def = BuildingTemplates.CreateBuildingDef(Id, 1, 1, "rocket_interior_port_gas_in_kanim", 100, 30f,
				BUILDINGS.CONSTRUCTION_MASS_KG.TIER2, MATERIALS.REFINED_METALS, 9999f, BuildLocationRule.Tile,
				noise: NOISE_POLLUTION.NONE, decor: BUILDINGS.DECOR.BONUS.TIER0);
			def.DefaultAnimState = "gas_in";
			def.InputConduitType = ConduitType.Gas;
			def.UtilityInputOffset = new CellOffset(0, 0);
			def.Floodable = false;
			def.Entombable = false;
			def.Overheatable = false;
			def.UseStructureTemperature = false;
			def.Replaceable = false;
			def.Invincible = true;
			def.BaseTimeUntilRepair = -1f;
			def.AudioCategory = "Metal";
			def.SceneLayer = Grid.SceneLayer.TileMain;
			def.ShowInBuildMenu = false;
			return def;
		}

		public override void ConfigureBuildingTemplate(GameObject go, Tag prefab_tag)
		{
			GeneratedBuildings.MakeBuildingAlwaysOperational(go);
			BuildingConfigManager.Instance.IgnoreDefaultKComponent(typeof(RequiresFoundation), prefab_tag);
			go.AddOrGet<SimCellOccupier>().notifyOnMelt = true;
			go.AddOrGet<BuildingHP>().destroyOnDamaged = true;
			Storage storage = go.AddComponent<Storage>();
			storage.showInUI = false;
			storage.capacityKg = 1f;
			ConduitConsumer consumer = go.AddOrGet<ConduitConsumer>();
			consumer.conduitType = ConduitType.Gas;
			consumer.consumptionRate = LanderAirlockPort.GasKgPerSecond;
			consumer.capacityKG = storage.capacityKg;
			consumer.storage = storage;
			consumer.forceAlwaysSatisfied = true;
			// Any gas is right here (capacityTag GameTags.Any), so ConduitConsumer's wrong-element damage
			// (ConduitConsumer) never applies.
			consumer.wrongElementResult = ConduitConsumer.WrongElementResult.Store;
			go.AddOrGet<LanderAirlockPort>();
		}

		public override void DoPostConfigureComplete(GameObject go)
		{
			GeneratedBuildings.RemoveLoopingSounds(go);
			KPrefabID id = go.GetComponent<KPrefabID>();
			id.AddTag(GameTags.Bunker);
			id.AddTag(GameTags.FloorTiles);
			id.AddTag(GameTags.NoRocketRefund);
			go.AddOrGetDef<MakeBaseSolid.Def>().solidOffsets = new CellOffset[] { new CellOffset(0, 0) };
			go.GetComponent<KBatchedAnimController>().initialBlendParameters = 4;
			go.AddOrGet<BuildingCellVisualizer>();
			go.GetComponent<Deconstructable>().allowDeconstruction = false;
		}

		public override void DoPostConfigurePreview(BuildingDef def, GameObject go)
		{
			base.DoPostConfigurePreview(def, go);
			go.AddOrGet<BuildingCellVisualizer>();
		}

		public override void DoPostConfigureUnderConstruction(GameObject go)
		{
			base.DoPostConfigureUnderConstruction(go);
			go.AddOrGet<BuildingCellVisualizer>();
		}

		internal static void Install()
		{
			string prefix = "STRINGS.BUILDINGS.PREFABS." + Id.ToUpperInvariant() + ".";
			Strings.Add(prefix + "NAME", "Airlock Exhaust Port");
			Strings.Add(prefix + "DESC", "Where the airlock's outside vent lets the chamber's air out of the hull.");
			Strings.Add(prefix + "EFFECT",
				"Takes the gas piped to it and lets it out behind the lander's hatch, where it mixes with the air outside.");
		}
	}

	/// <summary>The port's release, once a second; see <see cref="LanderAirlockPortConfig"/>.</summary>
	internal sealed class LanderAirlockPort : KMonoBehaviour, ISim1000ms
	{
		/// <summary>Vent.overpressureMass of the stock Gas Vent (GasVentConfig).</summary>
		private const float GasLimitKg = 2f;

		/// <summary>One pipe's flow, ConduitFlow.MAX_GAS_MASS per second.</summary>
		internal const float GasKgPerSecond = 1f;

		private readonly Dictionary<SimHashes, float> vented = new Dictionary<SimHashes, float>();
		private Storage storage;
		private bool logged;
		private string state = "NotSpawned";

		/// <summary>Kilograms of one element let out since load, for the rig's ledger.</summary>
		internal float GetVentedMass(SimHashes element)
		{
			return vented.TryGetValue(element, out float kg) ? kg : 0f;
		}

		/// <summary>Why the port is or is not letting out, for the rig's log.</summary>
		internal string State => state;

		internal float StoredKg => storage == null ? 0f : storage.MassStored();

		protected override void OnSpawn()
		{
			base.OnSpawn();
			storage = GetComponent<Storage>();
			state = "Spawned";
		}

		public void Sim1000ms(float dt)
		{
			if (storage == null) return;
			state = Blocked(out int cell) ?? "Ready";
			if (state == "Ready") Release(cell, dt);
		}

		/// <summary>Null when the port may let out into <paramref name="cell"/>, else the reason.</summary>
		private string Blocked(out int cell)
		{
			cell = Grid.InvalidCell;
			int hatch = Grid.OffsetCell(Grid.PosToCell(this), 0, -2);
			GameObject door = Grid.IsValidCell(hatch) ? Grid.Objects[hatch, (int)ObjectLayer.Building] : null;
			if (door == null || door.PrefabID() != (Tag)LanderAirlockHatchConfig.Id) return "NoHatch";
			List<int> mirror = LanderHatchMirror.MirrorCells(hatch);
			if (mirror.Count == 0) return "NoMirror";
			// The upper of the two (MirrorCells adds dy 0 then 1): the one nearest the port.
			cell = mirror[mirror.Count - 1];
			if (Grid.Solid[cell]) return "Blocked";
			return Grid.Mass[cell] < GasLimitKg ? null : "OverPressure";
		}

		private void Release(int cell, float dt)
		{
			float budget = GasKgPerSecond * dt;
			for (int i = storage.items.Count - 1; i >= 0 && budget > 0f; i--)
			{
				GameObject item = storage.items[i];
				PrimaryElement pe = item != null ? item.GetComponent<PrimaryElement>() : null;
				if (pe == null || pe.Mass <= 0f || !pe.Element.IsGas) continue;
				SimHashes id = pe.ElementID;
				storage.ConsumeAndGetDisease(pe.Element.tag, Mathf.Min(budget, pe.Mass), out float kg,
					out SimUtil.DiseaseInfo germs, out float kelvin);
				if (!(kg > 0f)) continue;
				SimMessages.AddRemoveSubstance(cell, id, CellEventLogger.Instance.ExhaustSimUpdate, kg, kelvin, germs.idx,
					germs.count);
				budget -= kg;
				vented[id] = GetVentedMass(id) + kg;
				if (!logged)
				{
					logged = true;
					Debug.Log("[Mod3DynamicPlanet] AIRLOCK-PORT first release: " + kg.ToString("F4") + " kg " + id + " at "
						+ kelvin.ToString("F1") + " K behind the hatch, cell " + cell);
				}
			}
		}
	}
}
