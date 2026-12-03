using System.Collections.Generic;
using HarmonyLib;
using Ic10;
using KSerialization;
using UnityEngine;

namespace Mod5AutomationIc10
{
    // A door's Stationeers button mode: Mode 0 Operate, 1 Logic, and the Setting a
    // press leaves behind.
    //
    // Stationeers' Door.InteractWith in ButtonMode.Logic does not open the door: a press sets
    // Setting = IsOpen ? 0: 1 and a program decides. ONI has no hand press; a duplicant walking
    // up to a door is the press. DoorTransitionLayer.BeginTransition calls door.Open on every
    // door in the step and holds the duplicant idle until each IsOpen. On a Logic door in its
    // Auto state that call records the press and leaves the door shut, so the duplicant waits
    // at it until a program writes Open 1. A Logic door in Auto that still stands open after a
    // program shut it (closedelay, closeblocked) is not reopened by the call: the duplicant
    // walks through the open doorway and the door finishes closing.
    // A door that is open, or that a program holds open
    // (Opened), is walked through as ever and records no press, as a Stationeers player walks
    // through an open door without touching its button. A locked door is not walked through at all, and Stationeers'
    // press on a locked door fails.
    //
    // Operate (0, the default) is the vanilla door, untouched.
    [SerializationConfig(MemberSerialization.OptIn)]
    public sealed class Ic10DoorLogic : KMonoBehaviour
    {
        [Serialize]
        private int mode;

        [Serialize]
        private double setting;

        private Door door;

        public int Mode => mode;
        public double Setting => setting;

        protected override void OnPrefabInit()
        {
            base.OnPrefabInit();
            door = GetComponent<Door>();
        }

        public void SetMode(double value)
        {
            mode = Ic10DoorButton.ClampMode(value);
        }

        public void SetSetting(double value)
        {
            setting = Ic10DoorButton.ClampSetting(value);
        }

        // The rules are Ic10DoorButton's, which say where each comes from.
        public void OpenWritten(bool open)
        {
            setting = Ic10DoorButton.AfterOpenWritten(mode, setting, open);
        }

        internal void Press()
        {
            setting = Ic10DoorButton.Press(door != null && door.IsOpen());
        }

        // Set by the transition patch around BeginTransition, so a press is a duplicant's
        // Open() and never Door.ApplyRequestedControlState's own Open(); Close() pair.
        internal static bool InTransition;

        internal static readonly AccessTools.FieldRef<Door, int> OpenCount =
            AccessTools.FieldRefAccess<Door, int>("openCount");

        // Duplicants passing through this door now: a DoorTransitionLayer step that found every
        // door in it open at BeginTransition (DoorTransitionLayer, so it was not turned
        // into a wait) and has not reached EndTransition (:72-87, which clears the layer's
        // doors). Such a duplicant is in neither cell's Mover slot until the step ends: a hatch
        // Teleport into the door cell starts on the planet, and the airlock board Locked the
        // exterior door while Marie was in flight, so she landed in a closing door that shut
        // over her. A duplicant
        // held at a shut door is a wait (InterruptOverrideLayer.originalTransition set,
        // TransitionDriver) and is not a passage. Nothing is kept past a
        // step: each read drops an entry whose layer no longer lists this door, has become a
        // wait, or whose duplicant is gone.
        private readonly List<Passage> passages = new List<Passage>(2);

        private struct Passage
        {
            public DoorTransitionLayer Layer;
            public Navigator Navigator;
        }

        private static readonly AccessTools.FieldRef<DoorTransitionLayer, List<INavDoor>> LayerDoors =
            AccessTools.FieldRefAccess<DoorTransitionLayer, List<INavDoor>>("doors");

        private static readonly AccessTools.FieldRef<TransitionDriver.InterruptOverrideLayer, Navigator.ActiveTransition> LayerWait =
            AccessTools.FieldRefAccess<TransitionDriver.InterruptOverrideLayer, Navigator.ActiveTransition>("originalTransition");

