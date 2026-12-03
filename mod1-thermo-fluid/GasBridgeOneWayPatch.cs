using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using KSerialization;
using OniFramework;
using UnityEngine;

namespace Mod1ThermoFluid
{
    /// <summary>
    /// Behavior LIVE: a gas bridge pumped its input network into its output network with no pressure check until the output
    /// pipe burst. Vanilla <c>ConduitBridge.ConduitUpdate</c> (the game's ConduitBridge) moves whatever
    /// <c>ConduitFlow.AddElement</c> accepts at the output cell. This mod raises a gas cell's cap to 8 kg
    /// (<see cref="ConduitFlow_Constructor_MaxMass"/>, ConduitFlowPatch) and levels every managed run, so a
    /// bridge fed from a pressure-held tank line keeps adding until each of the output run's tiles holds 8 kg, about
    /// 62 MPa of O2 at room temperature, over fw <c>PipeNetworkFacade.MaxGasPipePressurePa</c> (60.79 MPa). On the
    /// lander the reserve bridge (Mod 3 LanderHeFilter.ReserveBridgeAt, out at (269,46)) filled the 14-tile clean
    /// vent run to 111.7 kg and burst it; with that run full the He filter's output was blocked, the scrubber's clean
    /// line stalled, the intake pipe rose past the program's LOOPKPA and the CO2 loop stopped.
    ///
    /// Fixed with valve semantics, GAS ONLY: a gas bridge moves gas only while its input run's pressure is above its
    /// output run's, and only the mass that levels the two (<c>GasMixtureFacade.EqualizeSingleSpeciesMass</c>, the
    /// kernel the tank ports use, Compressor.cs Dispense), so it stops at equal pressure. The amount goes through
    /// vanilla's own hook, <c>ConduitBridgeBase.desiredMassTransfer</c>: vanilla still does the move, the germs and
    /// the flow accumulator. A delegate another component already put there (a Limit Valve combines its own,
    /// LimitValve) still runs first and the bridge moves the smaller of the two amounts.
    ///
    /// The amount: the two runs are read with <c>PipeNetworkFacade.TryReadNetwork</c> (cached cells, no allocation).
    /// The packet carries one species, so each run's moles are priced as that species' mass (moles times its molar
    /// mass, the molar mass <c>PipeNetworkFacade.MolesOf</c> prices it at, so the kernel sees the same pressure the
    /// reading reports), and the kernel returns the mass that halves the pressure gap this tick. The move is capped
    /// at the input tile's packet, as vanilla's is. A run that cannot be read, or a gas with no molar mass, keeps
    /// vanilla's amount and is counted in <see cref="Unread"/>.
    ///
    /// Behavior:
    /// - Stationeers <c>OneWayValve.OnAtmosphericTick</c> (Stationeers Assets.Scripts.Objects.Pipes/
    /// OneWayValve) calls <c>AtmosphereHelper.MoveToEqualize(InputNetwork.Atmosphere,
    /// OutputNetwork.Atmosphere, PressurekPa.MaxValue, All)</c>: gas moves input to output while the input's
    /// pressure is higher and stops at equal. same behavior: the gate and the stop.
    /// - Stationeers moves the whole mixture; an ONI conduit packet holds one element, so one species moves per
    /// tick, priced against each run's total pressure. game-specific behavior (ONI's conduit packet). Mod: between
    /// MANAGED runs the bridge moves the whole mixture (<see cref="GasRunMover"/>), so there it MATCHES; this row
    /// now holds only for runs Mod 1 does not level.
    /// - Stationeers equalizes in one atmospheric tick; the kernel closes half the gap per conduit tick, as this
    /// mod's tank ports do. Unverified whether the rate is visible in play; not a claim.
    /// - Vanilla ONI's bridge has no pressure test at all: diverged, for gas, as above. Forced by this mod's
    /// 8 kg cells and pressure-held runs, where vanilla's rule bursts the output.
    /// - Liquid and solid bridges: untouched, vanilla. Whether a liquid bridge needs the same rule is unverified.
    /// </summary>
    [HarmonyPatch(typeof(ConduitBridge), "ConduitUpdate")]
    internal static class ConduitBridge_ConduitUpdate_OneWay
    {
        /// <summary>Gas bridge ticks that moved nothing because the input run was not above the output run.</summary>
        public static long Held;

        /// <summary>Gas bridge ticks that moved the levelling amount (input above output).</summary>
        public static long Levelled;

        /// <summary>Gas bridge ticks that moved nothing because the output run had reached the bridge's setting.</summary>
        public static long Regulated;

