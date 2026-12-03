using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Mod1ThermoFluid
{
    /// <summary>
    /// The shared half of the two overlay modes: the legend census, its throttle, and the
    /// change detector that decides when the legend is worth rebuilding.
    ///
    /// A mode's <c>Update</c> runs every frame from <c>OverlayScreen.LateUpdate</c>. The census
    /// is a sweep of the visible rectangle -- the same order of work one frame of the overlay
    /// itself costs -- so it runs on a timer instead, and the legend is only torn down and
    /// rebuilt when what it would say has actually changed. Without the second half the legend
    /// would rebuild its UI objects twice a second forever, on a screen whose whole job is to sit
    /// still and be read.
    /// </summary>
    internal abstract class MixtureOverlayMode : OverlayModes.Mode
    {
        /// <summary>Seconds between censuses. Unscaled: the overlay is a UI, and it should not
        /// update faster because the game is running at 3x or freeze because it is paused.</summary>
        private const float CensusIntervalSeconds = 0.5f;

        private readonly List<MixtureOverlays.Share> shares = new List<MixtureOverlays.Share>();
        private float nextCensusAt;
        private int lastDigest;
        private int mixedCells;
        private float peak;
        private bool everCensused;

        /// <summary>True for the dissolved-gas overlay, false for the gas-mixture one.</summary>
        protected abstract bool Dissolved { get; }

        protected abstract string ScaleLine { get; }

        protected abstract string PeakLine { get; }

        protected abstract string MixedLine { get; }

        public override string GetSoundName()
        {
            // Klei plays a per-overlay stinger by name through GlobalAssets.GetSound, and an
            // unknown name logs. Empty is the documented "no sound" -- UpdateOverlaySounds tests
            // for it explicitly -- and is honest: these two overlays have no sound of their own.
            return "";
        }

        public override void Enable()
        {
            base.Enable();
            MixtureSnapshot.Instance.Retain(Dissolved, !Dissolved);
            // Force the first census on the next frame rather than waiting out the interval, and
            // force the first legend rebuild with it: the publish this Retain asked for is
            // queued, so the legend built during ToggleOverlay itself is necessarily empty.
            nextCensusAt = 0f;
            lastDigest = 0;
            everCensused = false;
        }

        public override void Disable()
        {
            base.Disable();
            MixtureSnapshot.Instance.Release(Dissolved, !Dissolved);
        }

        public override void Update()
        {
            base.Update();
            if (Time.unscaledTime < nextCensusAt)
            {
                return;
            }
            nextCensusAt = Time.unscaledTime + CensusIntervalSeconds;

            MixtureOverlays.Census(Dissolved, shares, out mixedCells, out peak);
            everCensused = true;

            int digest = Digest();
            if (digest == lastDigest)
            {
                return;
            }
            lastDigest = digest;
            if (OverlayLegend.Instance != null)
            {
                OverlayLegend.Instance.SetLegend(this, refreshing: true);
            }
        }

        /// <summary>
        /// What the legend would say, as one integer. Shares are quantised to a whole percent and
        /// the two scalars to what they are actually printed at, so the detector fires exactly
        /// when the printed text would differ and never merely because a float moved.
        /// </summary>
        private int Digest()
        {
            unchecked
            {
                int hash = 17;
                hash = hash * 31 + shares.Count;
                for (int i = 0; i < shares.Count; i++)
                {
                    hash = hash * 31 + shares[i].ElementIdx;
                    hash = hash * 31 + Mathf.RoundToInt(shares[i].Fraction * 100f);
                }
                hash = hash * 31 + mixedCells;
                hash = hash * 31 + Mathf.RoundToInt(peak * 100f);
                return hash;
            }
        }

        public override List<LegendEntry> GetCustomLegendData()
        {
            List<LegendEntry> entries = new List<LegendEntry>();

            entries.Add(new LegendEntry(ScaleLine,
                "The concentration a cell has to reach before it paints at full strength. "
                + "Below it the tint fades on the same curve the game's own liquid fill uses.",
                Color.white, null, null, displaySprite: false));

            if (!everCensused)
            {
                return entries;
            }

            entries.Add(new LegendEntry(string.Format(PeakLine, peak),
                "The strongest cell the camera can currently see.",
                Color.white, null, null, displaySprite: false));

            entries.Add(new LegendEntry(string.Format(MixedLine, mixedCells),
                "Cells in view holding more than one species at once. The tint on those is a "
                + "blend of every species present, weighted by its mole fraction -- the same "
                + "rule Stationeers' Atmosphere.GetGasColor uses.",
                Color.white, null, null, displaySprite: false));

            if (shares.Count == 0)
            {
                entries.Add(new LegendEntry("Nothing in view",
                    "No cell the camera can see carries anything this overlay draws.",
                    Color.white, null, null, displaySprite: false));
                return entries;
            }

            List<Element> elements = ElementLoader.elements;
            for (int i = 0; i < shares.Count; i++)
            {
                MixtureOverlays.Share share = shares[i];
                if (share.ElementIdx < 0 || share.ElementIdx >= elements.Count)
                {
                    continue;
                }
                Element element = elements[share.ElementIdx];
                Color colour = element.substance != null
                    ? (Color)element.substance.uiColour : Color.white;
                colour.a = 1f;
                entries.Add(new LegendEntry(
                    string.Format("{0} -- {1:P1}", element.name, share.Fraction),
                    string.Format(
                        "{0:F3} kg in view, {1:P1} of everything in view by mole fraction. "
                        + "This is the colour it contributes to the blend.",
                        share.Kg, share.Fraction),
                    colour));
            }
            return entries;
        }
    }

    /// <summary>
    /// GAS DISSOLVED IN LIQUID -- Layer C made visible. Tints every liquid cell by what is
    /// dissolved in it: the hue is the mixture of dissolved species, the strength is the
    /// concentration in grams per kilogram of liquid.
    /// </summary>
    internal sealed class MixedLiquidsOverlayMode : MixtureOverlayMode
    {
        protected override bool Dissolved
        {
            get { return true; }
        }

        protected override string ScaleLine
        {
            get
            {
                return string.Format("Full strength at {0:F1} g/kg",
                    MixtureOverlays.LiquidFullScaleGPerKg);
            }
        }

        protected override string PeakLine
        {
            get { return "Strongest cell in view: {0:F2} g/kg"; }
        }

        protected override string MixedLine
        {
            get { return "Cells carrying 2+ dissolved gases: {0}"; }
        }

        public override HashedString ViewMode()
        {
            return MixtureOverlays.MixedLiquidsID;
        }
    }

    /// <summary>
    /// GAS MIXTURE PER CELL -- the volume-fractions layer made visible. Tints every gas cell by
    /// its composition: the hue is the mixture of species, the strength is the cell's total gas
    /// mass. A cell the mixture layer does not own still paints, from its single vanilla element;
    /// it is a mixture of one, and the contrast with a promoted cell is the whole demonstration.
    /// </summary>
    internal sealed class MixedGasesOverlayMode : MixtureOverlayMode
    {
        protected override bool Dissolved
        {
            get { return false; }
        }

        protected override string ScaleLine
        {
            get
            {
                return string.Format("Full strength at {0:F1} kg per cell",
                    MixtureOverlays.GasFullScaleKg);
            }
        }

        protected override string PeakLine
        {
            get { return "Heaviest cell in view: {0:F2} kg"; }
        }

        protected override string MixedLine
        {
            get { return "Cells holding 2+ species: {0}"; }
        }

        public override HashedString ViewMode()
        {
            return MixtureOverlays.MixedGasesID;
        }
    }

    /// <summary>
    /// Register both mixture modes through OniFramework.OverlayRegistry, which installs shared
    /// hooks for modes, legend entries, buttons and colour functions. It adds legend entries before
    /// vanilla resolves their names through Strings.Get, so register each title as a string key.
    ///
    /// Supply the runtime-generated icon through IconSprite and the game's getSpriteCB callback. No
    /// overlay hotkey is available, so use Action.NumActions. The colour function is required:
    /// SimDebugView paints black when a mode lacks an entry in getColourFuncs. Leave
    /// dataUpdateFuncs unset so its SetDefaultPoint fallback preserves cell-edge positions for
    /// concentration rendering.
    /// </summary>
    internal static class MixtureOverlayRegistration
    {
        internal static readonly MixedLiquidsOverlayMode Liquids = new MixedLiquidsOverlayMode();
        internal static readonly MixedGasesOverlayMode Gases = new MixedGasesOverlayMode();

        private const string LiquidsLegendKey = "STRINGS.MOD1THERMOFLUID.OVERLAYS.MIXEDLIQUIDS.LEGEND";
        private const string GasesLegendKey = "STRINGS.MOD1THERMOFLUID.OVERLAYS.MIXEDGASES.LEGEND";

        internal static void Hook()
        {
            Strings.Add(LiquidsLegendKey, MixtureOverlays.LiquidsTitle);
            Strings.Add(GasesLegendKey, MixtureOverlays.GasesTitle);
            // The same instance on every load, as the old mode-table postfix registered it.
            OniFramework.OverlayRegistry.Register(new OniFramework.OverlaySpec
            {
                Id = MixtureOverlays.MixedLiquidsID,
                CreateMode = () => Liquids,
                ButtonText = MixtureOverlays.LiquidsButton,
                Tooltip = MixtureOverlays.LiquidsTooltip,
                IconSprite = MixtureOverlays.LiquidsIcon,
                ColourFunc = MixtureOverlays.LiquidColour,
                LegendNameKey = LiquidsLegendKey,
                LegendProgrammatic = true,
            });
            OniFramework.OverlayRegistry.Register(new OniFramework.OverlaySpec
            {
                Id = MixtureOverlays.MixedGasesID,
                CreateMode = () => Gases,
                ButtonText = MixtureOverlays.GasesButton,
                Tooltip = MixtureOverlays.GasesTooltip,
                IconSprite = MixtureOverlays.GasesIcon,
                ColourFunc = MixtureOverlays.GasColour,
                LegendNameKey = GasesLegendKey,
                LegendProgrammatic = true,
            });
        }
    }
}
