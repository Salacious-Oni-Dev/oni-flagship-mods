using System.Collections.Generic;
using HarmonyLib;
using KMod;
using OniFramework;
using UnityEngine;

namespace Mod6RocketInteriors
{
	/// <summary>
	/// Flagship 2, Mod 6 -- Rocket Interiors, the Mars mod's companion.
	///
	/// The whole rocket is walkable: every module gets a deck inside the craft's one interior world,
	/// and the decks join through the habitat's floor and roof by a ladder and horizontal hatches. The
	/// composer is <see cref="RocketInteriors"/> in OniFramework.Library, which a third-party mod calls
	/// the same way; this mod supplies the buildings (Rocket Hatch, deck tile, tank view) and the decks
	/// for each vanilla module.
	///
	/// <b> IS THE LANDER.</b> Only habitats registered with <see cref="RocketInteriors.RegisterHabitat"/>
	/// get decks, and registers one: Mod 3's Mars lander cabin, whose centre ladder (x = 1, floor to
	/// roof) is the shaft the hatches sit on. Every other craft keeps the stock interior until gives
	/// the vanilla habitats a ladder column of their own.
	/// </summary>
	public class Mod : UserMod2
	{
		/// <summary>Mod 3's lander cabin (mod3-dynamic-planet/MarsRocket.cs <c>InteriorTemplate</c>); the mods do not reference each other.</summary>
		internal const string LanderInterior = "interiors/marsLanderInterior";

		/// <summary>The lander's shaft column: its LadderFast at x = 1, where the one-tile floor and roof hatches sit.</summary>
		internal const int LanderHatchX = 1;

		public override void OnLoad(Harmony harmony)
		{

			// The framework supplies simulation zones, camera clamping, stored-content queries,
			// exterior fog fitting, shaft wiring, one-tile hatches and the lifecycle events used below.
			OniFramework.FrameworkVersion.Require(0, 3, "Mod6RocketInteriors");
			// Library: PatchTable.Register(assembly, harmony) and PatchTable.Declare.
			// Library: RocketInteriors.AirlockBaysBelow + AirlockRowCount, the bays under the habitat.
			// Library: RocketInteriors.BayFurnish, the batteries in the left bay.
			OniFramework.LibraryVersion.Require(1, 4, "Mod6RocketInteriors");
			// step: the patch table applies this assembly's [HarmonyPatch] classes
			// under Klei's Harmony id for this mod, so Klei's crash report still names the mod for a method it
			// patched. Was base.OnLoad -> PatchAll, the first line of OnLoad; it runs
			// here, after the version floors and before anything below. A class whose target is gone is logged
			// MISSING and skipped instead of stopping every later class.
			OniFramework.PatchTable.Register(assembly, harmony);

			ClustercraftConfig_CreatePrefab_InterstageHelium.Hook();
			ClustercraftConfig_CreatePrefab_NoseCharge.Hook();
			LiquidFuelTankClusterConfig_DoPostConfigureComplete.Hook();
			OxidizerTankLiquidClusterConfig_DoPostConfigureComplete.Hook();

			RocketHatchConfig.Install();
			RocketDeckTileConfig.Install();
			NoseFairingTileConfig.Install();
			ThrusterTileConfig.Install();
			RocketTankViewConfig.Install();
			SuitCheckpointDoor.Install();
			Rtg.Install();

			RocketInteriors.HatchId = RocketHatchConfig.Id;
			RocketInteriors.DeckTileId = RocketDeckTileConfig.Id;
			// Run one Refined Wire up the shaft through every deck and the habitat hatch rows. Each Rocket
			// Hatch has its power input in its own cell, so this run connects every hatch.
			RocketInteriors.ShaftWireId = WireRefinedConfig.ID;
			// Library: the airlock band
			// under the habitat is two side bays beside the ladder, holding the cabin's air (InterstageHelium.FillBays); the
			// habitat's floor hatch stands open and the deck's near hatch is the suit checkpoint (InterstageHelium.SetSuitCheckpoint).
			RocketInteriors.AirlockBaysBelow = true;
			// Mod6: the interior world 10 columns wider than the hull on each
			// side (was BoxMargin 4, two), so the Mars mirror beside the hull (Surroundings) fills the screen at the default
			// zoom; the game blacks out everything past the active world's box (ClusterCoverPostFX _WorldCoords). The fog
			// keeps the same distance (was 2), or it would cover the mirror's cells. Read once per interior, at its
			// creation: a new game only.
			RocketInteriors.BoxMargin = 20;
			InteriorZone.FogMargin = 10;
			RocketInteriors.Install(harmony);
			RocketInteriors.OnDeckStamped += RocketTankView.BindDeck;
			RocketInteriors.OnDeckStamped += NosePower.DeckStamped;
			RocketInteriors.OnDeckStamped += NoseFurnish.DeckStamped;
			RocketInteriors.OnDeckStamped += OwnerExterior.DeckStamped;
			RocketInteriors.OnDeckStamped += ExteriorArt.DeckStamped;
			RocketInteriors.OnDeckStamped += InterstageHelium.DeckStamped;
			RocketInteriors.OnDeckStamped += EngineRepair.DeckStamped;

			RocketInteriors.RegisterHabitat(LanderInterior, LanderHatchX);
			RegisterVanillaDecks();
		}

