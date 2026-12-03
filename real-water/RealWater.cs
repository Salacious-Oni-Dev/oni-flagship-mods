using HarmonyLib;
using KSerialization;
using OniFramework;
using UnityEngine;

namespace RealWater
{
    /// <summary>
    /// Enable native liquid hydrostatics through the framework's Hydrostatics API. Liquid becomes
    /// incompressible: a cell cannot hold more than its element's maxMass. Depth produces pressure,
    /// connected pools and U-tubes equalize, siphons flow, and submerged Liquid Vents discharge
    /// against a pressure head through Hydrostatics.InstallVentPatch. The native solver moves the
    /// liquid; this mod provides controls.
    ///
    /// Installing Real Water enables hydrostatics by default. Alt+Shift+W toggles it, with the
    /// choice saved in RealWaterState. Native tunables are not serialized, so reapply the setting
    /// at SimExtRegistrar.Opening before the first world substep and when the saved state spawns.
    ///
    /// Gas pressure coupling is also enabled by default and saved with the colony. Alt+Shift+A
    /// toggles it. With coupling enabled, different gas pressures above connected pools support
    /// different liquid levels. Coupling operates only while liquid hydrostatics is enabled.
    /// </summary>
    internal static class Switch
    {
        internal const string VanillaFlag = "--realwater-vanilla";

        private static ExtOwner owner;
        private static bool warnedMissing;
        private static bool warnedGasMissing;

        internal static bool VanillaArm { get; } =
            System.Array.IndexOf(System.Environment.GetCommandLineArgs(), VanillaFlag) >= 0;

        /// <summary>
        /// Performance comparison switch. Real Water continues to run, but gas pressure on water stays
        /// disabled for the entire process regardless of the saved colony setting. Alt+Shift+A cannot enable
        /// it. Comparing this arm with the normal mode isolates the cost of gas-to-liquid pressure coupling.
        /// </summary>
        internal const string NoGasFlag = "--realwater-nogas";

        internal static bool NoGasArm { get; } =
            System.Array.IndexOf(System.Environment.GetCommandLineArgs(), NoGasFlag) >= 0;

        /// <summary>What gas on water should be for a colony whose saved choice is
        /// <paramref name="savedOff"/>: as <see cref="Desired"/>, and off under
        /// <see cref="NoGasFlag"/>.</summary>
        internal static bool DesiredGas(bool savedOff)
        {
            return Desired(savedOff) && !NoGasArm;
        }

        /// <summary>The reason a gas push gives in its log line.</summary>
        internal static string GasWhy(string why)
        {
            return VanillaArm ? VanillaFlag : NoGasArm ? NoGasFlag : why;
        }

        internal static ExtOwner Owner
        {
            get
            {
                if (!owner.IsValid)
                {
                    owner = SimExtRegistry.ClaimOwner("RealWater");
                }
                return owner;
            }
        }

        /// <summary>What the switch should be for a colony whose saved choice is
        /// <paramref name="savedOff"/>.</summary>
        internal static bool Desired(bool savedOff)
        {
            return !VanillaArm && !savedOff;
        }

        /// <summary>
        /// Set gas pressure coupling to liquid surfaces. Return false and log the reason once if
        /// the loaded SimDLL lacks HydroGasCoupling; liquid hydrostatics can still run without this
        /// optional tunable.
        /// </summary>
        internal static bool PushGas(bool on, string why)
        {
            if (!Hydrostatics.GasCouplingAvailable)
            {
                if (!warnedGasMissing)
                {
                    warnedGasMissing = true;
                    Debug.LogWarning("[RealWater] the loaded SimDLL has no gas-on-water coupling; it "
                        + "needs the custom SimDLL, and gas does not push on water");
                }
                return false;
            }
            SimTunableResult r = Hydrostatics.SetGasCoupling(on, Owner);
            if (r != SimTunableResult.Applied)
            {
                Debug.LogWarning("[RealWater] HydroGasCoupling = " + (on ? 1 : 0) + " was refused: " + r);
                return false;
            }
            Debug.Log("[RealWater] gas on water " + (on ? "ON" : "off") + " (" + why + ")");
            return true;
        }

