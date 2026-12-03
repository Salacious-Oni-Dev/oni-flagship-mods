using System.Collections.Generic;
using TUNING;
using UnityEngine;

namespace Mod3DynamicPlanet
{
	/// <summary>
	/// The CO2 splitter. Piped Carbon Dioxide and power in,
	/// Oxygen into the room and solid Carbon into storage, mole for mole as the corresponding CarbonSequester in Stationeers
	/// (Pipes/CarbonSequester): 32 / 44.01 of each kilogram leaves as O2, the rest as C.
	///
	/// THE SHAPE IS THE ELECTROLYZER'S (ElectrolyzerConfig): a 2x2 building whose ConduitConsumer fills a
	/// storage that an ElementConverter empties, at a fixed rate while it is powered.
	///
	/// POWER. 160 W for 0.3 kg/s of CO2 is the Electrolyzer's own game factor (Mod 2's 960 W for 0.888 kg/s O2,
	/// about 16,500 times the real enthalpy) applied to CO2 -> C + O2 (393.5 kJ/mol): the carbon stage of the ladder. The draw becomes
	/// body heat through the framework's PowerHeat (ratio 1.0), so the def declares no self-heat or exhaust of its own.
	///
	/// TEMPERATURE. Every output floor is 0 and the recipe conserves mass, so with Mod 1 the framework's
	/// ConversionEnthalpy classifies it a PhysicalSeparation: the products carry the CO2's own heat,
	/// T_out = cp_CO2 T_in / (f_O2 cp_O2 + f_C cp_C), about 0.915 T_in. Without Mod 1 vanilla's line gives T_in.
	///
	/// THE CARBON STALLS, NEVER DELETES. It stays in the building's sealed storage. At <see cref="CarbonMaxKg"/> an
	/// operational flag stops the converter and an empty errand goes up, as the Desalinator does with its salt
	/// (Desalinator); a duplicant drops the carbon on the floor and the splitter starts again.
	/// </summary>
	public class CO2SplitterConfig : IBuildingConfig
	{
		internal const string Id = "Mod3CO2Splitter";

		internal const float Watts = 160f;
		internal const float CO2KgPerSecond = 0.3f;

		/// <summary>Mole for mole: the O2 share of a kilogram of CO2 (Klei's molar masses, O2 31.9988 / CO2 44.01).</summary>
		internal const float OxygenFraction = 31.9988f / 44.01f;

		internal const float OxygenKgPerSecond = CO2KgPerSecond * OxygenFraction;
		internal const float CarbonKgPerSecond = CO2KgPerSecond - OxygenKgPerSecond;

		/// <summary>About five cycles of carbon (0.0819 kg/s), the Desalinator's salt interval.</summary>
		internal const float CarbonMaxKg = 250f;

		internal const float CO2BufferKg = 2f;

		internal static readonly CellOffset EmissionOffset = new CellOffset(0, 1);

		public override BuildingDef CreateBuildingDef()
		{
			BuildingDef def = BuildingTemplates.CreateBuildingDef(Id, 2, 2, "electrolyzer_kanim", 30, 30f,
				BUILDINGS.CONSTRUCTION_MASS_KG.TIER3, MATERIALS.ALL_METALS, 800f, BuildLocationRule.OnFloor,
				BUILDINGS.DECOR.PENALTY.TIER1, NOISE_POLLUTION.NOISY.TIER3);
			def.RequiresPowerInput = true;
			def.PowerInputOffset = new CellOffset(1, 0);
			def.EnergyConsumptionWhenActive = Watts;
			// PowerHeat bills the whole draw to the body; a declared constant would bill it twice.
			def.ExhaustKilowattsWhenActive = 0f;
			def.SelfHeatKilowattsWhenActive = 0f;
			def.ViewMode = OverlayModes.Oxygen.ID;
			def.AudioCategory = "HollowMetal";
			def.InputConduitType = ConduitType.Gas;
			def.UtilityInputOffset = new CellOffset(0, 0);
			def.LogicInputPorts = LogicOperationalController.CreateSingleInputPortList(new CellOffset(1, 1));
			return def;
		}

		public override void ConfigureBuildingTemplate(GameObject go, Tag prefab_tag)
		{
			go.GetComponent<KPrefabID>().AddTag(RoomConstraints.ConstraintTags.IndustrialMachinery);
			Storage storage = go.AddOrGet<Storage>();
			storage.capacityKg = CarbonMaxKg + CO2BufferKg + 1f;
			storage.showInUI = true;
			storage.SetDefaultStoredItemModifiers(Storage.StandardInsulatedStorage);   // insulated, as the Electrolyzer's (ElectrolyzerConfig)
			ConduitConsumer consumer = go.AddOrGet<ConduitConsumer>();
			consumer.conduitType = ConduitType.Gas;
			consumer.consumptionRate = 1f;
			consumer.capacityKG = CO2BufferKg;
			consumer.capacityTag = ElementLoader.FindElementByHash(SimHashes.CarbonDioxide).tag;
			consumer.wrongElementResult = ConduitConsumer.WrongElementResult.Dump;
			ElementConverter converter = go.AddOrGet<ElementConverter>();
			converter.consumedElements = new ElementConverter.ConsumedElement[1]
			{
				new ElementConverter.ConsumedElement(new Tag("CarbonDioxide"), CO2KgPerSecond)
			};
			converter.outputElements = new ElementConverter.OutputElement[2]
			{
				new ElementConverter.OutputElement(OxygenKgPerSecond, SimHashes.Oxygen, 0f, useEntityTemperature: false,
					storeOutput: false, EmissionOffset.x, EmissionOffset.y),
				new ElementConverter.OutputElement(CarbonKgPerSecond, SimHashes.Carbon, 0f, useEntityTemperature: false,
					storeOutput: true)
			};
			go.AddOrGet<CO2SplitterEmpty>();
			go.AddOrGet<CO2SplitterCarbon>();
			Prioritizable.AddRef(go);
		}

