using HarmonyLib;
using KSerialization;
using OniFramework;
using UnityEngine;

namespace BackwardsPhysics
{
    /// <summary>
    /// Expose three custom SimDLL tunables through SimTunables: inverted gravity, reversed cell
    /// heat flow and reversed phase changes. The native simulation applies these effects; this mod
    /// does not move cells in a managed update loop.
    ///
    /// Tunables persist across loads within a game process but are not serialized.
    /// BackwardsPhysicsState saves the switches and reapplies them whenever a colony spawns. All
    /// switches start off in a new colony.
    /// </summary>
    internal static class Switches
    {
        private static ExtOwner owner;

        internal static ExtOwner Owner
        {
            get
            {
                if (!owner.IsValid)
                {
                    owner = SimExtRegistry.ClaimOwner("BackwardsPhysics");
                }
                return owner;
            }
        }

        /// <summary>
        /// Sets one int switch. Returns false, and logs why, when the loaded SimDLL does not have
        /// the row: the stock SimDLL or a custom build without the required tunable.
        /// </summary>
        internal static bool Push(SimTunable id, bool on)
        {
            if (!SimTunables.IsKnown(id))
            {
                Debug.LogWarning("[BackwardsPhysics] the loaded SimDLL has no " + id
                    + " tunable; this mod needs the custom SimDLL");
                return false;
            }
            SimTunableResult result = SimTunables.Set(id, on ? 1 : 0, Owner);
            if (result != SimTunableResult.Applied)
            {
                Debug.LogWarning("[BackwardsPhysics] " + id + " = " + (on ? 1 : 0)
                    + " was refused: " + result);
                return false;
            }
            return true;
        }

        internal static void PushAll(BackwardsPhysicsState s)
        {
            Push(SimTunable.GravityInverted, s.gravity);
            Push(SimTunable.ReverseHeatFlow, s.heat);
            Push(SimTunable.ReversePhaseChanges, s.phase);
            Debug.Log("[BackwardsPhysics] switches pushed: gravity " + OnOff(s.gravity)
                + ", heat " + OnOff(s.heat) + ", phase " + OnOff(s.phase));
        }

        internal static string OnOff(bool on)
        {
            return on ? "BACKWARDS" : "normal";
        }
    }

    /// <summary>
    /// The save's copy of the three switches. Added to the SaveGame object, so it is serialized
    /// with the save and is back before <see cref="OnSpawn"/> runs; a save made without this mod
    /// gets one with every switch off.
    /// </summary>
    [SerializationConfig(MemberSerialization.OptIn)]
    public class BackwardsPhysicsState : KMonoBehaviour
    {
        [Serialize] public bool gravity;
        [Serialize] public bool heat;
        [Serialize] public bool phase;

        internal static BackwardsPhysicsState Instance { get; private set; }

        protected override void OnSpawn()
        {
            base.OnSpawn();
            Instance = this;
            Switches.PushAll(this);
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
    internal static class SaveGame_OnPrefabInit_BackwardsPhysics
    {
        private static void Postfix(SaveGame __instance)
        {
            __instance.gameObject.AddOrGet<BackwardsPhysicsState>();
        }
    }

    /// <summary>The three switches, by name, for the key handler and the showcase rig.</summary>
    internal enum Switch
    {
        Gravity,
        Heat,
        Phase,
    }

    /// <summary>
    /// Turns one switch on or off: pushes the tunable, records it in the save's
    /// <see cref="BackwardsPhysicsState"/>, logs it, and pops the message. The ONE path a switch
    /// changes by, used by the Alt+Shift keys and by <see cref="BackwardsShowcaseRig"/> alike, so
    /// the rig films the same state change a player makes rather than a side door to it.
    /// </summary>
    internal static class Toggles
    {
        internal static bool Get(BackwardsPhysicsState s, Switch which)
        {
            switch (which)
            {
                case Switch.Gravity: return s.gravity;
                case Switch.Heat: return s.heat;
                default: return s.phase;
            }
        }

        /// <summary>
        /// Sets <paramref name="which"/> to <paramref name="on"/>. Returns false, and changes
        /// nothing in the save, when the SimDLL refuses it. The message pops at
        /// <paramref name="popAt"/>, or at the mouse when that is null (a player's key press).
        /// </summary>
        internal static bool Set(BackwardsPhysicsState s, Switch which, bool on, Vector3? popAt)
        {
            SimTunable id;
            string what, onText, offText;
            switch (which)
            {
                case Switch.Gravity:
                    id = SimTunable.GravityInverted; what = "Gravity";
                    onText = "water falls up"; offText = "water falls down";
                    break;
                case Switch.Heat:
                    id = SimTunable.ReverseHeatFlow; what = "Heat";
                    onText = "flows from cold to hot"; offText = "flows from hot to cold";
                    break;
                default:
                    id = SimTunable.ReversePhaseChanges; what = "Phase changes";
                    onText = "boiling freezes, freezing boils"; offText = "normal";
                    break;
            }
            if (!Switches.Push(id, on))
            {
                Pop(what + ": needs the custom SimDLL", popAt);
                return false;
            }
            switch (which)
            {
                case Switch.Gravity: s.gravity = on; break;
                case Switch.Heat: s.heat = on; break;
                default: s.phase = on; break;
            }
            string text = what + (on ? " BACKWARDS: " + onText : " normal: " + offText);
            Debug.Log("[BackwardsPhysics] " + text);
            Pop(text, popAt);
            return true;
        }

        private static void Pop(string text, Vector3? at)
        {
            if (PopFXManager.Instance == null)
            {
                return;
            }
            Vector3 where = at ?? PlayerController.GetCursorPos(KInputManager.GetMousePos());
            PopFXManager.Instance.SpawnFX(PopFXManager.Instance.sprite_Plus, text, null, where, 3f,
                false, true);
        }
    }

    /// <summary>
    /// Alt+Shift+G gravity, Alt+Shift+H heat, Alt+Shift+P phase changes. Raw key reads, as Mod 1's
    /// debug key does, rather than Klei's bindable actions: three joke switches do not need that
    /// machinery. Alt+Shift because the bare F keys are the game's overlays (the old Updraft
    /// Water F8 was the Decor overlay key).
    /// </summary>
    [HarmonyPatch(typeof(Game), "Update")]
    internal static class Game_Update_BackwardsPhysics
    {
        private static void Postfix()
        {
            bool alt = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            if (!alt || !shift)
            {
                return;
            }
            BackwardsPhysicsState s = BackwardsPhysicsState.Instance;
            if (s == null)
            {
                return;
            }
            if (Input.GetKeyDown(KeyCode.G))
            {
                Toggles.Set(s, Switch.Gravity, !s.gravity, null);
            }
            else if (Input.GetKeyDown(KeyCode.H))
            {
                Toggles.Set(s, Switch.Heat, !s.heat, null);
            }
            else if (Input.GetKeyDown(KeyCode.P))
            {
                Toggles.Set(s, Switch.Phase, !s.phase, null);
            }
        }
    }
}
