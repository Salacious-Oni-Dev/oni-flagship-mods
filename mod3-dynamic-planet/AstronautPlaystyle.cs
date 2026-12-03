using HarmonyLib;
using Klei.CustomSettings;
using OniFramework;
using UnityEngine;

namespace Mod3DynamicPlanet
{
	/// <summary>
	/// ASTRONAUT -- the third card on ONI's GAME MODE screen, beside SURVIVAL and NO SWEAT.
	///
	/// Mars is not a harder asteroid, it is a different kind of place, and the point in the
	/// new-game flow where the player says which kind of game they want is that screen. Choosing
	/// ASTRONAUT filters the destination carousel to <see cref="ClusterCategory"/> -- Mars today,
	/// every planet this mod adds later -- and carries the ASTEROID STYLE screen out of the way,
	/// because a planet has no asteroid style to pick.
	///
	/// The whole mechanism is <see cref="OniFramework.PlaystyleRegistry"/>. Nothing here touches
	/// a Klei screen or the new-game flow directly, which follows the project's rule about the flagship
	/// mods being writable against the published API: a third-party mod adding its own world
	/// would write this same twenty lines.
	/// </summary>
	public static class AstronautPlaystyle
	{
		/// <summary>
		/// The cluster category Mars' cluster declares and this card selects. It is the first
		/// value past <see cref="PlaystyleRegistry.FirstModdedClusterCategory"/>, and it appears
		/// in exactly two places: here, and as <c>clusterCategory: 100</c> in
		/// <c>worldgen/clusters/MarsCluster.yaml</c>. Those two have to agree or the destination
		/// screen is empty.
		/// </summary>
		public const int ClusterCategory = PlaystyleRegistry.FirstModdedClusterCategory;

		/// <summary>Identity in the framework's registry and in the log.</summary>
		public const string Id = "Mod3Astronaut";

		private static bool installed;

		/// <summary>Registers the card and patches the two screens. Safe to call twice.</summary>
		public static void Install(Harmony harmony)
		{
			if (installed)
			{
				return;
			}
			installed = true;

			Playstyle astronaut = new Playstyle();
			astronaut.Id = Id;
			astronaut.Title = "ASTRONAUT";
			astronaut.Description =
				"Land on a planet instead of waking up inside an asteroid. The air outside is "
				+ "thin, cold and unbreathable, every joule your colony makes has to go somewhere "
				+ "real, and how much of it the sky will take depends on what time it is.";
			astronaut.ClusterCategory = ClusterCategory;

			// The world screen's own words. This playstyle's worlds are planets, so nothing on
			// that screen says asteroid: the title, the heading over the coordinate, and the
			// heading over the world you land on are all supplied here rather than by the
			// framework, which deliberately knows nothing about what kind of place a world is.
			astronaut.ScreenTitle = "CHOOSE A PLANET";
			astronaut.DetailsHeader = "Planet Details";
			astronaut.WorldListHeader = "Starting Planet";

			// Meteor showers are an asteroid-belt mechanic: they arrive from the starmap onto a
			// surface with space above it, and Mars is a planet under a sky of its own. The row
			// is hidden rather than forced to a value, so the setting keeps whatever the preset
			// gave it and nothing downstream meets a setting that is suddenly absent. Planet-
			// specific settings will be added beside this as they exist.
			astronaut.HiddenSettings.Add(CustomGameSettingConfigs.MeteorShowers.id);

			// A colony on a planet is not on an asteroid, and ONI's own noun list says the
			// word outright -- the first Mars anyone generated was called The Capitulating
			// Asteroid. The adjectives and the sentence shapes stay Klei's.
			astronaut.ColonyNouns.AddRange(new string[]
			{
				"Base", "Colony", "Outpost", "Station", "Settlement", "Landing", "Camp",
				"Habitat", "Expedition", "Foothold", "Site", "Post"
			});

			// Rust, against Klei's two purple cards. The card is still wearing cloned survival
			// art for now, so the colour is the whole of what makes it read as a third thing.
			astronaut.HeaderColor = new Color(0.42f, 0.22f, 0.16f, 1f);

			// Null on purpose: the framework applies survival defaults. The playstyle is defined
			// by the planet, not by a difficulty table, and this is the single line that changes
			// on the day an ASTRONAUT settings preset exists.
			astronaut.ApplySettings = null;

			PlaystyleRegistry.Register(astronaut);
			PlaystyleRegistry.Install(harmony);
		}
	}
}
