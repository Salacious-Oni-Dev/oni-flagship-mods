using System.Collections.Generic;
using OniFramework;

namespace Mod3DynamicPlanet
{
	/// <summary>
	/// What an ASTRONAUT lands on Mars with, as the CHOOSE A PLANET screen states it.
	///
	/// <b>THIS FILE DECLARES A SHAPE, NOT A LIST OF NUMBERS.</b> Every quantity the panel shows is
	/// read out of the templates named in <see cref="Templates"/> when the screen draws, so
	/// nothing below can disagree with what the player actually receives. What is declared here is
	/// the part a template cannot express: which crate is the electrical one, that the engine is
	/// the reason this ship is staying put, and the order a person would want to read them in.
	///
	/// <b>THE START IS SPREAD ACROSS TWO TEMPLATES.</b> <c>bases/marsLander</c> is the pad and the
	/// debris on the Martian surface; <c>interiors/marsLanderInterior</c> is the pressurised cabin
	/// and everything in it. The interior is not reachable from the world file -- only the habitat
	/// module knows its name -- so the manifest names both explicitly.
	///
	/// <b>THE ROCKET ITSELF IS IN NEITHER.</b> Its modules are assembled after the world is live
	/// (see <see cref="MarsRocket"/>), because a rocket module placed by a template belongs to no
	/// craft. So the rows describing the ship carry no placement and no counted quantity: they are
	/// there to state, before the player commits, that the engine is broken and the tanks are dry.
	///
	/// <b>THE FOUR CRATES ARE THE REASON ROWS CAN NAME COORDINATES.</b> They are four
	/// <c>StorageLocker</c>s and nothing in the template distinguishes them except where they
	/// stand, so each row names its own placement. Move a crate in the template without moving it
	/// here and the framework says so in the log rather than quietly showing an empty crate.
	/// </summary>
	public static class MarsLoadout
	{
		/// <summary>The world this loadout belongs to, as its cluster names it.</summary>
		public const string WorldPath = "worlds/Mars";

		/// <summary>The surface template the world starts from. Must match <c>Mars.yaml</c>.</summary>
		public const string Template = "bases/marsLander";