        /// <summary>
        /// Enable or disable liquid hydrostatics. Return false and log the reason once if the
        /// loaded SimDLL lacks the required tunables, as with the stock SimDLL.
        /// </summary>
        internal static bool Push(bool on, string why)
        {
            if (!Hydrostatics.Available)
            {
                if (!warnedMissing)
                {
                    warnedMissing = true;
                    Debug.LogWarning("[RealWater] the loaded SimDLL has no L2 hydrostatics; this mod "
                        + "needs the custom SimDLL, and the game's water stays vanilla");
                }
                return false;
            }
            // Disable HydroFaceCap explicitly so the liquid solver can transfer the full amount
            // required to balance connected cells. Limiting each face transfer to the liquid
            // viscosity slows equalization. The solver handles overfull sealed segments without
            // this cap. Tunables are not serialized and may retain values from a different colony
            // in the same process, so reapply the disabled value when enabling Real Water.
            if (on)
            {
                SimTunableResult cap = Hydrostatics.ConfigureSolver(null, null, null, false, Owner);
                if (cap != SimTunableResult.Applied)
                {
                    Debug.LogWarning("[RealWater] HydroFaceCap = 0 was refused: " + cap);
                }
            }
            SimTunableResult r = on ? Hydrostatics.Enable(Owner) : Hydrostatics.Disable(Owner);
            if (r != SimTunableResult.Applied)
            {
                Debug.LogWarning("[RealWater] HydrostaticsEnabled = " + (on ? 1 : 0) + " was refused: " + r);
                return false;
            }
            Debug.Log("[RealWater] water " + (on ? "REAL" : "vanilla") + " (" + why + ")");
            return true;
        }
    }

    /// <summary>
    /// The colony's choice. <c>off</c> rather than <c>on</c> so that a save made before this mod
    /// was added deserializes to "real water", which is what adding the mod asks for.
    /// </summary>
    [SerializationConfig(MemberSerialization.OptIn)]
    public class RealWaterState : KMonoBehaviour
    {
        [Serialize] public bool off;
        /// <summary>Gas on water switched off (0.1.8). <c>false</c> in a save from before 0.1.8,
        /// so it loads with the coupling on, as a new colony does.</summary>
        [Serialize] public bool gasOff;

        internal static RealWaterState Instance { get; private set; }

        protected override void OnSpawn()
        {
            base.OnSpawn();
            Instance = this;
            string why = Switch.VanillaArm ? Switch.VanillaFlag : "the colony's setting";
            Switch.PushGas(Switch.DesiredGas(gasOff), Switch.GasWhy(why));
            Switch.Push(Switch.Desired(off), why);
        }

        protected override void OnCleanUp()
        {
            if (Instance == this)
            {
                Instance = null;
            }
            base.OnCleanUp();
        }
    }

    [HarmonyPatch(typeof(SaveGame), "OnPrefabInit")]
    internal static class SaveGame_OnPrefabInit_RealWater
    {
        private static void Postfix(SaveGame __instance)
        {
            __instance.gameObject.AddOrGet<RealWaterState>();
        }
    }

    /// <summary>
    /// Alt+Shift+W turns real water off and on for this colony, Alt+Shift+A gas on water. Raw key
    /// reads, as Backwards Physics does: Alt+Shift because the bare letters are the game's own
    /// bindings (Backwards Physics holds Alt+Shift+G, H and P).
    /// </summary>
    [HarmonyPatch(typeof(Game), "Update")]
    internal static class Game_Update_RealWater
    {
        private static void Postfix()
        {
            bool keyW = Input.GetKeyDown(KeyCode.W);
            bool keyA = Input.GetKeyDown(KeyCode.A);
            if (!keyW && !keyA)
            {
                return;
            }
            bool alt = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            RealWaterState s = RealWaterState.Instance;
            if (!alt || !shift || s == null)
            {
                return;
            }
            string text;
            if (Switch.VanillaArm)
            {
                text = "Real Water: locked off by " + Switch.VanillaFlag;
            }
            else if (keyA && Switch.NoGasArm)
            {
                text = "Gas on water: locked off by " + Switch.NoGasFlag;
            }
            else if (keyA)
            {
                if (Switch.PushGas(s.gasOff, "Alt+Shift+A"))
                {
                    s.gasOff = !s.gasOff;
                    text = s.gasOff
                        ? "Gas on water: off (pools level as if no gas were over them)"
                        : "Gas on water: ON (an airlock between rooms at different pressures will not sit level)";
                }
                else
                {
                    text = "Gas on water: needs the custom SimDLL";
                }
            }
            else if (Switch.Push(s.off, "Alt+Shift+W"))
            {
                s.off = !s.off;
                text = s.off ? "Water: vanilla" : "Water: REAL (depth is pressure)";
            }
            else
            {
                text = "Real Water: needs the custom SimDLL";
            }
            if (PopFXManager.Instance != null)
            {
                PopFXManager.Instance.SpawnFX(PopFXManager.Instance.sprite_Plus, text, null,
                    PlayerController.GetCursorPos(KInputManager.GetMousePos()), 3f, false, true);
            }
        }
    }
}
