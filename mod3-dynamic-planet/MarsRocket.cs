using System.Collections.Generic;
using OniFramework;

namespace Mod3DynamicPlanet
{
	/// <summary>
	/// The ship the colony comes down in, and the reason it is not going anywhere.
	///
	/// <b>THE STACK.</b> Bottom-up on the pad the starting base template puts on the Martian
	/// surface: a hydrogen engine, a fuel tank, a liquid-oxygen oxidiser tank, the habitat the
	/// crew lives in, and a nose cone. Every one of them is a stock Spaced Out module; the only
	/// thing about this rocket that is ours is what is INSIDE the habitat, and that rides in
	/// through <c>RocketModuleSpec.InteriorTemplate</c> rather than through a new prefab.
	///
	/// <b>THE ENGINE IS BROKEN, AND THAT IS THE POINT.</b> It arrives at zero hit points, so the
	/// descent is a thing that happened to this ship rather than a cutscene. A duplicant will
	/// repair it -- in steel, which Mars has none of until somebody refines it.
	///
	/// <b>AND THE TANKS ARE EMPTY, WHICH IS THE LARGER GATE.</b> A hydrogen engine burns LIQUID
	/// hydrogen against LIQUID oxygen, and liquefying hydrogen means taking it to 20 K. That is
	/// not a tech-tree unlock on this platform, it is the vapour-compression cycle Mod 1 exists
	/// to demonstrate, run against a planet that has almost no water to electrolyse in the first
	/// place. Getting off Mars is therefore the same problem as proving the physics works, which
	/// is exactly the shape.md asks the flagship mods to have: the gameplay goal and the
	/// simulation demonstration are one object.
	///
	/// The player is not stranded. The ship is a house with a very long to-do list.
	/// </summary>
	public static class MarsRocket
	{
		/// <summary>The interior template this mod ships, resolved through its own templates dir.</summary>
		public const string InteriorTemplate = "interiors/marsLanderInterior";

		/// <summary>
		/// The lander, described once. Read by <c>Mars.Install</c>; the coordinates of the pad it
		/// stands on live in <c>templates/bases/marsLander.yaml</c>, because the pad is an
		/// ordinary building and worldgen is what places it.
		/// </summary>
		public static readonly LandedRocketSpec Lander = new LandedRocketSpec
		{
			WorldPath = Mars.WorldName,
			// The landing kit is Lander Alloy too (LanderGating, =A), so the pad is the Lander variant.
			PadPrefabId = LanderGating.Prefix + "LaunchPad",
			ColonistsStartInside = true,
			OpenInsideTheCraft = true,
			// What the template cannot carry: the airlock console's board and links (LanderAirlock),
			// then the painting, the pot plants and the Storage Tiles' targets (LanderFurnish).
			// The craft's five modules are welded first (LanderGating.WeldModules, =A).
			InteriorReady = interior =>
			{
				LanderGating.WeldModules(interior);
				// Mod3: Improved Oxygen lands researched.
				LanderGating.StartResearched();
				LanderFurnish.InteriorReady(interior);
				// Run crash descent behind the welcome dialog.
				MarsDescent.Arm(interior);
			},
			// No printing pod in the cabin: the crew arrives on its floor.
			ArrivalCell = LanderAirlock.ArrivalCell,
			Modules = new List<RocketModuleSpec>
			{
				// Steel is the only material a cluster engine accepts. No Condition: rocket modules are Invincible
				// (BuildingTemplates), so hit points cannot break it. The crash's broken engine is Mod 6's EngineRepair.
				new RocketModuleSpec
				{
					PrefabId = "HydrogenEngineCluster",
					Elements = new List<SimHashes> { SimHashes.Steel },
				},
				// Empty. 5x5, and the thing the whole liquid-hydrogen chain eventually fills.
				new RocketModuleSpec
				{
					PrefabId = "LiquidFuelTankCluster",
					Elements = new List<SimHashes> { SimHashes.Steel },
				},
				// Empty. The liquid variant, because a hydrogen engine wants liquid oxygen.
				new RocketModuleSpec
				{
					PrefabId = "OxidizerTankLiquidCluster",
					Elements = new List<SimHashes> { SimHashes.Steel },
				},
				// Home. The interior is ours; the module around it is Klei's.
				new RocketModuleSpec
				{
					PrefabId = "HabitatModuleMedium",
					Elements = new List<SimHashes> { SimHashes.Steel },
					InteriorTemplate = InteriorTemplate,
				},
				// A rocket needs a nose to fly -- `ConditionHasNosecone` is a launch condition,
				// so leaving it off would be a third gate nobody asked for.
				// TWO material slots, not one: NoseconeBasic declares { RefinedMetal, Insulator },
				// and a def's slot list is what BuildingDef.Build indexes. Ceramic is the
				// insulator, which is also the right answer for a heat shield.
				new RocketModuleSpec
				{
					PrefabId = "NoseconeBasic",
					Elements = new List<SimHashes> { SimHashes.Steel, SimHashes.Ceramic },
				},
			},
		};
	}
}
