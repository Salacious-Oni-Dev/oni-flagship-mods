using System;
using System.IO;
using System.Text.RegularExpressions;

namespace Mod3DynamicPlanet
{
	/// <summary>
	/// Mod 3's player options, read once at load from <c>mod3-options.json</c> in the mod's own folder. This is the
	/// Mod 1 pattern.
	///
	/// If the file or a key is missing, or the file cannot be read, every option keeps its default, so a fresh
	/// install behaves as the defaults below say. The file is one flat JSON object:
	/// <code>{ "VanillaPromptsOnMars": false }</code>
	/// </summary>
	internal static class Mod3Options
	{
		internal const string FileName = "mod3-options.json";

		/// <summary>
		/// Vanilla prompts on Mars is disabled by default. Enabling it bypasses MarsPrompts so every
		/// vanilla prompt can appear as it does on an asteroid. This affects prompts only; the
		/// MarsVictory achievement block remains active.
		/// </summary>
		internal static bool VanillaPromptsOnMars;

		internal static void Load(string modPath)
		{
			string file = Path.Combine(modPath ?? "", FileName);
			try
			{
				if (!File.Exists(file))
				{
					Debug.Log("[Mod3DynamicPlanet] Mod3Options: no " + FileName + ", defaults (VanillaPromptsOnMars=false)");
					return;
				}
				string text = File.ReadAllText(file);
				VanillaPromptsOnMars = ReadBool(text, nameof(VanillaPromptsOnMars), VanillaPromptsOnMars);
				Debug.Log("[Mod3DynamicPlanet] Mod3Options: " + file + " VanillaPromptsOnMars=" + VanillaPromptsOnMars);
			}
			catch (Exception e)
			{
				Debug.Log("[Mod3DynamicPlanet] Mod3Options: could not read " + file + ", defaults kept: " + e.Message);
			}
		}

		private static bool ReadBool(string json, string key, bool fallback)
		{
			Match m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*(true|false)", RegexOptions.IgnoreCase);
			return m.Success ? string.Equals(m.Groups[1].Value, "true", StringComparison.OrdinalIgnoreCase) : fallback;
		}
	}
}
