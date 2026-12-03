using System.Collections.Generic;
using HarmonyLib;
using ProcGen;

namespace Mod2MatterEnvironment
{
    /// <summary>
    /// WHERE VANADINITE GROWS -- a thin band of the ore in Klei's rust biome. Vanadinite,
    /// Pb5(VO4)3Cl, is a secondary mineral of OXIDISED zones, and the rust biome is ONI's oxidised
    /// ground. Mars generates rust/Rust and rust/RustFrozen subworlds, so the ore is on Mars too,
    /// where real soil carries vanadium. The vanadium becomes the V2O5 catalyst the contact
    /// process needs.
    ///
    /// WHY A POSTFIX AND NOT A YAML OVERLAY. A mod's biomes/Rust.yaml cannot add one band.
    /// <c>ComposableDictionary.Merge</c> calls <c>Add</c> on a key that already exists, which
    /// throws unless the overlay also lists that key under <c>remove:</c>, and then the overlay
    /// REPLACES Klei's whole band list. That breaks the next time Klei edits the file, and it
    /// breaks any other mod that touches the same biome. So this appends one entry to the list Klei
    /// loaded. See Open 6.
    ///
    /// WHY PER WORLD, AT <c>CloneInToNewWorld</c>, AND NOT WHEN THE BIOME LOADS. Klei loads the
    /// biomes ONCE, on a worker thread, from <c>Global.Awake</c>
    /// (<c>WorldGen.LoadSettings(in_async_thread: true)</c>), racing the main thread's
    /// <c>Assets.OnPrefabInit</c>, which is where <c>ElementLoader.Load</c> builds the element
    /// table. A load-time hook therefore cannot tell whether Vanadinite is registered: the table
    /// may not exist yet, and <c>FindElementByHash</c> on a null table throws on that thread and
    /// faults the whole settings load. Every world's generation instead begins with
    /// <c>MutatedWorldData</c>'s constructor, which deep-copies the band table
    /// (<c>SettingsCache.CloneInToNewWorld</c>) and then normalises band sizes
    /// (<c>ConvertBandSizeToMaxSize</c>). By then the elements exist, the append lands in that
    /// world's own copy before normalisation, and Klei's cached table is never touched, so a second
    /// world, a regenerated world or a later new game each get exactly one band.
    ///
    /// WHERE IN THE LIST. A band list maps the biome's noise value onto elements in order, so a
    /// band's neighbours in the list are its neighbours in the ground. The ore goes in SECOND,
    /// after the band that list opens with (Iron Ore in Basic, Sulfur in Sulfurous), so it sits
    /// among the solids rather than at the gas end.
    ///
    /// WITHOUT THE ELEMENT. If Vanadinite was not registered, worldgen would resolve a name the
    /// element table does not have, so the append is skipped and the biome is Klei's.
    /// </summary>
    [HarmonyPatch(typeof(SettingsCache), nameof(SettingsCache.CloneInToNewWorld))]
    internal static class VanadiniteWorldgen
    {
        internal const string ElementId = "Vanadinite";

        /// <summary>
        /// A share as small as Iron Ore's in the same Basic list (0.03 against Rust's 0.35):
        /// a find, not a stratum.
        /// </summary>
        private const float BandSize = 0.03f;

        /// <summary>Keys of <c>BiomeBackgroundElementBandConfigurations</c>: the biome path, then
        /// the band list's name (<c>SettingsCache.LoadBiome</c>).</summary>
        private static readonly string[] BandKeys = { "biomes/Rust/Basic", "biomes/Rust/Sulfurous" };

        private static bool warnedMissing;

        private static void Postfix(MutatedWorldData worldData)
        {
            if (worldData == null || worldData.biomes == null)
            {
                return;
            }
            if (ElementLoader.elementTable == null
                || ElementLoader.FindElementByHash((SimHashes)Hash.SDBMLower(ElementId)) == null)
            {
                if (!warnedMissing)
                {
                    warnedMissing = true;
                    Debug.LogWarning("[Mod2] Vanadinite is not registered; the rust biome keeps "
                        + "Klei's bands.");
                }
                return;
            }
            Dictionary<string, ElementBandConfiguration> table =
                worldData.biomes.BiomeBackgroundElementBandConfigurations;
            for (int i = 0; i < BandKeys.Length; i++)
            {
                ElementBandConfiguration band;
                if (!table.TryGetValue(BandKeys[i], out band) || band == null)
                {
                    // A world that loaded no rust biome has no such list; nothing to add to.
                    continue;
                }
                bool present = false;
                for (int k = 0; k < band.Count; k++)
                {
                    if (band[k] != null && band[k].content == ElementId)
                    {
                        present = true;
                        break;
                    }
                }
                if (!present)
                {
                    band.Insert(band.Count > 0 ? 1 : 0, new ElementGradient(ElementId, BandSize, null));
                }
            }
        }
    }
}
