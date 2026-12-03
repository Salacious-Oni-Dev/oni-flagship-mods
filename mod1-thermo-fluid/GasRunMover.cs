using System.Collections.Generic;
using OniFramework;
using UnityEngine;

namespace Mod1ThermoFluid
{
    /// <summary>
    /// ONE RULE FOR EVERY GAS MOVER BETWEEN TWO MANAGED RUNS.
    ///
    /// Behavior: this mod levels a managed gas run as
    /// ONE MIXTURE, species by tile (fw <c>GasMixtureFacade.LevelGasRun</c>, GasMixtureFacade). The gas
    /// bridge, the gas filter and the carbon scrubber still moved one tile's packet with vanilla
    /// <c>ConduitFlow.AddElement</c>, which refuses any element the destination tile does not already hold
    /// (ConduitFlow). In a levelled mixture the port tile holds whichever species the round robin put
    /// there, so a He tile at the scrubber's clean out refused O2 for 2804 s straight and cabin CO2 rose 0.99 % to 2.4 %.
    /// The scrubber's clean out also had no pressure gate (AirHandling), so it filled its run toward the
    /// 8 kg tile cap (2.03 MPa live).
    ///
    /// Fixed by moving the run's MIXTURE, as Stationeers moves a network's one <c>GasMixture</c>: take moles out of the
    /// input run in proportion to its composition and put each
    /// species into its destination run, which never refuses a
    /// species for the tile under the port. The amount is the bridge's valve rule
    /// (<see cref="ConduitBridge_ConduitUpdate_OneWay.Level"/>): nothing unless the input run is above the destination,
    /// at most the moles that level the two (kernel <c>GasMixtureFacade.EqualizeSingleSpeciesMass</c>), and with a
    /// setting at most the moles that raise the output to it. What a destination cannot take goes back into the input
    /// run, so no gas is made or lost. No new fw surface: both calls exist since fw.
    ///
    /// Used only where a run is already managed (in <c>GasMixtureFacade.ManagedConduitCells</c>), i.e. already one
    /// atmosphere: a vanilla base whose pipes Mod 1 does not level keeps vanilla's packet movers unchanged. The scrubber
    /// is this mod's own building and always uses it.
    ///
    /// Behavior:
    /// - Stationeers <c>OneWayValve.OnAtmosphericTick</c> (Stationeers Assets.Scripts.Objects.Pipes/
    /// OneWayValve, <c>AtmosphereHelper.MoveToEqualize</c>): the whole mixture moves input to output while
    /// the input is higher, stopping at equal. same behavior (was game-specific behavior one-species-per-tick previously).
    /// - Stationeers <c>FiltrationMachineBase.OnAtmosphericTick</c> (FiltrationMachineBase): the gate is
    /// <c>input - max(output, output2)</c>; one taken mixture is split, the filtered gases to Output, the rest to
    /// Output2. same behavior for the gate, the reference output and the split.
    /// - Stationeers' filtration unit is a powered pump that moves at least <c>PressurePerTick</c> even uphill; this
    /// mover levels like a valve..
    /// - Germs: fw <c>RemoveFromGasRun</c> returns parcels without disease and drops the removed share of the run's
    /// germs (GasMixtureFacade). Stationeers has no germs. Vanilla's packet move carried them. Diverges
    /// from vanilla on managed runs only; unverified whether any managed run carries germs in play.
    /// - Amount per tick: the moles that LEVEL the input against the reference run, as Stationeers
    /// <c>AtmosphereHelper.RemoveGasToEqualize</c> (AtmosphereHelper.cs, n = dP / (RT/Vin + RT/Vout)) does for the
    /// OneWayValve. same behavior since Mod: the kernel is called with factor 2, which is the exact level (factor 1
    /// moved half of it; probed against libSimDLL 625d6b93: 140 mol in 12 L-tiles x12 into an empty 14-tile run,
    /// factor 1 = 37.7 mol, factor 2 = 75.4 mol = 140 x 0.14 / 0.26). Behavior : at half the gap per 1 s conduit tick (ConduitFlow) the lander's bridge and He
    /// filter each passed about 0.8 kg/s, under the ~1.5 kg/s that 3 duplicants' CO2 needs at 0.3 %, and cabin CO2
    /// rose to 0.56 %. Offline the full level
    /// holds cabin CO2 near 0.25 %.
    /// - Tick rate: one move per conduit tick (1 s, bridge and filter) or per 200 ms (scrubber, also capped by its
    /// 2 kg/s); Stationeers' atmospheric tick rate unverified.
    /// </summary>
    internal static class GasRunMover
    {
        internal enum Outcome
        {
            /// <summary>A run could not be read; nothing moved.</summary>
            Unread,
            /// <summary>The input run was not above the destination; nothing moved.</summary>
            Held,
            /// <summary>The input run holds no gas; nothing moved.</summary>
            Empty,
            /// <summary>The output had reached the setting; nothing moved.</summary>
            Regulated,
            /// <summary>Gas moved.</summary>
            Moved,
        }

        /// <summary>Kilograms a destination refused and the input run then also refused (should stay 0).</summary>
        public static float LostKg;

        private static readonly List<GasMixtureFacade.GasParcel> Parcels = new List<GasMixtureFacade.GasParcel>();

        private static bool reportedLoss;

        /// <summary>
        /// Kernel factor for <c>EqualizeSingleSpeciesMass</c>: 2 is the exact level (the corresponding RemoveGasToEqualize in Stationeers);
        /// A factor of 1 would move only half the mass needed to equalize the cells.
        /// </summary>
        private const float LevelFactor = 2f;