        /// <summary>Gas bridge ticks that fell back to vanilla's amount: a run was unreadable or the gas has no molar mass.</summary>
        public static long Unread;

        private static readonly AccessTools.FieldRef<ConduitBridge, int> InputCell =
            AccessTools.FieldRefAccess<ConduitBridge, int>("inputCell");

        private static readonly AccessTools.FieldRef<ConduitBridge, int> OutputCell =
            AccessTools.FieldRefAccess<ConduitBridge, int>("outputCell");

        /// <summary>Gas bridge ticks that moved the input run's mixture between managed runs (Mod 1 0.6.19).</summary>
        public static long MixtureMoves;

        private static readonly AccessTools.FieldRef<ConduitBridge, HandleVector<int>.Handle> Accumulator =
            AccessTools.FieldRefAccess<ConduitBridge, HandleVector<int>.Handle>("accumulator");

        private static readonly ConditionalWeakTable<ConduitBridge, Leveller> Installed =
            new ConditionalWeakTable<ConduitBridge, Leveller>();

        private static bool reported;

        /// <summary>
        /// Keeps this bridge's levelling delegate in place. Checked each tick rather than once at spawn, so a
        /// component that sets or combines its own delegate after the bridge spawned (LimitValve.OnSpawn) is wrapped
        /// too, whichever spawned first. One reference compare when nothing changed.
        /// </summary>
        internal static bool Prefix(ConduitBridge __instance, float dt)
        {
            if (__instance.type != ConduitType.Gas)
            {
                return true;
            }
            Leveller leveller = Installed.GetValue(__instance, bridge => new Leveller(bridge));
            ConduitBridgeBase.DesiredMassTransfer current = __instance.desiredMassTransfer;
            if (!ReferenceEquals(current, leveller.Delegate))
            {
                leveller.Inner = (ConduitBridgeBase.DesiredMassTransfer)Delegate.Remove(current, leveller.Delegate);
                __instance.desiredMassTransfer = leveller.Delegate;
                if (!reported)
                {
                    reported = true;
                    Debug.Log("[Mod1ThermoFluid] gas bridges level one way: a gas bridge moves gas only while its input "
                        + "run's pressure is above its output run's");
                }
            }
            // Mod 1 0.6.19: between managed runs the bridge moves the input run's mixture (GasRunMover), not the input
            // tile's packet, which vanilla AddElement refuses on a tile holding another species of the mixture.
            int inputCell = InputCell(__instance);
            int outputCell = OutputCell(__instance);
            if (Game.Instance == null || !GasRunMover.IsManaged(inputCell, outputCell))
            {
                return true;
            }
            ConduitFlow flow = Game.Instance.gasConduitFlow;
            if (!flow.HasConduit(inputCell) || !flow.HasConduit(outputCell))
            {
                return true;
            }
            return !leveller.MoveMixture(dt, flow, inputCell, outputCell);
        }

        /// <summary>
        /// The mass that levels the input run into the output run this tick: 0 unless the input's pressure is above
        /// the output's, else the kernel's levelling mass. <see cref="float.MaxValue"/> (vanilla's amount) when a run
        /// cannot be read.
        /// </summary>
        internal static float LevelMass(int inputCell, int outputCell, SimHashes element, float packetTemperatureK,
            float settingPa)
        {
            float kg = Level(inputCell, outputCell, element, packetTemperatureK, settingPa, out LevelOutcome outcome);
            switch (outcome)
            {
                case LevelOutcome.Unread: Unread++; break;
                case LevelOutcome.Held: Held++; break;
                case LevelOutcome.Regulated: Regulated++; break;
                default: Levelled++; break;
            }
            return kg;
        }

        /// <summary>What <see cref="Level"/> decided, so each caller counts its own ticks.</summary>
        internal enum LevelOutcome
        {
            Unread,
            Held,
            Regulated,
            Levelled,
        }

