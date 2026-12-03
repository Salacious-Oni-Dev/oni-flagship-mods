using System.Collections.Generic;
using HarmonyLib;
using KSerialization;
using OniFramework;
using TUNING;
using UnityEngine;

namespace Mod6RocketInteriors
{
	/// <summary>
	/// The lander RTG is a loose fuel cell that can be carried between a welded dock in the nose and a
	/// player-built cradle outdoors. Both holders use RtgGenerator and single-slot Storage. Each cell
	/// supplies ElectricW continuously without depletion. The unshielded cell emits 120 rads over radius
	/// five; the dock shields it. At 5.5 percent electrical efficiency, thermal output is ElectricW
	/// divided by 0.055. A generating holder receives the thermal output minus electrical power; an unheld
	/// cell releases its full thermal output into its host cell. The dock directs heat outside the hull.
	/// Mod 3 welds it through LanderWeld; the cradle is available in the Power menu, uses Lander Alloy and
	/// needs no research. The two mods communicate by prefab name without assembly references.
	/// </summary>
	internal static class Rtg
	{
		/// <summary>
		/// Each fuel cell supplies 740 W. With the Manual Generator it can support the cabin through the night
		/// without reaching the 25 percent load-shedding threshold. Electrical efficiency is 5.5 percent, giving
		/// about 13.5 kW of waste heat per cell.
		/// </summary>
		internal const float ElectricW = 740f;
		/// <summary>MMRTG 110 We / 2000 Wt (NASA fact sheet).</summary>
		internal const float Efficiency = 0.055f;
		internal const float ThermalW = ElectricW / Efficiency;
		internal const float Rads = 120f;
		internal const short RadiusCells = 5;
		internal const float CellKg = 20f;
		/// <summary>ModifyEnergy's ceiling, the one vanilla structure heat uses (StructureTemperatureComponents).</summary>
		internal const float MaxKelvin = 10000f;
		internal const string LanderAlloyId = "LanderAlloy";
		// The player-built cradle also takes Mod 3's hab-kit
		// Titanium Alloy, the one metal a Mars crew owns; '&' is the vanilla alternative-material form
		// (MATERIALS, MaterialSelector). A string id, so Mod 6 still references no other mod. The dock
		// stays Lander Alloy only.
		internal const string CradleMaterials = LanderAlloyId + "&TitaniumAlloy";
		private const string LanderWeldType = "Mod3DynamicPlanet.LanderWeld";

		internal static readonly Tag CellTag = new Tag(RtgCellConfig.Id);

		internal static void Install()
		{
			RtgCellConfig.Install();
			RtgDockConfig.Install();
			RtgCradleConfig.Install();
		}

		/// <summary>Mod 3's weld on a lander part, added by type name; null (and no weld) without Mod 3.</summary>
		internal static void AddLanderWeld(GameObject go)
		{
			System.Type weld = AccessTools.TypeByName(LanderWeldType);
			if (weld != null && go.GetComponent(weld) == null)
			{
				go.AddComponent(weld);
			}
		}
	}

	/// <summary>The cell: a loose 20 kg item of Enriched Uranium with a vanilla RadiationEmitter.</summary>
	public class RtgCellConfig : IEntityConfig, IHasDlcRestrictions
	{
		public const string Id = "Mod6RtgCell";
		private const string Name = "RTG Cell";
		private static readonly string Desc = "A sealed radioisotope heat source. It gives off "
			+ (Rtg.ThermalW / 1000f).ToString("F1") + " kW of heat for as long as it exists, and radiation everywhere except in "
			+ "the lander's shielded RTG dock.";

		internal static void Install()
		{
			Strings.Add("STRINGS.ITEMS.INDUSTRIAL_PRODUCTS." + Id.ToUpperInvariant() + ".NAME", Name);
			Strings.Add("STRINGS.ITEMS.INDUSTRIAL_PRODUCTS." + Id.ToUpperInvariant() + ".DESC", Desc);
		}

