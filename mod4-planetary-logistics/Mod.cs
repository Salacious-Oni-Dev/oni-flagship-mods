using System;
using System.Collections.Generic;
using HarmonyLib;
using KMod;
using OniFramework.Logistics;

namespace Mod4PlanetaryLogistics
{
	/// <summary>
	/// Planetary Logistics adds rocket trade with supply depots on the Mars cluster map. It requires
	/// Mod 3 and Spaced Out.
	/// </summary>
	public class Mod : UserMod2
	{
		internal const string DepotId = "MarsDepot";

		// The depot exchanges 2 kg of liquid CO2 for 1 kg of water, starts with 5000 kg of water and
		// replenishes 100 kg per cycle. Trades start at 1 kg and are limited by available stock and cargo
		// capacity.
		internal const float Ratio = 0.5f;
		internal const float SeedWaterKg = 5000f;
		internal const float WaterPerCycleKg = 100f;
		internal const float MinLotKg = 1f;
		internal const float WaterK = 293.15f;

		// The depot sells Sleet Wheat Grain, the seed identified by ColdWheatConfig.SEED_ID, for 50 kg of
		// liquid CO2 per seed. The minimum purchase is one seed, initial stock is 16 and stock does not
		// replenish, so the colony must grow further seeds after the first harvest. The framework carries
		// prefab cargo as whole units in Solid Cargo Bays.
		internal const string SeedId = "ColdWheatSeed";
		internal const float SeedRatio = 0.02f;
		internal const float SeedMinLotKg = 50f;
		internal const float SeedStock = 16f;
		internal const float SeedK = 293.15f;

		// Living cargo is delivered when an exchange commits. Each duplicant trade delivers one bionic
		// duplicant into the craft habitat for 1000 kg of liquid CO2; initial stock is three. This trade
		// requires DLC3 and is unavailable when that DLC is inactive. Hatch eggs travel as individual
		// objects in the Solid Cargo Bay for 100 kg of liquid CO2 each, with four initially in stock.
		// Neither stock replenishes. Hatch diet compatibility with Mars resources is unverified.
		internal static readonly string DupeId = BionicMinionConfig.ID;
		internal const float DupePriceKg = 1000f;
		internal const float DupeStock = 3f;
		internal const string EggId = HatchConfig.EGG_ID;
		internal const float EggRatio = 0.01f;
		internal const float EggMinLotKg = 100f;
		internal const float EggStock = 4f;
		internal const float LivingK = 310.15f;

		// Mars has no local Ethanol source, but its Hand Sanitizer consumes Ethanol; see Mod 3
		// SanitizerAlcohol.cs. The depot sells 1 kg for 10 kg of liquid CO2, with a minimum purchase of
		// 10 kg and initial stock of 200 kg. Stock does not replenish. The Ethanol is supplied at 293.15
		// K, between its 159 K melting point and 351 K boiling point.
		internal const float EthanolRatio = 0.1f;
		internal const float EthanolMinLotKg = 10f;
		internal const float EthanolStock = 200f;
		internal const float EthanolK = 293.15f;

		/// <summary>
		/// Mod 3's Mars world: its worldgen path, which is <c>WorldContainer.worldName</c> for every
		/// world generated from it (mod3-dynamic-planet/Mars.cs <c>Mars.WorldName</c>; the mods do
		/// not reference each other, so the string is repeated here).
		/// </summary>
		internal const string MarsWorldName = "worlds/Mars";

		public override void OnLoad(Harmony harmony)
		{

			// PartnerProfile.Applies restricts depots to clusters containing Mars.
			// LogisticsNodes.DeclareProfile, BarterRow and LogisticsSystem.Install provide trade
			// declarations and execution; LandedRockets.AssembleOn creates the test craft. Prefab and
			// living-cargo support deliver seeds, eggs and duplicants.
			OniFramework.FrameworkVersion.Require(0, 3, "Mod4PlanetaryLogistics");
			// Library: GameEvents.GameSpawned and
			// RocketInteriors.ClustercraftPrefabCreated, which replace this mod's two Harmony patches.
			// Library: PatchTable.Register(assembly, harmony) and PatchTable.Declare.
			OniFramework.LibraryVersion.Require(1, 4, "Mod4PlanetaryLogistics");
			// The patch table applies this assembly's HarmonyPatch classes under the mod's Harmony id so
			// crash reports can identify the responsible mod. Register it after framework compatibility
			// checks. Missing targets are logged and skipped so later patches can still be installed.
			OniFramework.PatchTable.Register(assembly, harmony);
			ClustercraftConfig_CreatePrefab.Hook();

			// The save component (a SaveGame.OnPrefabInit postfix) and nothing else. The map entity's
			// prefab is found by ONI's own entity scan.
			LogisticsSystem.Install(harmony);

			LogisticsNodes.DeclareProfile(Depot(DepotId, "Supply Depot", 3, 7, WaterPerCycleKg, true));
		}