        /// <summary>True when either cell is part of a gas run Mod 1 already levels as one mixture.</summary>
        internal static bool IsManaged(int cellA, int cellB)
        {
            HashSet<int> managed = GasMixtureFacade.ManagedConduitCells;
            return managed.Contains(cellA) || (cellB != Grid.InvalidCell && managed.Contains(cellB));
        }

        /// <summary>
        /// Moves the input run's mixture: <paramref name="splitElement"/> into <paramref name="splitCell"/>'s run (when
        /// that cell is valid), everything else into <paramref name="outputCell"/>'s run. Gated on the input run's
        /// pressure above the higher of the two outputs; the amount levels the input against that higher output,
        /// capped at <paramref name="maxKg"/> and, with <paramref name="settingPa"/> above 0, at the moles that raise
        /// <paramref name="outputCell"/>'s run to the setting. Returns the kilograms placed; the per-destination
        /// amounts are in <paramref name="outputKg"/> and <paramref name="splitKg"/>.
        /// </summary>
        internal static float Move(int inputCell, int outputCell, int splitCell, SimHashes splitElement, float settingPa,
            float maxKg, out Outcome outcome, out float outputKg, out float splitKg)
        {
            outputKg = 0f;
            splitKg = 0f;
            if (!PipeNetworkFacade.TryReadNetwork(inputCell, PipeContentType.Gas, out PipeNetworkReading input)
                || !PipeNetworkFacade.TryReadNetwork(outputCell, PipeContentType.Gas, out PipeNetworkReading output)
                || input.VolumeLitres <= 0f || output.VolumeLitres <= 0f)
            {
                outcome = Outcome.Unread;
                return 0f;
            }
            if (input.TotalMoles <= 0f || input.TotalMassKg <= 0f)
            {
                outcome = Outcome.Empty;
                return 0f;
            }
            PipeNetworkReading reference = output;
            // The split species is routed to splitCell whether or not a pipe is there: with none, AddToGasRun takes 0
            // and the gas goes back into the input run, so a filter with no filtered pipe holds its gas, as vanilla's
            // does (its AddElement into no conduit moves nothing).
            bool hasSplit = splitCell != Grid.InvalidCell;
            if (hasSplit && PipeNetworkFacade.TryReadNetwork(splitCell, PipeContentType.Gas, out PipeNetworkReading split)
                && split.VolumeLitres > 0f && split.PressurePa > reference.PressurePa)
            {
                reference = split;
            }
            if (input.PressurePa <= reference.PressurePa)
            {
                outcome = Outcome.Held;
                return 0f;
            }
            if (settingPa > 0f && output.PressurePa >= settingPa)
            {
                outcome = Outcome.Regulated;
                return 0f;
            }
            float inputTemperatureK = input.TemperatureK > 0f ? input.TemperatureK : reference.TemperatureK;
            float referenceTemperatureK = reference.TemperatureK > 0f ? reference.TemperatureK : inputTemperatureK;
            if (inputTemperatureK <= 0f)
            {
                outcome = Outcome.Unread;
                return 0f;
            }
            // Moles priced at 1000 g/mol, so the kernel's kilograms are moles (sim/gas_mixture.h EqualizeSingleSpecies
            // converts kg to moles as kg * 1000 / molar mass).
            float moles = GasMixtureFacade.EqualizeSingleSpeciesMass(
                1000f,
                reference.TotalMoles, referenceTemperatureK, reference.VolumeLitres / 1000f,
                input.TotalMoles, inputTemperatureK, input.VolumeLitres / 1000f,
                LevelFactor);
            if (settingPa > 0f)
            {
                // the corresponding AtmosphereHelper in Stationeers.MoveRegulatedGas, RegulatorType.Upstream (see GasBridgeRegulator).
                float gasConstant = SimTunables.GetFloat(SimTunable.GasConstantR, Bubbles.GasConstant);
                float toSetting = (settingPa - output.PressurePa) * (output.VolumeLitres / 1000f)
                    / (gasConstant * inputTemperatureK);
                moles = Mathf.Min(moles, toSetting);
            }
            if (maxKg < float.MaxValue)
            {
                moles = Mathf.Min(moles, maxKg * (input.TotalMoles / input.TotalMassKg));
            }
            if (moles <= 0f)
            {
                outcome = Outcome.Held;
                return 0f;
            }

            Parcels.Clear();
            if (GasMixtureFacade.RemoveFromGasRun(inputCell, moles, Parcels) <= 0f)
            {
                outcome = Outcome.Held;
                return 0f;
            }
            for (int i = 0; i < Parcels.Count; i++)
            {
                GasMixtureFacade.GasParcel parcel = Parcels[i];
                bool toSplit = hasSplit && parcel.Element == splitElement;
                float accepted = GasMixtureFacade.AddToGasRun(toSplit ? splitCell : outputCell, parcel.Element,
                    parcel.MassKg, parcel.TemperatureK);
                if (toSplit)
                {
                    splitKg += accepted;
                }
                else
                {
                    outputKg += accepted;
                }
                float rest = parcel.MassKg - accepted;
                if (rest > 0f)
                {
                    float back = GasMixtureFacade.AddToGasRun(inputCell, parcel.Element, rest, parcel.TemperatureK);
                    if (rest - back > 0f)
                    {
                        LostKg += rest - back;
                        if (!reportedLoss)
                        {
                            reportedLoss = true;
                            Debug.LogWarning("[Mod1ThermoFluid] gas run mover: " + (rest - back) + " kg of "
                                + parcel.Element + " fitted neither its destination nor its input run at cell "
                                + inputCell);
                        }
                    }
                }
            }
            outcome = outputKg + splitKg > 0f ? Outcome.Moved : Outcome.Held;
            return outputKg + splitKg;
        }
    }
}