		// DRAFT ART: the Vacillator charge stands in until the art pass.
		public GameObject CreatePrefab()
		{
			GameObject go = EntityTemplates.CreateLooseEntity(Id, Name, Desc, Rtg.CellKg, true,
				Assets.GetAnim("vacillator_charge_kanim"), "object", Grid.SceneLayer.Ore, EntityTemplates.CollisionShape.RECTANGLE,
				0.5f, 0.8f, true, 0, SimHashes.EnrichedUranium, new List<Tag> { GameTags.IndustrialProduct });
			RadiationEmitter emitter = go.AddOrGet<RadiationEmitter>();
			emitter.emitType = RadiationEmitter.RadiationEmitterType.Constant;
			emitter.radiusProportionalToRads = false;
			emitter.emitRadiusX = Rtg.RadiusCells;
			emitter.emitRadiusY = Rtg.RadiusCells;
			emitter.emitRads = Rtg.Rads;
			emitter.emissionOffset = Vector3.zero;
			go.AddOrGet<RtgCell>();
			go.AddOrGet<OccupyArea>().SetCellOffsets(EntityTemplates.GenerateOffsets(1, 1));
			go.AddOrGet<DecorProvider>().SetValues(DECOR.PENALTY.TIER0);
			return go;
		}

		public void OnPrefabInit(GameObject inst)
		{
		}

		public void OnSpawn(GameObject inst)
		{
		}

		// net48 has no default interface methods, so the obsolete member is spelt out; null defers to IHasDlcRestrictions.
		public string[] GetDlcIds() => null;

		// RadiationEmitter is Spaced Out's.
		public string[] GetRequiredDlcIds() => DlcManager.EXPANSION1;

		public string[] GetForbiddenDlcIds() => null;

		public string[] GetAnyRequiredDlcIds() => null;
	}

	/// <summary>
	/// Where the cell is, each 200 ms: its host is the Storage holding it (a holder building, a duplicant carrying it, a
	/// bin) or its own cell when loose. The dose is 0 only in a shielded holder (technical contract; vanilla's Electrobank
	/// switches emitRads the same way, Electrobank). Outside a generating holder it heats its host cell by the
	/// full thermal output; a generating holder bills the heat itself (<see cref="RtgGenerator"/>).
	/// </summary>
	public sealed class RtgCell : KMonoBehaviour, ISim200ms
	{
		[MyCmpReq] private Pickupable pickupable;
		[MyCmpReq] private RadiationEmitter emitter;

		private int lastCell = Grid.InvalidCell;
		private float lastRads = -1f;

		/// <summary>For the rigs: the last host cell and dose.</summary>
		public int HostCell => lastCell;
		public float EmittedRads => lastRads;

		internal RtgGenerator Holder
		{
			get
			{
				Storage storage = pickupable.storage;
				return storage == null ? null : storage.GetComponent<RtgGenerator>();
			}
		}

		protected override void OnSpawn()
		{
			base.OnSpawn();
			UpdateEmitter();
		}

		public void Sim200ms(float dt)
		{
			UpdateEmitter();
			RtgGenerator holder = Holder;
			if (holder != null && holder.Generating)
			{
				return;
			}
			if (Grid.IsValidCell(lastCell))
			{
				SimMessages.ModifyEnergy(lastCell, Rtg.ThermalW * dt / 1000f, Rtg.MaxKelvin, SimMessages.EnergySourceID.HeatBulb);
			}
		}

		private void UpdateEmitter()
		{
			Storage storage = pickupable.storage;
			int cell = storage != null ? Grid.PosToCell(storage) : Grid.PosToCell(this);
			RtgGenerator holder = Holder;
			float rads = holder != null && holder.Shielded ? 0f : Rtg.Rads;
			if (cell == lastCell && rads == lastRads)
			{
				return;
			}
			lastCell = cell;
			lastRads = rads;
			// A stored item keeps the position it was stored at (Storage), so the emission follows the host.
			emitter.emissionOffset = Grid.IsValidCell(cell)
				? Grid.CellToPosCCC(cell, Grid.SceneLayer.Ore) - transform.GetPosition()
				: Vector3.zero;
			emitter.emitRads = rads;
			emitter.Refresh();
		}
	}