		/// <summary>
		/// Registers deck specifications for the lander's engine, fuel, liquid oxidiser and nose modules and their
		/// related module families. Engine rooms have six rows; tank and nose rooms have five. Specifications are
		/// indexed by module prefab id so layout checks can read each deck's hatch cells without accessing the
		/// framework's private registry.
		/// </summary>
		internal static readonly Dictionary<string, DeckSpec> DeckSpecs = new Dictionary<string, DeckSpec>();

		private static void RegisterDeck(string modulePrefabId, DeckSpec spec)
		{
			DeckSpecs[modulePrefabId] = spec;
			RocketInteriors.RegisterDeck(modulePrefabId, spec);
		}

		private static void RegisterVanillaDecks()
		{
			// Each deck specification omits the cells listed in OwnerDeckLayout and stamps its furnishings
			// before OnDeckStamped handlers run, so handlers see the completed layout.
			var engine = new DeckSpec
			{
				Kind = DeckKind.Engine,
				RoomRows = 6,
				Omit = new List<Vector2I>(OwnerDeckLayout.EngineOmit),
				Furnish = new List<DeckFixture>(OwnerDeckLayout.EngineFurnish),
			};
			foreach (string id in new[] { "HydrogenEngineCluster", "KeroseneEngineCluster", "BiodieselEngineCluster", "SteamEngineCluster" })
			{
				RegisterDeck(id, engine);
			}

			// The liquid fuel deck is the tank itself: plating walls
			// the ladder shaft off at its two sides in every room row, and the room either side holds the fuel.
			var fuelWalls = new List<DeckFixture>();
			for (int y = 0; y < 5; y++)
			{
				fuelWalls.Add(new DeckFixture { PrefabId = RocketDeckTileConfig.Id, X = -1, Y = y });
				fuelWalls.Add(new DeckFixture { PrefabId = RocketDeckTileConfig.Id, X = 1, Y = y });
			}
			RegisterDeck("LiquidFuelTankCluster", new DeckSpec
			{
				Kind = DeckKind.Tank,
				RoomRows = 5,
				Fixtures = fuelWalls,
				Omit = new List<Vector2I>(OwnerDeckLayout.FuelOmit),
				Furnish = new List<DeckFixture>(OwnerDeckLayout.FuelFurnish),
			});

			// The liquid oxidiser deck is the tank too: the fuel deck's plating walls,
			// so its RoomTank seals the same room. An oxidiser deck stamped before has no walls and stays vanilla until the
			// player builds them.
			RegisterDeck("OxidizerTankLiquidCluster", new DeckSpec
			{
				Kind = DeckKind.Tank,
				RoomRows = 5,
				Fixtures = new List<DeckFixture>(fuelWalls),
				Omit = new List<Vector2I>(OwnerDeckLayout.OxidizerOmit),
				Furnish = new List<DeckFixture>(OwnerDeckLayout.OxidizerFurnish),
			});

			// The solid oxidiser decks: two tank chambers either side of the ladder, a view of the module's own Storage each,
			// which holds no mass.
			foreach (string id in new[] { "OxidizerTankCluster", "SmallOxidizerTank" })
			{
				RegisterDeck(id, new DeckSpec
				{
					Kind = DeckKind.Tank,
					RoomRows = 5,
					Fixtures = new List<DeckFixture>
					{
						new DeckFixture { PrefabId = RocketTankViewConfig.Id, X = -3, Y = 0 },
						new DeckFixture { PrefabId = RocketTankViewConfig.Id, X = 3, Y = 0 },
					},
					// Keep the two former chamber views in Fixtures so the composer can remove them when upgrading an
					// older saved layout.
					Omit = new List<Vector2I>(OwnerDeckLayout.OxidizerOmit),
					Furnish = new List<DeckFixture>(OwnerDeckLayout.OxidizerFurnish),
				});
			}

			// The nose contains a three-row airlock chamber between the habitat roof hatch and the nose floor
			// hatch, followed by the cone and life-support room. NosePower fills the furnished Large Battery.
			// NoseFurnish stocks the reservoirs, sieve and sand tile. No ladder is needed because the hatch
			// forms the room's floor.
			var nose = new DeckSpec
			{
				Kind = DeckKind.Nose,
				RoomRows = 5,
				Ladder = false,
				Omit = new List<Vector2I>(OwnerDeckLayout.NoseOmit),
				// 0.4.87: the two batteries leave the nose for the left bay under the habitat (NosePower.MoveBatteriesToBay).
				Furnish = NosePower.MoveBatteriesToBay(NosePlumbing.Apply(OwnerDeckLayout.NoseFurnish)),
			};
			RegisterDeck("NoseconeBasic", nose);
		}
	}
}