        /// <summary>
        /// <see cref="LevelMass"/> without the bridge counters. Mod 1 0.6.18: the gas filter levels through this too
        /// (<see cref="ElementFilter_OnConduitTick_Merge"/>), counted in its own counters.
        /// </summary>
        internal static float Level(int inputCell, int outputCell, SimHashes element, float packetTemperatureK,
            float settingPa, out LevelOutcome outcome)
        {
            if (!PipeNetworkFacade.TryReadNetwork(inputCell, PipeContentType.Gas, out PipeNetworkReading input)
                || !PipeNetworkFacade.TryReadNetwork(outputCell, PipeContentType.Gas, out PipeNetworkReading output))
            {
                outcome = LevelOutcome.Unread;
                return float.MaxValue;
            }
            if (input.PressurePa <= output.PressurePa)
            {
                outcome = LevelOutcome.Held;
                return 0f;
            }
            if (settingPa > 0f && output.PressurePa >= settingPa)
            {
                outcome = LevelOutcome.Regulated;
                return 0f;
            }
            int idx = ElementLoader.GetElementIndex(element);
            float molesPerKg = PipeNetworkFacade.MolesOf(idx, 1f);
            if (molesPerKg <= 0f || input.VolumeLitres <= 0f || output.VolumeLitres <= 0f)
            {
                outcome = LevelOutcome.Unread;
                return float.MaxValue;
            }
            // g/mol, the unit the kernel takes (sim/gas_mixture.h EqualizeSingleSpecies).
            float molarMass = 1000f / molesPerKg;
            float inputTemperatureK = input.TemperatureK > 0f ? input.TemperatureK : packetTemperatureK;
            float outputTemperatureK = output.TemperatureK > 0f ? output.TemperatureK : packetTemperatureK;
            float delta = GasMixtureFacade.EqualizeSingleSpeciesMass(
                molarMass,
                output.TotalMoles / molesPerKg, outputTemperatureK, output.VolumeLitres / 1000f,
                input.TotalMoles / molesPerKg, inputTemperatureK, input.VolumeLitres / 1000f,
                1f);
            if (delta <= 0f)
            {
                outcome = LevelOutcome.Held;
                return 0f;
            }
            if (settingPa > 0f)
            {
                // the corresponding AtmosphereHelper in Stationeers.MoveRegulatedGas, RegulatorType.Upstream: at most the moles that raise
                // the output to the setting, IdealGas.Quantity(setting - output, output volume, input temperature).
                float gasConstant = SimTunables.GetFloat(SimTunable.GasConstantR, Bubbles.GasConstant);
                float toSettingKg = (settingPa - output.PressurePa) * (output.VolumeLitres / 1000f)
                    / (gasConstant * inputTemperatureK) / molesPerKg;
                if (toSettingKg < delta)
                {
                    delta = toSettingKg;
                }
            }
            outcome = LevelOutcome.Levelled;
            return delta;
        }

        /// <summary>
        /// The bridge's output setting in pascals, 0 when it has none (no <see cref="GasBridgeRegulator"/>, or one set
        /// to 0).
        /// </summary>
        private static float SettingPa(GasBridgeRegulator regulator)
        {
            return regulator != null && regulator.SettingKPa > 0f ? regulator.SettingKPa * 1000f : 0f;
        }

        private sealed class Leveller
        {
            private readonly ConduitBridge bridge;

            private readonly GasBridgeRegulator regulator;

            internal readonly ConduitBridgeBase.DesiredMassTransfer Delegate;

            internal ConduitBridgeBase.DesiredMassTransfer Inner;

            internal Leveller(ConduitBridge bridge)
            {
                this.bridge = bridge;
                regulator = bridge.GetComponent<GasBridgeRegulator>();
                Delegate = Transfer;
            }

            private float Transfer(float dt, SimHashes element, float mass, float temperature, byte diseaseIdx,
                int diseaseCount, Pickupable pickupable)
            {
                if (mass <= 0f)
                {
                    return 0f;
                }
                float wanted = mass;
                if (Inner != null)
                {
                    wanted = Mathf.Min(mass, Inner(dt, element, mass, temperature, diseaseIdx, diseaseCount, pickupable));
                    if (wanted <= 0f)
                    {
                        return 0f;
                    }
                }
                if (bridge == null)
                {
                    return wanted;
                }
                return Mathf.Min(wanted, LevelMass(InputCell(bridge), OutputCell(bridge), element, temperature,
                    SettingPa(regulator)));
            }