        // Called after DoorTransitionLayer.BeginTransition for every door the step holds.
        internal static void BeginPassages(DoorTransitionLayer layer, Navigator navigator)
        {
            List<INavDoor> doors = LayerDoors(layer);
            if (doors.Count == 0 || LayerWait(layer) != null)
            {
                return;
            }
            for (int i = 0; i < doors.Count; i++)
            {
                Door door = doors[i] as Door;
                Ic10DoorLogic logic = door == null ? null : door.GetComponent<Ic10DoorLogic>();
                if (logic != null)
                {
                    logic.AddPassage(layer, navigator);
                }
            }
        }

        private void AddPassage(DoorTransitionLayer layer, Navigator navigator)
        {
            PrunePassages();
            for (int i = 0; i < passages.Count; i++)
            {
                if (passages[i].Layer == layer)
                {
                    return;
                }
            }
            passages.Add(new Passage { Layer = layer, Navigator = navigator });
        }

        internal bool InPassage()
        {
            PrunePassages();
            return passages.Count > 0;
        }

        private void PrunePassages()
        {
            for (int i = passages.Count - 1; i >= 0; i--)
            {
                Passage p = passages[i];
                if (p.Navigator.IsNullOrDestroyed() || LayerWait(p.Layer) != null || !LayerDoors(p.Layer).Contains(door))
                {
                    passages.RemoveAt(i);
                }
            }
        }
    }

    // Every finished door but a sealed one. Not at BuildingLoader.CreateBuildingComplete, where
    // Ic10PortDrive attaches: the door configs add their Door in DoPostConfigureComplete, which
    // runs after it (otherwise no door has the component, and a program stops at its first
    // `s door Mode 1`). ConfigurePost runs once, after every
    // building's DoPostConfigureComplete.
    [HarmonyPatch(typeof(BuildingConfigManager), nameof(BuildingConfigManager.ConfigurePost))]
    internal static class Ic10DoorLogicPrefabPatch
    {
        private static void Postfix()
        {
            foreach (BuildingDef def in Assets.BuildingDefs)
            {
                GameObject complete = def == null ? null : def.BuildingComplete;
                Door door = complete == null ? null : complete.GetComponent<Door>();
                // The ruins' sealed doors open by their own unseal errand, not by a press.
                if (door != null && door.doorType != Door.DoorType.Sealed)
                {
                    complete.AddOrGet<Ic10DoorLogic>();
                }
            }
        }
    }

    [HarmonyPatch(typeof(DoorTransitionLayer), nameof(DoorTransitionLayer.BeginTransition))]
    internal static class DoorTransitionLayer_BeginTransition_Ic10
    {
        private static void Prefix()
        {
            Ic10DoorLogic.InTransition = true;
        }

        private static void Postfix(DoorTransitionLayer __instance, Navigator navigator)
        {
            Ic10DoorLogic.BeginPassages(__instance, navigator);
        }

        private static void Finalizer()
        {
            Ic10DoorLogic.InTransition = false;
        }
    }

    [HarmonyPatch(typeof(Door), nameof(Door.Open))]
    internal static class Door_Open_Ic10
    {
        private static bool Prefix(Door __instance)
        {
            if (!Ic10DoorLogic.InTransition)
            {
                return true;
            }
            Ic10DoorLogic logic = __instance.GetComponent<Ic10DoorLogic>();
            if (logic == null)
            {
                return true;
            }
            bool open = __instance.IsOpen() || __instance.CurrentState == Door.ControlState.Opened;
            if (Ic10DoorButton.Presses(logic.Mode, open))
            {
                logic.Press();
            }
            // Held shut is checked whether or not the door still stands open. A door a
            // program has just shut stays open in closedelay or closeblocked (Door.IsOpen,
            // Door), and vanilla's Open would set isOpen again and swing it back
            // open. Here the duplicant walks through the doorway that is still open, because
            // BeginTransition saw every door IsOpen, and the door goes on closing behind it;
            // while the duplicant stands in it, Door.Controller's closing goes to closeblocked
            // as ever, so nobody is shut in the frame.
            if (!Ic10DoorButton.HoldsShut(logic.Mode, __instance.CurrentState == Door.ControlState.Auto))
            {
                return true;
            }
            // Count the duplicant as vanilla's Open() does, so its Close() at EndTransition
            // balances, and leave isOpen alone.
            Ic10DoorLogic.OpenCount(__instance)++;
            return false;
        }
    }
}
