using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace Mod1ThermoFluid
{
    /// <summary>
    /// Behavior LIVE: a gas filter
    /// stalled for good once its non-filtered output pipe held any gas. Vanilla
    /// <c>ElementFilter.OnConduitTick</c> moves the input packet only into an EMPTY destination
    /// (the game's ElementFilter, <c>contents2.mass &lt;= 0f</c>). This mod keeps a tank's input
    /// pipe at the tank's pressure (<see cref="GasMixtureTankComponent"/>, Compressor.cs ~:785-817,
    /// then <c>GasMixtureFacade.EqualizePipeNetwork</c>), so a filter whose other output feeds a
    /// managed tank never sees that output empty: the first packet for it waits forever and every
    /// filtered packet behind it waits too. On the lander a 25 kg N2 canister jammed the O2 line
    /// to the suit docks this way.
    ///
    /// Fixed with bridge semantics: the destination may also hold THE SAME element with room
    /// left, and <c>ConduitFlow.AddElement</c> merges into it up to <c>MaxMass</c> exactly as
    /// <c>ConduitBridge.ConduitUpdate</c> already does (ConduitBridge). One transpiler on
    /// the one comparison: <c>contents2.mass</c> is read through <see cref="DestinationMass"/>,
    /// which reports 0 for a same-element gas destination below the cap and the real mass
    /// otherwise. A different element still waits, because <c>AddElement</c> refuses it
    /// (ConduitFlow), and so it should: a packet holds one element.
    ///
    /// GAS ONLY. Liquid lines keep vanilla's 10 kg cap and are not held at pressure by this mod
    /// (<see cref="ConduitFlow_Constructor_MaxMass"/>), so the empty-only rule never jams them
    /// this way; the solid branch is a different code path and untouched.
    ///
    /// THROUGHPUT CHANGE, every gas filter: vanilla moves at most one packet per tick and only
    /// into an empty cell; now a filter also tops up a partly filled same-element cell, so a
    /// filter feeding a slow or back-pressured line passes more gas per tick, up to the cap. A
    /// filter feeding a free-flowing line (its output empty each tick) behaves as before. The
    /// "conduit blocked" status item (UpdateConduitBlockedStatus, ElementFilter)
    /// still reads the filtered output's emptiness and is left as vanilla.
    ///
    /// Behavior: the merge above had no pressure
    /// test. <see cref="DestinationMass"/> opened the destination whenever it held less than the
    /// 8 kg cap, and vanilla's <c>AddElement</c> call (ElementFilter) then moved the whole
    /// input packet, so a filter topped its output run's tiles toward 8 kg, about 62 MPa of O2,
    /// over the 60.79 MPa pipe rating, whatever the input run held. On the lander the He filter's
    /// output (271,49) took the clean vent run (net 6) to 597 kPa while the regulated reserve
    /// bridge into the same run held at its 300 kPa setting. The register's old same behavior row, "fills
    /// its output toward full", described neither game: vanilla fills only an empty output, and
    /// Stationeers pumps at a pressure rate (below), not to a mass cap.
    ///
    /// Fixed in Mod with the bridge's valve rule (<see cref="ConduitBridge_ConduitUpdate_OneWay.Level"/>,
    /// GasBridgeOneWayPatch.cs): the gas <c>AddElement</c> call goes through <see cref="AddLevelled"/>, which
    /// moves nothing unless the input run's pressure is above the destination run's and at most the
    /// mass that levels the two. The move is still vanilla's, so germs and temperature merge as
    /// before; only its amount is capped. Ticks are counted in <see cref="Held"/>,
    /// <see cref="Levelled"/> and <see cref="Unread"/>.
    ///
    /// Behavior:
    /// - Stationeers <c>FiltrationMachineBase.OnAtmosphericTick</c> (Stationeers /// Assets.Scripts.Objects.Pipes/FiltrationMachineBase) is a powered pump:
    /// <c>inputPressureDelta = input - max(output, output2)</c> is clamped at 0 and mapped onto
    /// <c>[PressurePerTick, MAXPressureGasPipe / 3]</c> (AtmosphereHelper), so it moves
    /// at least <c>PressurePerTick</c> every tick even into a higher output, and only the pipe
    /// rating (Chemistry, 60.79 MPa, where the pipe bursts) stops it. This filter levels
    /// like a valve instead: it moves only while the input run is above the destination run and
    /// stops at equal pressure.: valve now; the exact Stationeers pump, uncapped, is a later change.
    /// - Stationeers never waits for an empty output. same behavior: the filter fills a partly full
    /// same-element output.
    /// - Stationeers subtracts the higher of BOTH outputs, because its tick splits one mixture
    /// across both. An ONI packet holds one element and goes to one port per tick, so only the
    /// port receiving it is compared. game-specific behavior (ONI's conduit packet).
    /// - Stationeers outputs hold mixtures; an ONI conduit packet holds one element, so a
    /// different element still waits. game-specific behavior (ONI's conduit packet).
    /// - Rate: this filter closes half the pressure gap per conduit tick, as the bridge does;
    /// Stationeers' rate is the pump mapping above. Part of the design choice row; unverified
    /// whether the rate is visible in play.
    /// - Vanilla ONI's empty-only rule and full-packet move: diverged, for gas, as above. Forced
    /// by this mod's 8 kg cells and pressure-held tank lines; liquid stays vanilla.
    /// </summary>
    [HarmonyPatch(typeof(ElementFilter), "OnConduitTick")]
    internal static class ElementFilter_OnConduitTick_Merge
    {
        private static readonly MethodInfo GetMass =
            AccessTools.PropertyGetter(typeof(ConduitFlow.ConduitContents), nameof(ConduitFlow.ConduitContents.mass));

        private static readonly MethodInfo GetFlowManager =
            AccessTools.Method(typeof(Conduit), nameof(Conduit.GetFlowManager), new[] { typeof(ConduitType) });

        /// <summary>ConduitFlow.MaxMass is private (ConduitFlow); the cap this mod raises.</summary>
        private static readonly AccessTools.FieldRef<ConduitFlow, float> MaxMass =
            AccessTools.FieldRefAccess<ConduitFlow, float>("MaxMass");

        private static readonly MethodInfo Gate =
            AccessTools.Method(typeof(ElementFilter_OnConduitTick_Merge), nameof(DestinationMass));

        private static readonly MethodInfo AddElement = AccessTools.Method(typeof(ConduitFlow),
            nameof(ConduitFlow.AddElement),
            new[] { typeof(int), typeof(SimHashes), typeof(float), typeof(float), typeof(byte), typeof(int) });

        private static readonly MethodInfo AddLevelledMethod =
            AccessTools.Method(typeof(ElementFilter_OnConduitTick_Merge), nameof(AddLevelled));

        /// <summary>ElementFilter.inputCell is private (ElementFilter).</summary>
        private static readonly AccessTools.FieldRef<ElementFilter, int> InputCell =
            AccessTools.FieldRefAccess<ElementFilter, int>("inputCell");

        /// <summary>Gas filter moves that moved nothing: the input run was not above the destination run.</summary>
        public static long Held;

        /// <summary>Gas filter moves capped at the levelling mass (input run above the destination run).</summary>
        public static long Levelled;

        /// <summary>Gas filter moves that kept vanilla's amount: a run was unreadable or the gas has no molar mass.</summary>
        public static long Unread;

        /// <summary>Gas filter ticks that moved the input run's mixture between managed runs (Mod 1 0.6.19).</summary>
        public static long MixtureMoves;

        private static readonly AccessTools.FieldRef<ElementFilter, int> OutputCell =
            AccessTools.FieldRefAccess<ElementFilter, int>("outputCell");

        private static readonly AccessTools.FieldRef<ElementFilter, int> FilteredCell =
            AccessTools.FieldRefAccess<ElementFilter, int>("filteredCell");

        private static readonly AccessTools.FieldRef<ElementFilter, Operational> OperationalOf =
            AccessTools.FieldRefAccess<ElementFilter, Operational>("operational");

        private static readonly AccessTools.FieldRef<ElementFilter, Filterable> FilterableOf =
            AccessTools.FieldRefAccess<ElementFilter, Filterable>("filterable");

        private static readonly System.Action<ElementFilter> UpdateBlockedStatus =
            AccessTools.MethodDelegate<System.Action<ElementFilter>>(
                AccessTools.Method(typeof(ElementFilter), "UpdateConduitBlockedStatus"));

        /// <summary>
        /// Mod: a GAS filter whose
        /// input or output run is managed moves the input run's MIXTURE (<see cref="GasRunMover"/>): the selected gas
        /// to the filtered port's run, everything else to the output's, gated on the input run above the higher of the
        /// two, as Stationeers' <c>FiltrationMachineBase.OnAtmosphericTick</c> (FiltrationMachineBase)
        /// does. Vanilla's tick (ElementFilter) moved the input TILE's packet and so waited forever when a
        /// levelled mixture put a different species on the destination tile. The
        /// status update and <c>operational.SetActive</c> are vanilla's (ElementFilter). Any other filter,
        /// and a run that cannot be read, runs vanilla's tick with the transpiled gate below.
        /// </summary>
        internal static bool Prefix(ElementFilter __instance)
        {
            if (__instance.portInfo == null || __instance.portInfo.conduitType != ConduitType.Gas || Game.Instance == null)
            {
                return true;
            }
            int input = InputCell(__instance);
            int output = OutputCell(__instance);
            int filtered = FilteredCell(__instance);
            if (!GasRunMover.IsManaged(input, output) && !GasRunMover.IsManaged(filtered, Grid.InvalidCell))
            {
                return true;
            }
            ConduitFlow flow = Game.Instance.gasConduitFlow;
            if (!flow.HasConduit(input) || !flow.HasConduit(output))
            {
                return true;
            }
            Operational operational = OperationalOf(__instance);
            Filterable filterable = FilterableOf(__instance);
            Element selected = filterable != null ? ElementLoader.GetElement(filterable.SelectedTag) : null;
            UpdateBlockedStatus(__instance);
            bool moved = false;
            if (operational == null || operational.IsOperational)
            {
                int split = selected != null ? filtered : Grid.InvalidCell;
                GasRunMover.Move(input, output, split, selected != null ? selected.id : SimHashes.Vacuum, 0f,
                    float.MaxValue, out GasRunMover.Outcome outcome, out float outKg, out float splitKg);
                switch (outcome)
                {
                    case GasRunMover.Outcome.Unread: Unread++; return true;
                    case GasRunMover.Outcome.Moved: Levelled++; MixtureMoves++; moved = true; break;
                    default: Held++; break;
                }
            }
            operational?.SetActive(moved);
            return false;
        }

        /// <summary>
        /// Stands in for the filter's <c>flowManager.AddElement(num,...)</c> call (ElementFilter), with the
        /// filter itself pushed last. Gas: the mass is capped at the mass that levels the input run into the
        /// destination run (<see cref="ConduitBridge_ConduitUpdate_OneWay.Level"/>, no setting), 0 when the input is
        /// not above it. Liquid: vanilla's call unchanged.
        /// </summary>
        internal static float AddLevelled(ConduitFlow flow, int cell, SimHashes element, float mass, float temperature,
            byte diseaseIdx, int diseaseCount, ElementFilter filter)
        {
            if (filter != null && mass > 0f && Game.Instance != null && flow == Game.Instance.gasConduitFlow)
            {
                float level = ConduitBridge_ConduitUpdate_OneWay.Level(InputCell(filter), cell, element, temperature, 0f,
                    out ConduitBridge_ConduitUpdate_OneWay.LevelOutcome outcome);
                switch (outcome)
                {
                    case ConduitBridge_ConduitUpdate_OneWay.LevelOutcome.Unread: Unread++; break;
                    case ConduitBridge_ConduitUpdate_OneWay.LevelOutcome.Levelled: Levelled++; break;
                    default: Held++; break;
                }
                if (level <= 0f)
                {
                    return 0f;
                }
                if (level < mass)
                {
                    mass = level;
                }
            }
            return flow.AddElement(cell, element, mass, temperature, diseaseIdx, diseaseCount);
        }

        /// <summary>
        /// The mass the filter's empty test sees for its destination: 0 when the destination is a
        /// gas conduit holding the input's element below the cap (so AddElement can merge), the
        /// real mass otherwise.
        /// </summary>
        internal static float DestinationMass(ConduitFlow.ConduitContents destination,
            ConduitFlow.ConduitContents input, ConduitFlow flow)
        {
            if (destination.mass > 0f
                && destination.element == input.element
                && Game.Instance != null && flow == Game.Instance.gasConduitFlow
                && destination.mass < MaxMass(flow))
            {
                return 0f;
            }
            return destination.mass;
        }

        /// <summary>
        /// Rewrites <c>ldloca dest; call get_mass</c> (the one <c>get_mass</c> followed by
        /// <c>ldc.r4 0; bgt.un</c>) into <c>ldloc dest; ldloc input; ldloc flow; call
        /// DestinationMass</c>. <c>input</c> is the local whose <c>get_mass</c> is tested with
        /// <c>ble.un</c> just before; <c>flow</c> is the local <c>Conduit.GetFlowManager</c> is
        /// stored into. Anything not found as expected leaves the method unchanged and says so.
        /// </summary>
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = new List<CodeInstruction>(instructions);
            object flowLocal = null, inputLocal = null;
            int at = -1;
            for (int i = 0; i + 3 < code.Count; i++)
            {
                if (flowLocal == null && code[i].Calls(GetFlowManager) && code[i + 1].IsStloc())
                {
                    flowLocal = code[i + 1].operand ?? StlocIndex(code[i + 1].opcode);
                }
                if (i > 0 && code[i].Calls(GetMass) && code[i + 1].opcode == OpCodes.Ldc_R4
                    && (float)code[i + 1].operand == 0f && code[i - 1].opcode.Name.StartsWith("ldloca"))
                {
                    OpCode branch = code[i + 2].opcode;
                    if (branch == OpCodes.Ble_Un || branch == OpCodes.Ble_Un_S)
                    {
                        inputLocal = code[i - 1].operand;
                    }
                    else if ((branch == OpCodes.Bgt_Un || branch == OpCodes.Bgt_Un_S) && at < 0)
                    {
                        at = i;
                    }
                }
            }
            if (at < 0 || inputLocal == null || flowLocal == null)
            {
                Debug.LogWarning("[Mod1ThermoFluid] ElementFilter merge patch: pattern not found (dest "
                    + (at >= 0) + ", input " + (inputLocal != null) + ", flow " + (flowLocal != null)
                    + "); gas filters keep vanilla's empty-only rule");
                return code;
            }
            // Mod: the first ConduitFlow.AddElement after the gate (ElementFilter; the solid branch
            // calls SolidConduitFlow) becomes AddLevelled, with the filter pushed as its last argument.
            int add = -1;
            for (int i = at + 1; i < code.Count; i++)
            {
                if (code[i].Calls(AddElement))
                {
                    add = i;
                    break;
                }
            }
            if (add < 0)
            {
                Debug.LogWarning("[Mod1ThermoFluid] ElementFilter merge patch: AddElement not found; gas filters keep "
                    + "vanilla's empty-only rule");
                return code;
            }
            code[at - 1].opcode = OpCodes.Ldloc_S;
            code[at] = Load(inputLocal);
            code.InsertRange(at + 1, new[]
            {
                Load(flowLocal),
                new CodeInstruction(OpCodes.Call, Gate),
            });
            add += 2;
            var self = new CodeInstruction(OpCodes.Ldarg_0);
            self.labels.AddRange(code[add].labels);
            self.blocks.AddRange(code[add].blocks);
            code[add] = new CodeInstruction(OpCodes.Call, AddLevelledMethod);
            code.Insert(add, self);
            Debug.Log("[Mod1ThermoFluid] ElementFilter merge patch: gas filters merge into a same-element output and "
                + "level by pressure");
            return code;
        }

        private static CodeInstruction Load(object local)
        {
            return local is int index ? CodeInstruction.LoadLocal(index) : new CodeInstruction(OpCodes.Ldloc_S, local);
        }

        private static object StlocIndex(OpCode op)
        {
            if (op == OpCodes.Stloc_0) return 0;
            if (op == OpCodes.Stloc_1) return 1;
            if (op == OpCodes.Stloc_2) return 2;
            if (op == OpCodes.Stloc_3) return 3;
            return null;
        }
    }
}