	/// <summary>
	/// The holder: a vanilla Generator that makes <see cref="Rtg.ElectricW"/> while it holds a cell and is operational
	/// (the SolarPanel pattern, SolarPanel), and bills the cell's heat less the power it made to its own
	/// structure temperature (SteamTurbine's self-heat path, SteamTurbine). The cell goes in by vanilla
	/// ManualDeliveryKG (pausable) and comes out by vanilla Empty Storage (DropAllWorkable); emptying it pauses the
	/// delivery, so the cell stays out until the player resumes it.
	///
	/// FINS OUTSIDE THE HULL (Mod6, "Fins outside the hull (Recommended)"). Billed to the dock
	/// itself, 12.7 kW of waste heat at 740 W would have no way out of the cabin: its heater is 120-240 W (Mod 3
	/// HonestHeater) and radiators are HEAT-MANAGEMENT-SCOPE, so the cabin would climb ~100 K a cycle. As Curiosity's
	/// MMRTG sheds through fins on the outside of the rover, the dock bills its waste heat to the body of the module that
	/// holds its deck (<see cref="DeckInfo.Module"/>, a building in the planet's world, the hull's outside), which loses
	/// it to Mars by conduction and by fw Radiation (Mod 1 installs it on every building, emissivity 1, footprint area,
	/// the planet's sink temperature). Steady state on the 5 x 2 Oxidizer Tank at 12.7 kW and emissivity 1: about 395 K,
	/// near the MMRTG's own fin temperature. With no such module (a dock outside a craft, a craft whose module has no
	/// cell) the heat stays on the dock, as before. The cradle stands outside already and keeps its own heat.
	/// </summary>
	[SerializationConfig(MemberSerialization.OptIn)]
	public class RtgGenerator : Generator
	{
		[SerializeField] public bool Shielded;
		/// <summary>The dock lands with its cell; the cradle starts empty.</summary>
		[SerializeField] public bool StartsLoaded;
		/// <summary>The dock: waste heat goes to the outer module's body (the fins), not to the dock.</summary>
		[SerializeField] public bool FinsOutside;

		[Serialize] private bool loaded;

		private const string HeatSource = "RTG Cell";

		[MyCmpReq] private Storage storage;
		[MyCmpGet] private ManualDeliveryKG delivery;

		private HandleVector<int>.Handle structureTemperature;
		private bool held;
		private GameObject fins;
		private HandleVector<int>.Handle finsTemperature = HandleVector<int>.InvalidHandle;
		private float finsRetryAt;

		/// <summary>For the rigs: the body that took the waste heat last tick (the outer module, or this holder).</summary>
		public GameObject HeatBody { get; private set; }

		private static readonly System.Reflection.MethodInfo PauseDelivery = AccessTools.Method(typeof(ManualDeliveryKG), "OnPause");

		/// <summary>True while it holds a cell and makes power this tick.</summary>
		public bool Generating { get; private set; }

		protected override void OnSpawn()
		{
			base.OnSpawn();
			structureTemperature = GameComps.StructureTemperatures.GetHandle(gameObject);
			Subscribe((int)GameHashes.OnStorageChange, OnStorageChange);
			if (StartsLoaded && !loaded && Cell() == null)
			{
				GameObject cell = Util.KInstantiate(Assets.GetPrefab(Rtg.CellTag), transform.GetPosition());
				cell.SetActive(true);
				storage.Store(cell, hide_popups: true);
			}
			loaded = true;
			held = Cell() != null;
		}

		private RtgCell Cell()
		{
			foreach (GameObject item in storage.items)
			{
				RtgCell cell = item == null ? null : item.GetComponent<RtgCell>();
				if (cell != null)
				{
					return cell;
				}
			}
			return null;
		}