		public static void Install()
		{
			StartingLoadout loadout = new StartingLoadout();
			loadout.Name = "Standard Descent Package";
			loadout.Header = "Landing Manifest";
			loadout.Templates = new List<string> { Template, MarsRocket.InteriorTemplate };

			// The cabin is made of ~250 hull cells, wall tiles and window tiles. They are the
			// room, not the cargo, and listing them would bury everything that matters.
			loadout.Ignored = new List<string>
			{
				"RocketWallTile",
				"RocketEnvelopeWindowTile",
				"ClustercraftInteriorDoor",
				"LaunchPad",
				// The cabin's mezzanine, its ladder, the one pipe from the emptier to the suit dock, and the cabin's
				// Wire run joining the generator, battery and dock: plumbing and floor, not cargo. (The surface's
				// ladder and wire went with the site kit, marsLander.yaml NO SITE KIT.)
				"Tile",
				"Ladder",
				"GasConduit",
				"Wire",
				// Scope 6: the cabin's tree is Conductive Wire since the scrubber loop, the hull's
				// two pass-through ports are hull, and the cabin's liquid stub to its port is plumbing.
				"WireRefined",
				"RocketInteriorGasInputPort",
				"RocketInteriorLiquidInputPort",
				// Mod3 0.5.95: the hull port the cabin splitter's Mars air comes in by (HullIntake).
				"RocketInteriorGasOutputPort",
				"LiquidConduit",
			};

			// ------------------------------------------------------------------
			// The ship. No placements: these modules do not exist until the world does.
			// ------------------------------------------------------------------
			LoadoutGroup ship = new LoadoutGroup();
			ship.Title = "The Lander";
			ship.IconPrefabId = "HabitatModuleMedium";
			ship.Items.Add(new LoadoutItem
			{
				PrefabId = "HabitatModuleMedium",
				Label = "Habitat Module",
				Description = "A pressurised cabin with the colony's printer in it. This is where"
					+ " you wake up, and for a while it is the only breathable air on the planet.",
				ShowContents = false
			});
			ship.Items.Add(new LoadoutItem
			{
				PrefabId = "HydrogenEngineCluster",
				Label = "Hydrogen Engine (damaged)",
				Description = "It did not survive the descent. A duplicant can repair it, in"
					+ " steel, which nothing on this planet has refined yet.",
				ShowContents = false
			});
			ship.Items.Add(new LoadoutItem
			{
				PrefabId = "LiquidFuelTankCluster",
				Label = "Fuel Tank (empty)",
				Description = "It burns liquid hydrogen. Making some means finding water on a"
					+ " planet that has almost none, and then taking hydrogen to 20 K.",
				ShowContents = false
			});
			ship.Items.Add(new LoadoutItem
			{
				PrefabId = "OxidizerTankLiquidCluster",
				Label = "Oxidiser Tank (empty)",
				Description = "Liquid oxygen. The same cooling problem, one atmosphere warmer.",
				ShowContents = false
			});
			loadout.Groups.Add(ship);

			// ------------------------------------------------------------------
			// Inside the cabin. Coordinates are the INTERIOR template's.
			// ------------------------------------------------------------------
			// The layout. There is no printing pod:
			// the crew arrives on the cabin floor, and nobody is printed on Mars afterwards.
			LoadoutGroup cabin = new LoadoutGroup();
			cabin.Title = "In the Cabin";
			cabin.IconPrefabId = "SuitLocker";
			cabin.Items.Add(new LoadoutItem
			{
				PrefabId = "SuitLocker",
				Label = "Atmo Suit Docks",
				Description = "By the airlock, piped to the oxygen canister. They are what make going"
					+ " outside a trip rather than a one-way decision.",
				ShowContents = false
			});
			cabin.Items.Add(new LoadoutItem
			{
				PrefabId = "BottleEmptierConduitGas",
				Label = "Oxygen Canister Emptier",
				Description = "Piped straight into the suit docks, with a full oxygen canister"
					+ " already loaded. It is what refills a suit after a walk outside.",
				AtLocation = true,
				AtX = 2,
				AtY = 0
			});
			cabin.Items.Add(new LoadoutItem
			{
				PrefabId = "BottleEmptierConduitGas",
				Label = "Nitrogen Canister Emptier",
				Description = "A full nitrogen canister, for the life support still to be built.",
				AtLocation = true,
				AtX = 3,
				AtY = 0
			});
			// Carryable containers rather than plumbed buildings, lying beside the emptiers.
			cabin.Items.Add(new LoadoutItem
			{
				PrefabId = "Oxygen",
				Label = "Oxygen Canisters",
				Description = "Ten of 25 kg on the cabin floor. Mars has nothing to breathe: when the air runs low,"
					+ " select one and Empty it into the room. It needs no power."
			});
			cabin.Items.Add(new LoadoutItem
			{
				PrefabId = "Nitrogen",
				Label = "Spare Nitrogen Canister"
			});
			cabin.Items.Add(new LoadoutItem
			{
				PrefabId = "Water",
				Label = "Water Jugs",
				Description = "For the water cooler and the toilet. Mars has very little water of"
					+ " its own."
			});
			cabin.Items.Add(new LoadoutItem
			{
				PrefabId = "Glass",
				Label = "Glass",
				Description = "400 kg on the cabin floor: two Solar Panels. They need no research here."
			});
			cabin.Items.Add(new LoadoutItem
			{
				PrefabId = HabAlloy.Id,
				Label = "Titanium Alloy",
				Description = "26000 kg in the bay's Storage Bin: insulated tiles, ladders, airlock doors and a heater for a first habitat outside."
			});
			cabin.Items.Add(new LoadoutItem
			{
				PrefabId = "Battery",
				Label = "Battery (charged)",
				Description = "Wired to everything in the cabin.",
				AtLocation = true,
				AtX = 5,
				AtY = 0,
				ShowContents = false
			});
			cabin.Items.Add(new LoadoutItem
			{
				PrefabId = "ManualGenerator",
				Label = "Manual Generator",
				Description = "Power from a duplicant's legs, for when the battery runs down.",
				ShowContents = false
			});
			cabin.Items.Add(new LoadoutItem
			{
				PrefabId = "ResearchCenter",
				Label = "Research Station",
				Description = "It studies with dirt, and the dirt came with the ship.",
				ShowContents = false
			});
			loadout.Groups.Add(cabin);

			// One item type per Storage Tile; the coordinates are the interior template's, and they
			// are the only thing tying a name here to a tile there.
			LoadoutGroup crates = new LoadoutGroup();
			crates.Title = "Storage Tiles";
			crates.IconPrefabId = "StorageTile";
			crates.Items.Add(new LoadoutItem
			{
				PrefabId = "StorageTile",
				Label = "Rations",
				Description = "Field rations do not spoil, and there are about twelve cycles of them"
					+ " for three people. The farm has to be growing before they run out.",
				AtLocation = true,
				AtX = -1,
				AtY = 2
			});
			crates.Items.Add(new LoadoutItem
			{
				PrefabId = "StorageTile",
				Label = "Seeds",
				Description = "Mealwood. A plant also needs dirt, and air thick enough to grow in,"
					+ " which the Martian sky is not.",
				AtLocation = true,
				AtX = 4,
				AtY = -4
			});
			crates.Items.Add(new LoadoutItem
			{
				PrefabId = "StorageTile",
				Label = "Dirt",
				Description = "For research, and for the first farm.",
				AtLocation = true,
				AtX = 3,
				AtY = -4
			});
			crates.Items.Add(new LoadoutItem
			{
				PrefabId = "StorageTile",
				Label = "Copper",
				Description = "825 kg of refined metal: enough for a battery and the wire to a pair of solar panels.",
				AtLocation = true,
				AtX = 3,
				AtY = -3
			});
			loadout.Groups.Add(crates);

			// ------------------------------------------------------------------
			// Outside, on Mars.
			// ------------------------------------------------------------------
			LoadoutGroup site = new LoadoutGroup();
			site.Title = "Landing Site";
			site.IconPrefabId = "Cuprite";
			site.Items.Add(new LoadoutItem
			{
				PrefabId = "Cuprite",
				Label = "Copper Ore",
				Description = "Shaken loose on descent, lying clear of the pad.",
				AtLocation = true,
				AtX = -13,
				AtY = -1
			});
			site.Items.Add(new LoadoutItem
			{
				PrefabId = "IronOre",
				Label = "Iron Ore",
				Description = "Shaken loose on descent, lying clear of the pad.",
				AtLocation = true,
				AtX = 12,
				AtY = -1
			});
			loadout.Groups.Add(site);

			// Hung in the docks after the stamp (LanderFurnish), so no template placement backs this
			// row and no quantity is read for it.
			LoadoutGroup suits = new LoadoutGroup();
			suits.Title = "In the Suit Docks";
			suits.IconPrefabId = "Atmo_Suit";
			suits.Items.Add(new LoadoutItem
			{
				PrefabId = "Atmo_Suit",
				Label = "Atmo Suit",
				Description = "One per colonist, hung in the three Atmo Suit Docks, which fill the"
					+ " tanks from the oxygen emptier. Outside the ship there is nothing to breathe"
					+ " anywhere on this planet.",
				ShowContents = false
			});
			loadout.Groups.Add(suits);

			StartingLoadouts.Register(WorldPath, loadout);
		}
	}
}
