using System;
using System.IO;
using System.Text.RegularExpressions;

namespace Mod1ThermoFluid
{
    /// <summary>
    /// Mod 1's player options, read once at load from <c>mod1-options.json</c> in the mod's own
    /// folder.
    ///
    /// A missing file, a missing key or an unreadable file leaves every option at its default, so
    /// a fresh install behaves exactly as the defaults below say. The file is one flat JSON object:
    /// <code>{ "ShiftForVanillaHoverText": false }</code>
    ///
    /// Read with one pattern per key rather than a JSON library: no flagship mod references
    /// Newtonsoft today, and a flat object of booleans does not justify the first reference.
    /// </summary>
    internal static class Mod1Options
    {
        internal const string FileName = "mod1-options.json";

        /// <summary>
        /// Show vanilla world-hover text only while Shift is held, while continuing to display Mod
        /// 1's readout. Enabled by default. See SelectToolHoverTextCard_UpdateHoverElements.
        /// </summary>
        internal static bool ShiftForVanillaHoverText = true;

        internal static void Load(string modPath)
        {
            string file = Path.Combine(modPath ?? "", FileName);
            try
            {
                if (!File.Exists(file))
                {
                    Mod1Log.Info("Mod1Options: no " + FileName + ", defaults (ShiftForVanillaHoverText=true)");
                    return;
                }
                string text = File.ReadAllText(file);
                ShiftForVanillaHoverText = ReadBool(text, nameof(ShiftForVanillaHoverText), ShiftForVanillaHoverText);
                Mod1Log.Info("Mod1Options: " + file + " ShiftForVanillaHoverText=" + ShiftForVanillaHoverText);
            }
            catch (Exception e)
            {
                Mod1Log.Info("Mod1Options: could not read " + file + ", defaults kept: " + e.Message);
            }
        }

        private static bool ReadBool(string json, string key, bool fallback)
        {
            Match m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*(true|false)", RegexOptions.IgnoreCase);
            return m.Success ? string.Equals(m.Groups[1].Value, "true", StringComparison.OrdinalIgnoreCase) : fallback;
        }
    }
}
