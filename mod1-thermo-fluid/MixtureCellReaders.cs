using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using OniFramework;
using UnityEngine;

namespace Mod1ThermoFluid
{
    /// <summary>
    /// Two vanilla readers of the frozen vanilla grid, fixed where they read it. A promoted mixture cell reads Grid.Mass 0 and a Vacuum element
    /// in the vanilla grid (the same reason as <see cref="HoverTextHelper_MassStringsReadOnly"/>).
    /// Grid.Mass is a native-memory indexer, so there is no one upstream point to patch; these
    /// are the two sites a cabin thermostat loop needs.
    ///
    /// * SpaceHeater.MonitorHeating (the game's SpaceHeater) counts a cell only when
    /// Grid.Mass &gt; minimumCellMass and Grid.Element IsGas. In a promoted room every
    /// cell fails, so the heater sits in online.undermassgas and draws 0 W.
    /// * LogicTemperatureSensor.Sim200ms (the game's LogicTemperatureSensor) samples
    /// only when Grid.Mass &gt; 0. In a promoted cell it never samples, never reaches
    /// its averaging pass, and so never toggles.
    ///
    /// Both read the mixture through <see cref="GasMixtureFacade"/> (total mass from
    /// TryGetDominant, temperature from TryGetTemperature) only when the building's own cell is
    /// room-owned; every other cell and every other world keeps vanilla's code unchanged.
    /// </summary>
    internal static class MixtureCellReaders
    {
        private static readonly List<int> Cells = new List<int>();

        // Same numbering as SpaceHeater.MonitorState (private enum, the game's SpaceHeater).
        private const int ReadyToHeat = 0;
        private const int TooHot = 1;
        private const int NotEnoughGas = 3;

        /// <summary>
        /// The mixture-aware MonitorHeating for a gas heater whose cell is room-owned. Returns
        /// false (run vanilla) for a liquid heater, a vanilla-owned cell, or any error.
        /// Cells that are not room-owned keep vanilla's own test.
        /// </summary>
        internal static bool TryMonitorHeating(SpaceHeater heater, out int state)
        {
            state = ReadyToHeat;
            if (heater.heatLiquid)
            {
                return false;
            }
            try
            {
                int origin = Grid.PosToCell(heater.transform.GetPosition());
                if (!GasMixtureFacade.IsRoomOwned(origin))
                {
                    return false;
                }
                Cells.Clear();
                GameUtil.GetNonSolidCells(origin, heater.radius, Cells);
                int count = 0;
                float sum = 0f;
                foreach (int cell in Cells)
                {
                    if (GasMixtureFacade.IsRoomOwned(cell))
                    {
                        if (GasMixtureFacade.TryGetDominant(cell, out ushort dominant, out float kg)
                            && kg > heater.minimumCellMass
                            && ElementLoader.elements[dominant].IsGas
                            && GasMixtureFacade.TryGetTemperature(cell, out float t))
                        {
                            count++;
                            sum += t;
                        }
                    }
                    else if (Grid.Mass[cell] > heater.minimumCellMass && Grid.Element[cell].IsGas)
                    {
                        count++;
                        sum += Grid.Temperature[cell];
                    }
                }
                if (count == 0)
                {
                    state = NotEnoughGas;
                }
                else if (heater.hasTargetTemperature && sum / count >= heater.TargetTemperature)
                {
                    state = TooHot;
                }
                return true;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[Mod1ThermoFluid] heater mixture read failed, vanilla check runs: " + e.Message);
                return false;
            }
        }
    }

    /// <summary>
    /// Inserts, at the top of MonitorHeating: <c>if (MixtureCellReaders.TryMonitorHeating(this,
    /// out int s)) return (MonitorState)s;</c>. A transpiler only because MonitorState is a
    /// private enum a Prefix cannot name; the enum is int32 in IL, so the int returns as-is.
    /// </summary>
    [HarmonyPatch(typeof(SpaceHeater), "MonitorHeating")]
    internal static class SpaceHeater_MonitorHeating_Mixture
    {
        private static readonly MethodInfo Try =
            AccessTools.Method(typeof(MixtureCellReaders), nameof(MixtureCellReaders.TryMonitorHeating));

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator il)
        {
            var code = new List<CodeInstruction>(instructions);
            if (code.Count == 0 || Try == null)
            {
                Debug.LogWarning("[Mod1ThermoFluid] heater mixture patch: method body or helper missing; vanilla check only");
                return code;
            }
            LocalBuilder state = il.DeclareLocal(typeof(int));
            Label vanilla = il.DefineLabel();
            code[0].labels.Add(vanilla);
            code.InsertRange(0, new[]
            {
                new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Ldloca_S, state),
                new CodeInstruction(OpCodes.Call, Try),
                new CodeInstruction(OpCodes.Brfalse_S, vanilla),
                new CodeInstruction(OpCodes.Ldloc_S, state),
                new CodeInstruction(OpCodes.Ret),
            });
            Debug.Log("[Mod1ThermoFluid] heater mixture patch: gas heaters read promoted-room cells");
            return code;
        }
    }

    /// <summary>
    /// Replace only Sim200ms sampling for a temperature sensor in a room-owned cell. Sample the
    /// mixture temperature once per tick while mixture mass is present. Keep the vanilla averaging
    /// and toggle logic, which does not read the grid.
    /// </summary>
    [HarmonyPatch(typeof(LogicTemperatureSensor), nameof(LogicTemperatureSensor.Sim200ms))]
    internal static class LogicTemperatureSensor_Sim200ms_Mixture
    {
        private static readonly AccessTools.FieldRef<LogicTemperatureSensor, int> Counter =
            AccessTools.FieldRefAccess<LogicTemperatureSensor, int>("simUpdateCounter");
        private static readonly AccessTools.FieldRef<LogicTemperatureSensor, bool> Dirty =
            AccessTools.FieldRefAccess<LogicTemperatureSensor, bool>("dirty");
        private static readonly AccessTools.FieldRef<LogicTemperatureSensor, float[]> Samples =
            AccessTools.FieldRefAccess<LogicTemperatureSensor, float[]>("temperatures");

        private static bool Prefix(LogicTemperatureSensor __instance)
        {
            try
            {
                int counter = Counter(__instance);
                if (counter >= 8 || Dirty(__instance))
                {
                    return true;
                }
                int cell = Grid.PosToCell(__instance);
                if (!GasMixtureFacade.IsRoomOwned(cell))
                {
                    return true;
                }
                if (GasMixtureFacade.TryGetDominant(cell, out _, out float kg) && kg > 0f
                    && GasMixtureFacade.TryGetTemperature(cell, out float t))
                {
                    Samples(__instance)[counter] = t;
                    Counter(__instance) = counter + 1;
                }
                return false;
            }
            catch
            {
                return true;
            }
        }
    }
}
