using KMod;

namespace RealWater
{
    /// <summary>
    /// Real Water enables the custom SimDLL's liquid hydrostatics by default. Mod 1 exposes the
    /// same simulation through the --mod1-hydrostatics launch flag. UserMod2.OnLoad applies this
    /// assembly's Harmony patches; see RealWater.cs for saved settings.
    /// </summary>
    public class Mod : UserMod2
    {
        internal const string NoVentFlag = "--realwater-novent";

        public override void OnLoad(HarmonyLib.Harmony harmony)
        {
            // Hydrostatics supplies the liquid and gas-coupling controls.
            // SimTunable.HydrostaticsEnabled and HydroReferencePa configure the native simulation;
            // SimExtRegistrar.Opening and SimExtRegistry provide its initialization hooks.
            // RigBlueprint and RigRegistry.RegisterAtSpawn provide the showcase rig. The --record
            // framework launch flag records that showcase.
            OniFramework.LibraryVersion.Require(1, 4, "RealWater");
            OniFramework.FrameworkVersion.Require(0, 3, "RealWater");
            base.OnLoad(harmony);

            // A submerged Liquid Vent pushes against the head up to its rating instead of stopping
            // at any full cell, which is all a vanilla vent can do under L2 (no cell holds more
            // than its maxMass, and Vent.IsValidOutputCell wants under 1000 kg). The postfix
            // returns at once while the mode is off (Hydrostatics.TryGetPressure reports nothing),
            // so a colony with real water switched off keeps vanilla vents.
            // --realwater-novent: skip the vent patch so
            // a perf arm can measure what submerged liquid vents running under L2 cost. A launch
            // argument, never a setting, so it cannot be left on across sessions.
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), NoVentFlag) >= 0)
            {
                UnityEngine.Debug.Log("[RealWater] vent patch skipped (" + NoVentFlag + ")");
            }
            else
            {
                OniFramework.Hydrostatics.InstallVentPatch(harmony);
            }

            // The mode at every opening, before the world's first substep; the save's own choice
            // follows when its RealWaterState spawns.
            OniFramework.SimExtRegistrar.Install(harmony);
            OniFramework.SimExtRegistrar.Opening += () =>
            {
                string why = Switch.VanillaArm ? Switch.VanillaFlag : "opening";
                Switch.PushGas(Switch.DesiredGas(false), Switch.GasWhy(why));
                Switch.Push(Switch.Desired(false), why);
            };
        }
    }
}