		/// <summary>Depots require a Mars world; other clusters receive none.</summary>
		internal static bool ClusterHasMars()
		{
			if (ClusterManager.Instance == null)
			{
				return false;
			}
			foreach (WorldContainer world in ClusterManager.Instance.WorldContainers)
			{
				if (world != null && world.worldName == MarsWorldName)
				{
					return true;
				}
			}
			return false;
		}

		internal static BarterRow Row()
		{
			return new BarterRow(CargoKey.Of(SimHashes.LiquidCarbonDioxide), CargoKey.Of(SimHashes.Water),
				Ratio, MinLotKg, float.PositiveInfinity);
		}

		internal static BarterRow SeedRow()
		{
			return new BarterRow(CargoKey.Of(SimHashes.LiquidCarbonDioxide), Prefab(SeedId),
				SeedRatio, SeedMinLotKg, float.PositiveInfinity);
		}

		internal static BarterRow DupeRow()
		{
			return new BarterRow(CargoKey.Of(SimHashes.LiquidCarbonDioxide), Prefab(DupeId),
				1f / DupePriceKg, DupePriceKg, DupePriceKg);
		}

		internal static BarterRow EggRow()
		{
			return new BarterRow(CargoKey.Of(SimHashes.LiquidCarbonDioxide), Prefab(EggId),
				EggRatio, EggMinLotKg, float.PositiveInfinity);
		}

		internal static BarterRow EthanolRow()
		{
			return new BarterRow(CargoKey.Of(SimHashes.LiquidCarbonDioxide), CargoKey.Of(SimHashes.Ethanol),
				EthanolRatio, EthanolMinLotKg, float.PositiveInfinity);
		}

		/// <summary>
		/// Build a prefab cargo key without CargoKey.Of(Tag). That overload queries ElementLoader, whose
		/// element table is not initialized during OnLoad. Querying it here would prevent the depot
		/// declaration and stop the mod from loading.
		/// </summary>
		private static CargoKey Prefab(string id)
		{
			return new CargoKey(new Tag(id), false);
		}

		private static PartnerProfile Depot(string id, string name, int minRing, int maxRing, float waterPerCycleKg,
			bool seeds)
		{
			List<CargoLine> production = new List<CargoLine>();
			if (waterPerCycleKg > 0f)
			{
				production.Add(new CargoLine(CargoKey.Of(SimHashes.Water), waterPerCycleKg, WaterK, byte.MaxValue, 0));
			}
			List<CargoLine> stock = new List<CargoLine>
			{
				new CargoLine(CargoKey.Of(SimHashes.Water), SeedWaterKg, WaterK, byte.MaxValue, 0),
			};
			List<BarterRow> rows = new List<BarterRow> { Row() };
			if (seeds)
			{
				stock.Add(new CargoLine(Prefab(SeedId), SeedStock, SeedK, byte.MaxValue, 0));
				rows.Add(SeedRow());
				stock.Add(new CargoLine(Prefab(DupeId), DupeStock, LivingK, byte.MaxValue, 0));
				rows.Add(DupeRow());
				stock.Add(new CargoLine(Prefab(EggId), EggStock, LivingK, byte.MaxValue, 0));
				rows.Add(EggRow());
				stock.Add(new CargoLine(CargoKey.Of(SimHashes.Ethanol), EthanolStock, EthanolK, byte.MaxValue, 0));
				rows.Add(EthanolRow());
			}
			return new PartnerProfile
			{
				Id = id,
				DisplayName = name,
				MinRing = minRing,
				MaxRing = maxRing,
				SeedStock = stock,
				ProductionPerCycle = production,
				Barter = new BarterTable(rows),
				Applies = ClusterHasMars,
			};
		}
	}
}