		private void OnStorageChange(object data)
		{
			bool now = Cell() != null;
			if (held && !now && delivery != null && !delivery.IsPaused && PauseDelivery != null)
			{
				PauseDelivery.Invoke(delivery, null);
			}
			held = now;
		}

		public override void EnergySim200ms(float dt)
		{
			base.EnergySim200ms(dt);
			operational.SetFlag(wireConnectedFlag, CircuitID != ushort.MaxValue);
			bool hasCell = Cell() != null;
			operational.SetActive(hasCell && operational.IsOperational);
			Generating = hasCell && operational.IsActive;
			if (!Generating)
			{
				return;
			}
			float electricJ = WattageRating * dt;
			GenerateJoules(electricJ);
			GameComps.StructureTemperatures.ProduceEnergy(HeatTarget(), (Rtg.ThermalW * dt - electricJ) / 1000f,
				HeatSource, dt);
		}

		/// <summary>The fins' body when <see cref="FinsOutside"/> and the outer module stands in a cell, else this holder.</summary>
		private HandleVector<int>.Handle HeatTarget()
		{
			if (FinsOutside && fins == null && Time.time >= finsRetryAt)
			{
				// A lookup walks the craft's decks; with no module found, try again in 5 s rather than every tick.
				finsRetryAt = Time.time + 5f;
				fins = OuterModule();
				finsTemperature = fins == null ? HandleVector<int>.InvalidHandle : GameComps.StructureTemperatures.GetHandle(fins);
			}
			if (FinsOutside && fins != null && finsTemperature.IsValid() && Grid.IsValidCell(Grid.PosToCell(fins)))
			{
				HeatBody = fins;
				return finsTemperature;
			}
			HeatBody = gameObject;
			return structureTemperature;
		}

		/// <summary>The module whose deck holds this dock: a building in the planet's world, outside the hull.</summary>
		private GameObject OuterModule()
		{
			WorldContainer world = this.GetMyWorld();
			Clustercraft craft = world == null ? null : world.GetComponent<Clustercraft>();
			if (craft == null)
			{
				return null;
			}
			Grid.CellToXY(Grid.PosToCell(this), out int x, out int y);
			foreach (DeckInfo deck in RocketInteriors.GetDecks(craft))
			{
				if (deck.Module != null && deck.Cells.Contains(new Vector2Int(x, y)))
				{
					return deck.Module.gameObject;
				}
			}
			return null;
		}
	}

	/// <summary>The dock: in the lander's nose, Lander Alloy, welded, shielded, lands with its cell; not in the menu.</summary>
	public class RtgDockConfig : IBuildingConfig
	{
		public const string Id = "Mod6RtgDock";

		internal static void Install()
		{
			string prefix = "STRINGS.BUILDINGS.PREFABS." + Id.ToUpperInvariant() + ".";
			Strings.Add(prefix + "NAME", "RTG Dock");
			Strings.Add(prefix + "DESC", "The lander's shielded radioisotope generator slot.");
			Strings.Add(prefix + "EFFECT",
				"Makes " + Rtg.ElectricW.ToString("F0") + " W from the RTG Cell it holds, and blocks the cell's radiation. Its "
				+ "fins pass the cell's heat to the lander's outer hull, which sheds it to the planet. "
				+ "Empty it to carry the cell outside; out of the dock it is radioactive.");
		}

		public override string[] GetRequiredDlcIds() => DlcManager.EXPANSION1;

		public override BuildingDef CreateBuildingDef() => RtgHolders.Def(Id, false);

		public override void ConfigureBuildingTemplate(GameObject go, Tag prefab_tag) => RtgHolders.Template(go);

		public override void DoPostConfigureComplete(GameObject go)
		{
			RtgGenerator generator = RtgHolders.Complete(go);
			generator.Shielded = true;
			generator.StartsLoaded = true;
			generator.FinsOutside = true;
			Rtg.AddLanderWeld(go);
		}
	}

	/// <summary>The cradle: the same generator outside the lander, unshielded, built from Lander Alloy only.</summary>
	public class RtgCradleConfig : IBuildingConfig
	{
		public const string Id = "Mod6RtgCradle";

