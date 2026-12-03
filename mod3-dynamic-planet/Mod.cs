using HarmonyLib;
using KMod;

namespace Mod3DynamicPlanet
{
	/// <summary>
	/// Flagship 2, Mod 3 -- Dynamic Planet .
	///
	/// The mod's whole subject is the one thing vanilla ONI has no representation of at all: a
	/// world that is somewhere, with an ambient temperature, a sun that rises and sets over it,
	/// and an atmosphere of its own. The capability is in the custom SimDLL
	/// (<c>ext::kSetWorldEnvironment</c>, <c>simulation implementation</c>) and the API is
	/// <see cref="OniFramework.PlanetaryEnvironment"/>; this mod supplies a planet and a world
	/// for it to be, which follows the project's SIMULATION / FRAMEWORK / GAMEPLAY split applied
	/// exactly.
	///
	/// Nothing here calls the SimDLL. If a line of this mod could not be written by a
	/// third-party mod against the published API, it is in the wrong assembly.
	/// </summary>
	public class Mod : UserMod2
	{
		public override void OnLoad(Harmony harmony)
		{

			// The framework is the release whose Playstyle carries its own screen wording and its list of
			// hidden settings, and whose WorldSelectScreen replaces Klei's destination screen
			// with one built for the playstyle. AstronautPlaystyle.Install below sets all of it.
			// (0.22 added PlaystyleRegistry itself; 0.20 the PlanetaryEnvironment that can be
			// handed a PROFILE and keep a world walking through its own day, which Mars.Install
			// still calls.)
			// 0.31 is the planetary thermostat: `PlanetaryEnvironment.
			// PlanetaryHeatCapacityKJPerK` and the `LatentRiseKelvin` that `ForWorld` folds
			// into the sink it pushes. `Mars.Install` sets the constant, so this floor is a
			// real compile-time dependency and not a courtesy -- on 0.30 this mod does not
			// build. (0.23 was the Playstyle release this floor used to name; 0.22 added
			// PlaystyleRegistry, 0.20 the PlanetaryEnvironment itself.)
			// 0.32 is the sun path: `SunPath`, `PlanetOrbit` and `PlanetProfile.AmbientAtElevation`,
			// which `Mars.Orbit` and `Mars.Install` call -- again a compile-time dependency.
			// 0.45 is NOT a new call either -- this mod compiles against 0.44. It is the release
			// that seeds PHYSICAL latent heats, and the planetary latent accumulator bills them:
			// on 0.44 Mars would run with Stationeers' tuned values and the accumulator's own
			// numbers would be wrong without anything failing. Same reasoning as Mod 1's 0.45.
			// 0.103 is the emptier spawn nudge (built as 0.97 provisional, renumbered at merge). The
			// lander cabin's oxygen feed depends on it: vanilla never starts an emptier that spawns
			// holding its canister, so on 0.102 the suit dock gets nothing.
			// The LANDER rig also reads `EmptierSpawnNudge.Nudged`, so this is a compile-time
			// dependency as well.
			// 0.142: the fw build that carries Library's hooks and ElementChokepoints.
			OniFramework.FrameworkVersion.Require(0, 3, "Mod3DynamicPlanet");
			// Library: BuildingSettings and LandedRocketSpec.InteriorReady (LanderAirlock).
			// Library: LandedRocketSpec.ArrivalCell -- the lander has no Printing Pod, so the crew
			// disembarks at LanderAirlock.ArrivalCell instead.
			// Library: PrefabAliases -- the Lander Alloy copies resolve to their vanilla base (LanderGating).
			// Library: RocketInteriors.OnDeckStamped, DeckInfo and DeckKind -- the nose deck's battery joins
			// the scrubber chip's reserve (LanderScrubber.NoseDeckStamped, Mod 6 ). RocketInteriors entered as
			// 1.7 on mod6/rocket-interiors and landed under master's 1.8, so 1.9 is the first number that has it.
			// Library: GameEvents, BuildingConfigEvents, BarrenWorldRules.KeepTemplateRules
			// and PlanetSurfaces.Settling, which replace ten of this mod's Harmony patches.
			// Library: PatchTable.Register(assembly, harmony) and PatchTable.Declare.
			// Library: BuildingConfigEvents.For(base) also
			// fires for PrefabAliases copies, so the lander variants get the storage tile, sanitizer and wall toilet configs
			// (LanderGating). 1.24 is the floor; it includes 1.22.
			// Library: PromptGate, PromptRule, PromptDescriptor, PromptVerdict (MarsPrompts).
			// Library: RocketInteriors.AirlockBaysBelow + AirlockRowCount (BayBin).
			OniFramework.LibraryVersion.Require(1, 4, "Mod3DynamicPlanet");
			// step: the patch table applies this assembly's [HarmonyPatch] classes
			// under Klei's Harmony id for this mod, so Klei's crash report still names the mod for a method it
			// patched. Was base.OnLoad -> PatchAll, the first line of OnLoad; it runs
			// here, after the version floors and before anything below. A class whose target is gone is logged
			// MISSING and skipped instead of stopping every later class.
			OniFramework.PatchTable.Register(assembly, harmony);
			LanderDockFeed.Register();
			LanderGating.GeneratedBuildings_LoadGeneratedBuildings.Hook();
			LanderGating.Db_Initialize.Hook();
			// Heat scope : the Space Heater makes only the heat it draws.
			HonestHeater.Hook();
			OniFramework.RocketInteriors.OnDeckStamped += LanderScrubber.NoseDeckStamped;
			// The habitat's Helium filter on the scrubber's clean line in the nose.
			OniFramework.RocketInteriors.OnDeckStamped += LanderHeFilter.NoseDeckStamped;
			// Library: the Storage Bin in the right bay under the cabin, with the alloy kit in it.
			OniFramework.RocketInteriors.OnDeckStamped += BayBin.DeckStamped;
			// The lander hatch's display strings (the BuildingDef itself is found by GeneratedBuildings).
			LanderAirlockHatchConfig.Install();
			// The airlock's wall port, where the Advanced Airlock's exterior vent lets out (Mod3 0.5.98, LanderAirlockPort.cs).
			LanderAirlockPortConfig.Install();
			// The CO2 splitter's strings and build-menu entry (CO2Splitter.cs).
			CO2SplitterConfig.Install();
			// The Mars hab's shell panel, insulation byte 0.
			HabPanelConfig.Install();
			// Lander Alloy, the Lander variants' strings and category, the weld.
			LanderGating.Install();
			HabAlloy.Install();
			DupeReach.Install();
			// 4.5 kill switch: read before MarsPrompts decides whether to register its rule.
			Mod3Options.Load(path);
			MarsPrompts.Install();
			// 4.4: the Mars notice registry; this step registers section 2a, lander power, W-PWR-1..4.
			MarsNotices.Install(path);
			// No vanilla achievement on Mars; the Mars win is MarsVictory's own.
			MarsVictory.Hook();

			// The worlds' and the cluster's display names. The worldgen YAML refers to them by
			// key -- `name: STRINGS.WORLDS.MARS.NAME` -- and Klei resolves a key through
			// Strings.Get at UI time, so registering here is early enough for both the
			// destination-select screen and the in-game world list.
			Strings.Add("STRINGS.WORLDS.MARS.NAME", "Mars");
			Strings.Add("STRINGS.WORLDS.MARS.DESCRIPTION",
				"A cold, dry, rust-coloured world under a thin carbon dioxide sky. The "
				+ "atmosphere is 2.47 kPa of CO2 and it never runs out, which makes it the only "
				+ "resource here that is genuinely abundant. There is very little water and "
				+ "nothing to breathe. The surface swings more than sixty degrees between noon "
				+ "and midnight, and the nights fall below the point where the air itself "
				+ "freezes.");
			Strings.Add("STRINGS.CLUSTER_NAMES.MARS.NAME", "Mars");
			// T-00: the welcome dialog's text, named by MarsCluster.yaml welcomeMessage (MarsIntro.cs).
			Strings.Add("STRINGS.CLUSTER_NAMES.MARS.WELCOME",
				"Your crew came down in the most advanced ship Earth has ever built, and it is not taking off again soon. "
				+ "The engine broke on the way down and the tanks are dry. Outside: 2.47 kPa of carbon dioxide, a 220 K night, "
				+ "and no oxygen anywhere. Inside: three people, about twelve cycles of rations, and a lander that will keep "
				+ "them alive as long as you keep it running.");
			Strings.Add("STRINGS.CLUSTER_NAMES.MARS.DESCRIPTION",
				"Start on a planet rather than on an asteroid. Waste heat has to go somewhere, "
				+ "and on Mars where it goes depends on what time it is.");

			// Binds the profile to every world generated from worlds/Mars as it spawns, and
			// starts the framework sweep that walks each one through its own day.
			Mars.Install(harmony);

			// The ASTRONAUT card on the GAME MODE screen, and the route it opens: pick it and
			// the destination list is Mars' cluster rather than Klei's asteroid belts. This is
			// how a player reaches any of the above without a debug command.
			AstronautPlaystyle.Install(harmony);
			MarsLoadout.Install();
			MarsNames.Install();
			// Storage Tiles take non-perishable food: the lander's rations sit in the mess hall's tile.
			StorageTileFood.Install(harmony);
			// Wall Toilets take piped OR hand-delivered water; in a landed cabin their waste drops onto Mars (scope 7).
			ToiletWaterSource.Install(harmony);
			// On Mars a Hand Sanitizer runs on Ethanol or Mod 2's Isopropanol, and the used alcohol lands at the duplicant (scope 8).
			SanitizerAlcohol.Install(harmony);
			// On Mars a Compost works Regolith into Dirt, mass-closed.
			CompostRegolith.Install(harmony);
			// No Bionic duplicants on Mars for now: one filter on Personalities.GetAll.
			MarsCrew.Install(harmony);
			MarsIntro.Install(harmony);
			MarsDescent.Install(harmony);
			HabAlloy.Patch(harmony);
			MarsTutorials.Patch(harmony);

			// No StartingEquipment for Mars since: the colonists land inside the sealed cabin and
			// their Atmo Suits hang in the three docks. Before
			// the cabin had air the suits were worn, which also dressed each colonist twice
			// .
			OniFramework.StartingEquipment.Install(harmony);
			OniFramework.NewGameAutopilot.Install(harmony);
			// Mars overworld layout: the per-node dump on every Mars worldgen, and the minCount repair that acts only where
			// vanilla would throw. See MarsLayoutRepair.cs.
			MarsLayoutRepair.Install(harmony);
			// Mod3: the landing fill's outer cells take the ground beside it.
			LandingFillBlend.Install(harmony);

		}
	}
}
