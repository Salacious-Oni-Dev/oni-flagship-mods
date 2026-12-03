using KMod;

namespace BackwardsPhysics
{
    /// <summary>
    /// Backwards Physics exposes optional changes to gravity, heat flow and phase changes.
    /// UserMod2.OnLoad applies this assembly's Harmony patches. See BackwardsPhysics.cs for the
    /// tunable controls.
    /// </summary>
    public class Mod : UserMod2
    {
        public override void OnLoad(HarmonyLib.Harmony harmony)
        {
            // SimTunable.GravityInverted, ReverseHeatFlow and ReversePhaseChanges provide the
            // switches. RigRegistry.RegisterAtSpawn registers the showcase rig. The framework's
            // --record launch flag can record the showcase without changing these controls.
            OniFramework.LibraryVersion.Require(1, 4, "BackwardsPhysics");
            OniFramework.FrameworkVersion.Require(0, 3, "BackwardsPhysics");
            base.OnLoad(harmony);
        }
    }
}