		internal static void Install()
		{
			string prefix = "STRINGS.BUILDINGS.PREFABS." + Id.ToUpperInvariant() + ".";
			Strings.Add(prefix + "NAME", "RTG Cradle");
			Strings.Add(prefix + "DESC", "An open mount for the lander's RTG Cell.");
			Strings.Add(prefix + "EFFECT",
				"Makes " + Rtg.ElectricW.ToString("F0") + " W from an RTG Cell a duplicant brings to it. It does not shield the cell: everything near it "
				+ "takes the cell's radiation, and the cell's heat warms it.");
			ModUtil.AddBuildingToPlanScreen(new HashedString("Power"), Id);
		}

		public override string[] GetRequiredDlcIds() => DlcManager.EXPANSION1;

		public override BuildingDef CreateBuildingDef() => RtgHolders.Def(Id, true);

		public override void ConfigureBuildingTemplate(GameObject go, Tag prefab_tag) => RtgHolders.Template(go);

		public override void DoPostConfigureComplete(GameObject go)
		{
			RtgHolders.Complete(go);
		}
	}

	/// <summary>The parts the dock and the cradle share.</summary>
	internal static class RtgHolders
	{
		// DRAFT ART: the Manual Generator's 2x2 kanim.
		internal static BuildingDef Def(string id, bool inMenu)
		{
			BuildingDef def = BuildingTemplates.CreateBuildingDef(id, 2, 2, "generatormanual_kanim", 30, 60f,
				new[] { BUILDINGS.CONSTRUCTION_MASS_KG.TIER3[0] }, new[] { inMenu ? Rtg.CradleMaterials : Rtg.LanderAlloyId }, 1600f,
				BuildLocationRule.OnFloor, BUILDINGS.DECOR.NONE, NOISE_POLLUTION.NONE);
			def.GeneratorWattageRating = Rtg.ElectricW;
			def.GeneratorBaseCapacity = def.GeneratorWattageRating;
			def.RequiresPowerOutput = true;
			def.PowerOutputOffset = new CellOffset(0, 0);
			def.ViewMode = OverlayModes.Power.ID;
			def.AudioCategory = "Metal";
			def.Floodable = false;
			def.Overheatable = false;
			def.ShowInBuildMenu = inMenu;
			def.AddSearchTerms(STRINGS.SEARCH_TERMS.POWER);
			def.AddSearchTerms(STRINGS.SEARCH_TERMS.GENERATOR);
			return def;
		}

		internal static void Template(GameObject go)
		{
			go.GetComponent<KPrefabID>().AddTag(RoomConstraints.ConstraintTags.GeneratorType);
			Prioritizable.AddRef(go);
			Storage storage = go.AddOrGet<Storage>();
			storage.capacityKg = Rtg.CellKg;
			storage.showInUI = true;
			storage.storageFilters = new List<Tag> { Rtg.CellTag };
			storage.SetDefaultStoredItemModifiers(Storage.StandardSealedStorage);
			ManualDeliveryKG delivery = go.AddOrGet<ManualDeliveryKG>();
			delivery.SetStorage(storage);
			delivery.RequestedItemTag = Rtg.CellTag;
			delivery.capacity = Rtg.CellKg;
			delivery.refillMass = Rtg.CellKg;
			delivery.MinimumMass = Rtg.CellKg;
			delivery.RoundFetchAmountToInt = true;
			delivery.allowPause = true;
			delivery.choreTypeIDHash = Db.Get().ChoreTypes.PowerFetch.IdHash;
			go.AddOrGet<DropAllWorkable>();
		}

		internal static RtgGenerator Complete(GameObject go)
		{
			go.AddOrGet<LoopingSounds>();
			RtgGenerator generator = go.AddOrGet<RtgGenerator>();
			generator.powerDistributionOrder = 10;
			go.GetComponent<KBatchedAnimController>().initialAnim = "off";
			return generator;
		}
	}
}