            /// <summary>
            /// The mixture move between managed runs (<see cref="GasRunMover"/>), in place of vanilla's packet move.
            /// A delegate another component put on the bridge (a Limit Valve) still caps the amount, and the flow
            /// accumulator and <c>OnMassTransfer</c> see the move as vanilla's would (ConduitBridge). Returns
            /// false, so vanilla runs instead, only when a run cannot be read.
            /// </summary>
            internal bool MoveMixture(float dt, ConduitFlow flow, int inputCell, int outputCell)
            {
                ConduitFlow.ConduitContents port = flow.GetContents(inputCell);
                float maxKg = float.MaxValue;
                if (Inner != null && PipeNetworkFacade.TryReadNetwork(inputCell, PipeContentType.Gas,
                        out PipeNetworkReading input) && input.TotalMassKg > 0f)
                {
                    maxKg = Mathf.Min(input.TotalMassKg, Inner(dt, port.element, input.TotalMassKg, port.temperature,
                        port.diseaseIdx, port.diseaseCount, null));
                    if (maxKg <= 0f)
                    {
                        Held++;
                        return true;
                    }
                }
                float moved = GasRunMover.Move(inputCell, outputCell, Grid.InvalidCell, SimHashes.Vacuum,
                    SettingPa(regulator), maxKg, out GasRunMover.Outcome outcome, out float unusedOut,
                    out float unusedSplit);
                switch (outcome)
                {
                    case GasRunMover.Outcome.Unread: Unread++; return false;
                    case GasRunMover.Outcome.Regulated: Regulated++; break;
                    case GasRunMover.Outcome.Moved: Levelled++; MixtureMoves++; break;
                    default: Held++; break;
                }
                if (moved > 0f)
                {
                    Game.Instance.accumulators.Accumulate(Accumulator(bridge), moved);
                    bridge.OnMassTransfer?.Invoke(port.element, moved, port.temperature, byte.MaxValue, 0, null);
                }
                return true;
            }
        }
    }

    /// <summary>
    /// A gas bridge's output setting: with a setting
    /// above 0 the bridge also stops once its output run reaches it, as a Stationeers Pressure Regulator does
    /// (<c>PressureRegulator.OnAtmosphericTick</c>, Stationeers Assets.Scripts.Objects.Pipes/
    /// PressureRegulator, <c>AtmosphereHelper.MoveRegulatedGas</c> RegulatorType.Upstream). 0, the default,
    /// leaves the bridge a plain one-way valve. On every gas bridge and its PrefabAliases copies; saved with the
    /// building. Read and written as the data value "Setting" in kPa (Stationeers' logic type for the regulator's
    /// OutputSetting), so an IC10 chip or another mod sets it by name (Mod 3 sets the lander's reserve bridge,
    /// LanderHeFilter.Configure). Behavior: the lander reserve (590 kg O2 in a 1 m3 tank, ~45 MPa) levelled one way still
    /// holds the cabin vent's run at tank pressure, where the scrubber's clean line (~0.5 MPa) cannot enter it.
    ///
    /// Behavior (on top of <see cref="ConduitBridge_ConduitUpdate_OneWay"/>'s):
    /// - Stationeers' upstream rule: stop at output &gt;= setting, move at most IdealGas.Quantity(setting - output,
    /// output volume, input temperature). same behavior.
    /// - Stationeers' regulator is powered and moves gas even uphill, at its PressurePerTick; this one is passive and
    /// moves only downhill (input above output).: the bridge needs no power or wire, and the lander's reserve always feeds
    /// downhill, so the uphill case does not arise there.
    /// - Downstream regulators (Stationeers' Back Pressure Regulator, RegulatorType.Downstream): not made. Not
    /// needed yet.
    /// - No user menu or side screen for the setting yet; only a data value. Not a claim about play.
    /// </summary>
    [SerializationConfig(MemberSerialization.OptIn)]
    public sealed class GasBridgeRegulator : KMonoBehaviour, IDataDeviceSource
    {
        /// <summary>Stationeers' pipe rating, the setting's ceiling (fw PipeNetworkFacade.MaxGasPipePressurePa).</summary>
        private const float MaxSettingKPa = PipeNetworkFacade.MaxGasPipePressurePa / 1000f;

        [Serialize]
        private float settingKPa;

        public float SettingKPa => settingKPa;

        public void SetSetting(float kPa)
        {
            settingKPa = Mathf.Clamp(float.IsNaN(kPa) ? 0f : kPa, 0f, MaxSettingKPa);
        }

        public void DescribeDataDevice(DataDeviceMap map)
        {
            map.ReadWrite("Setting", () => settingKPa, value => SetSetting((float)value));
        }
    }

    /// <summary>Puts a <see cref="GasBridgeRegulator"/> on the Gas Bridge and its PrefabAliases copies.</summary>
    internal static class GasConduitBridgeConfig_DoPostConfigureComplete
    {
        internal static void Hook() => BuildingConfigEvents.For(GasConduitBridgeConfig.ID).CompleteConfigured += Run;

        private static void Run(GameObject go, BuildingDef def)
        {
            go.AddOrGet<GasBridgeRegulator>();
        }
    }
}
