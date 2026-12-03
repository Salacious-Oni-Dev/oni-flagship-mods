namespace Mod3DynamicPlanet
{
	/// <summary>
	/// Mars' own name roots, so the planet is not named like an asteroid.
	///
	/// <b>WHAT THE GAME DOES WITHOUT THIS.</b> <c>GameUtil.GenerateRandomWorldName</c> reads
	/// <c>STRINGS.NAMEGEN.WORLD.ROOTS.&lt;TABLE&gt;</c> for each entry in a world's
	/// <c>nameTables</c>, picks a root from the newline-separated list and glues a generic suffix
	/// on it. A world that declares no tables logs a warning and falls back to GENERIC, whose
	/// roots are things like "Gizm" and "Beep" -- which is how the first Mars anyone generated
	/// came up called Gizmora.
	///
	/// The roots below are real Martian places: Ares, Olympus Mons, Tharsis, Utopia and Elysium
	/// Planitia, Hellas and Syrtis Major, Chryse and Acidalia. The generator adds its own ending,
	/// so they are stems rather than whole words.
	/// </summary>
	public static class MarsNames
	{
		/// <summary>The table Mars' world YAML names.</summary>
		public const string Table = "STRINGS.NAMEGEN.WORLD.ROOTS.MARS";

		private static bool installed;

		public static void Install()
		{
			if (installed)
			{
				return;
			}
			installed = true;
			Strings.Add(Table,
				"Ar\nAres\nOlymp\nThars\nUtop\nElys\nHell\nSyrt\nChrys\nAcidal\nVall\nMarin\n"
				+ "Amazon\nArcad\nCyd\nDeuter\nNoach\nSolis\nPhobo\nDeim\nBoreal\nAust\n");
		}
	}
}