		public override void DoPostConfigureComplete(GameObject go)
		{
			go.AddOrGet<LogicOperationalController>();
			go.AddOrGetDef<PoweredActiveController.Def>();
		}

		/// <summary>Strings and the build menu; called from Mod 3's OnLoad.</summary>
		internal static void Install()
		{
			string prefix = "STRINGS.BUILDINGS.PREFABS." + Id.ToUpperInvariant() + ".";
			Strings.Add(prefix + "NAME", "CO2 Splitter");
			Strings.Add(prefix + "DESC", "Splits piped Carbon Dioxide with electricity into Oxygen and Coal.");
			Strings.Add(prefix + "EFFECT",
				"Takes Carbon Dioxide from a gas pipe and splits it mole for mole: 0.218 kg/s of Oxygen into the room "
				+ "and 0.082 kg/s of Coal into its storage. The products carry the gas's own heat, so they leave a "
				+ "little colder than the feed. It stops when 250 kg of Coal has built up, until a duplicant empties it.");
			ModUtil.AddBuildingToPlanScreen(new HashedString("Oxygen"), Id);
		}
	}

	/// <summary>
	/// The carbon store's limit: at <see cref="CO2SplitterConfig.CarbonMaxKg"/> the converter stops and an empty
	/// errand goes up; when the carbon is gone the flag clears. The errand is not saved: a loaded splitter that is
	/// still full raises it again on its first check.
	///
	/// IT IS ALSO WHAT MAKES THE SPLITTER ACTIVE. The ElementConverter converts only while Operational is Active
	/// (ElementConverter.OperationalRequirement), and PoweredActiveController only animates from it
	/// (PoweredActiveController). In the Electrolyzer its own state machine sets Active: on once it is
	/// operational and HasEnoughMassToStartConverting, off when it cannot CanConvertAtAll (Electrolyzer).
	/// The same rule runs here, on every operational or storage change and each second; Operational itself drops
	/// Active the moment any requirement fails (Operational). LanderScrubber owns pressure control through the chip and the On switch.
	/// </summary>
	public class CO2SplitterCarbon : KMonoBehaviour, ISim1000ms
	{
		private static readonly Operational.Flag NotFullFlag =
			new Operational.Flag("mod3CO2SplitterNotFull", Operational.Flag.Type.Requirement);

		[MyCmpGet]
		private Storage storage;

		[MyCmpGet]
		private Operational operational;

		[MyCmpGet]
		private CO2SplitterEmpty workable;

		[MyCmpGet]
		private ElementConverter converter;

		private Chore emptyChore;

		/// <summary>For the R-O2 rig: kilograms of carbon dropped by the empty errand.</summary>
		internal static float EmptiedKg;

		internal bool Full
		{
			get { return CarbonKg() >= CO2SplitterConfig.CarbonMaxKg; }
		}

		internal Chore EmptyChore
		{
			get { return emptyChore; }
		}

		internal float CarbonKg()
		{
			return storage.GetMassAvailable(SimHashes.Carbon);
		}

		protected override void OnSpawn()
		{
			base.OnSpawn();
			Subscribe((int)GameHashes.OperationalChanged, OnChanged);
			Subscribe((int)GameHashes.OnStorageChange, OnChanged);
			Refresh();
		}

		private void OnChanged(object data)
		{
			Refresh();
		}

		public void Sim1000ms(float dt)
		{
			Refresh();
		}

		internal void Refresh()
		{
			bool full = Full;
			operational.SetFlag(NotFullFlag, !full);
			operational.SetActive(operational.IsOperational && (operational.IsActive
				? converter.CanConvertAtAll() : converter.HasEnoughMassToStartConverting()));
			if (full && emptyChore == null)
			{
				emptyChore = new WorkChore<CO2SplitterEmpty>(Db.Get().ChoreTypes.EmptyStorage, workable,
					on_complete: OnEmptyComplete, only_when_operational: false);
			}
		}

		private void OnEmptyComplete(Chore chore)
		{
			emptyChore = null;
			Tag carbon = GameTagExtensions.Create(SimHashes.Carbon);
			foreach (GameObject item in new List<GameObject>(storage.items))
			{
				if (item != null && item.HasTag(carbon))
				{
					EmptiedKg += item.GetComponent<PrimaryElement>().Mass;
					storage.Drop(item);
				}
			}
			Refresh();
		}

		protected override void OnCleanUp()
		{
			if (emptyChore != null)
			{
				emptyChore.Cancel("CO2 splitter removed");
				emptyChore = null;
			}
			base.OnCleanUp();
		}
	}

	/// <summary>The empty errand's work: vanilla's DropAllWorkable timing and anims (DropAllWorkable).</summary>
	public class CO2SplitterEmpty : Workable
	{
		protected override void OnPrefabInit()
		{
			base.OnPrefabInit();
			SetOffsetTable(OffsetGroups.InvertedStandardTable);
			workerStatusItem = Db.Get().DuplicantStatusItems.Emptying;
			attributeConverter = Db.Get().AttributeConverters.TidyingSpeed;
			attributeExperienceMultiplier = DUPLICANTSTATS.ATTRIBUTE_LEVELING.PART_DAY_EXPERIENCE;
			synchronizeAnims = false;
			SetWorkTime(30f);
		}
	}
}
