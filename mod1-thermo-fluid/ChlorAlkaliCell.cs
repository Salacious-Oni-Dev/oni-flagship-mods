using System.Collections.Generic;
using KSerialization;
using OniFramework;
using TUNING;
using UnityEngine;

namespace Mod1ThermoFluid
{
    /// <summary>
    /// The chlor-alkali cell consumes Salt Water and electricity to produce Chlorine Gas, Hydrogen
    /// and Caustic Solution through Chemistry.Apply. Mod 2 registers the reaction and species under
    /// ReactionId. Without Mod 2 or native chemistry support, the cell consumes power without
    /// producing material and logs the missing requirement once.
    ///
    /// The building is 3x3, stands on the floor and uses its own animation. Relative to the
    /// bottom-centre origin, Salt Water enters at (-1,0), power connects at (0,0), Caustic Solution
    /// exits at (1,0), Chlorine Gas exits through a pipe at (0,2), and automation connects at
    /// (1,1). Hydrogen is emitted into the room at (1,3), above the right outlet. Hydrogen and
    /// chlorine never share an emission cell because chlorine leaves only through its pipe.
    ///
    /// Reaction extent is P dt / (2 F V) per mole of chlorine at CellVoltage. The simulation
    /// receives all electrical work as drivenJ, subtracts reaction enthalpy and assigns the
    /// remainder to product sensible heat. PowerHeat therefore excludes this building to avoid
    /// charging the same heat twice. At 2000 W, consumption is 5.583 g/s of Salt Water and products
    /// carry 509 W of heat.
    ///
    /// A full chlorine or caustic buffer, or a solid hydrogen-emission cell, stops the reaction
    /// before any material is consumed.
    /// </summary>
    public class ChlorAlkaliCellConfig : IBuildingConfig
    {
        internal const string Id = "ChlorAlkaliCell";

        internal const float Watts = 2000f;

        internal static readonly CellOffset SaltWaterInputOffset = new CellOffset(-1, 0);
        internal static readonly CellOffset ChlorineOutputOffset = new CellOffset(0, 2);
        internal static readonly CellOffset CausticOutputOffset = new CellOffset(1, 0);
        internal static readonly CellOffset HydrogenEmissionOffset = new CellOffset(1, 3);

        public override BuildingDef CreateBuildingDef()
        {
            BuildingDef def = BuildingTemplates.CreateBuildingDef(Id, 3, 3, "ChlorAlkaliCell_kanim",
                30, 30f, BUILDINGS.CONSTRUCTION_MASS_KG.TIER3, MATERIALS.ALL_METALS, 800f,
                BuildLocationRule.OnFloor, BUILDINGS.DECOR.PENALTY.TIER1,
                NOISE_POLLUTION.NOISY.TIER3);
            def.RequiresPowerInput = true;
            def.PowerInputOffset = new CellOffset(0, 0);
            def.EnergyConsumptionWhenActive = Watts;
            // The draw goes into the products through the reaction, not into the body.
            def.ExhaustKilowattsWhenActive = 0f;
            def.SelfHeatKilowattsWhenActive = 0f;
            def.InputConduitType = ConduitType.Liquid;
            def.UtilityInputOffset = SaltWaterInputOffset;
            def.OutputConduitType = ConduitType.Gas;
            def.UtilityOutputOffset = ChlorineOutputOffset;
            def.LogicInputPorts = LogicOperationalController.CreateSingleInputPortList(new CellOffset(1, 1));
            def.ViewMode = OverlayModes.LiquidConduits.ID;
            def.AudioCategory = "HollowMetal";
            def.Floodable = false;
            return def;
        }

        public override void ConfigureBuildingTemplate(GameObject go, Tag prefabTag)
        {
            Storage storage = go.AddOrGet<Storage>();
            storage.capacityKg = 30f;
            storage.showInUI = true;
            storage.SetDefaultStoredItemModifiers(new List<Storage.StoredItemModifier>
            {
                Storage.StoredItemModifier.Hide,
                Storage.StoredItemModifier.Insulate,
                Storage.StoredItemModifier.Seal,
            });

            ConduitConsumer saltWater = go.AddOrGet<ConduitConsumer>();
            saltWater.conduitType = ConduitType.Liquid;
            saltWater.consumptionRate = 1f;
            saltWater.capacityKG = ChlorAlkaliCell.SaltWaterBufferKg;
            saltWater.capacityTag = SimHashes.SaltWater.CreateTag();
            saltWater.forceAlwaysSatisfied = true;
            saltWater.wrongElementResult = ConduitConsumer.WrongElementResult.Dump;

            ConduitSecondaryOutput causticPort = go.AddOrGet<ConduitSecondaryOutput>();
            causticPort.portInfo = new ConduitPortInfo(ConduitType.Liquid, CausticOutputOffset);

            ConduitDispenser chlorine = go.AddComponent<ConduitDispenser>();
            chlorine.conduitType = ConduitType.Gas;
            chlorine.alwaysDispense = true;
            chlorine.elementFilter = new[] { SimHashes.ChlorineGas };

            ConduitDispenser caustic = go.AddComponent<ConduitDispenser>();
            caustic.conduitType = ConduitType.Liquid;
            caustic.useSecondaryOutput = true;
            caustic.alwaysDispense = true;
            caustic.elementFilter = new[] { ChlorAlkaliCell.CausticSolution };

            go.AddOrGet<ChlorAlkaliCell>();
        }

        public override void DoPostConfigureComplete(GameObject go)
        {
            go.AddOrGet<LogicOperationalController>();
            go.AddOrGetDef<PoweredActiveController.Def>();
        }

        /// <summary>Strings, the build menu and the PowerHeat exemption; called from Mod 1's Db hook.</summary>
        internal static void Install()
        {
            string prefix = "STRINGS.BUILDINGS.PREFABS." + Id.ToUpperInvariant() + ".";
            Strings.Add(prefix + "NAME", "Chlor-Alkali Cell");
            Strings.Add(prefix + "DESC",
                "Splits Salt Water with electricity into Chlorine, Hydrogen and Caustic Solution.");
            Strings.Add(prefix + "EFFECT",
                "A real electrolysis, not a fixed recipe: 2 NaCl + 2 H2O -> Cl2 + H2 + 2 NaOH. The "
                + "power it draws pays the reaction's enthalpy and the rest leaves as heat in the "
                + "products, so the outputs are warmer than the feed. Chlorine leaves by its pipe, "
                + "Caustic Solution by the second liquid port, and Hydrogen into the room. It stops "
                + "when an output has nowhere to go.");
            ModUtil.AddBuildingToPlanScreen(new HashedString("Refining"), Id);
            PowerHeat.Exempt(Id, "its whole draw goes into the reaction and the products (ChlorAlkaliCell.cs)");
        }
    }

    [SerializationConfig(MemberSerialization.OptIn)]
    public class ChlorAlkaliCell : KMonoBehaviour, ISim200ms
    {
        private const string LogPrefix = "[Mod1ThermoFluid] CHLORALKALI: ";

        /// <summary>The reaction row's id; Mod 2 registers it (Chemistry.RegisterReaction).</summary>
        internal const string ReactionId = "chloralkali";

        /// <summary>The design cell voltage, V (industrial figure).</summary>
        internal const double CellVoltage = 3.1;

        private const double Faraday = 96485.33212;
        private const double ChlorineGPerMol = 70.906;

        internal const float SaltWaterBufferKg = 2f;
        internal const float ChlorineBufferKg = 1f;
        internal const float CausticBufferKg = 10f;

        /// <summary>Mod 2's CausticSolution, by Klei's id hash (Mod 1 does not reference Mod 2).</summary>
        internal static readonly SimHashes CausticSolution = (SimHashes)Hash.SDBMLower("CausticSolution");

        /// <summary>Totals since spawn, for the rig.</summary>
        public double SaltWaterConsumedKg { get; private set; }
        public double ChlorineMadeKg { get; private set; }
        public double HydrogenEmittedKg { get; private set; }
        public double CausticMadeKg { get; private set; }
        public double DrivenJ { get; private set; }
        public double EnthalpyJ { get; private set; }
        public int Stalls { get; private set; }
        /// <summary>Successful applies, and the sum of their products' sensible gain, J.</summary>
        public int Applies { get; private set; }
        public double HeatJ { get; private set; }
        /// <summary>The last apply: feed consumed, its temperature, and the caustic's as placed.</summary>
        public float LastFeedKg { get; private set; }
        public float LastFeedTemperatureK { get; private set; }
        public float LastProductTemperatureK { get; private set; }
        public double LastHeatJ { get; private set; }

        // PLANTED FAULTS for Mod1ChlorAlkaliRig (F1..F3 of MILESTONE-1); each must turn its check
        // FAIL. Command-line only, read once; a normal launch never carries them.
        internal const string FaultNoHeatFlag = "--mod1-chloralkali-fault-noheat";
        internal const string FaultNoHydrogenFlag = "--mod1-chloralkali-fault-noh2";
        internal const string FaultChlorineToRoomFlag = "--mod1-chloralkali-fault-cl2room";
        private static readonly bool FaultNoHeat = HasArg(FaultNoHeatFlag);
        private static readonly bool FaultNoHydrogen = HasArg(FaultNoHydrogenFlag);
        private static readonly bool FaultChlorineToRoom = HasArg(FaultChlorineToRoomFlag);

        /// <summary>
        /// Rig hook, off unless the rig sets it: every cell skips its reaction while true. The
        /// hydrogen goes in by a sim message that lands a tick later, so a census taken while the
        /// cell runs misses whatever is still in flight. Not saved.
        /// </summary>
        internal static bool HoldForRig;

        private static bool HasArg(string flag)
        {
            return System.Array.IndexOf(System.Environment.GetCommandLineArgs(), flag) >= 0;
        }

        private readonly ChemMass[] inputs = new ChemMass[1];
        private readonly ChemMass[] output = new ChemMass[Chemistry.MaxTerms];

        private Building building;
        private Operational operational;
        private Storage storage;
        private bool warnedMissing;

        protected override void OnSpawn()
        {
            base.OnSpawn();
            building = GetComponent<Building>();
            operational = GetComponent<Operational>();
            storage = GetComponent<Storage>();
            // A blocked add deletes in vanilla (AddIntoBlockedCell); the hydrogen must not.
            if (GasMixtureFacade.CurrentBlockedGasAddPolicy == GasMixtureFacade.BlockedGasAddPolicy.Vanilla)
            {
                GasMixtureFacade.SetBlockedGasAddPolicy(GasMixtureFacade.BlockedGasAddPolicy.PromoteAndMix);
            }
        }

        public int HydrogenEmissionCell
        {
            get
            {
                // From the origin, as every port offset is: GetBottomLeftCell() equals it only on a
                // 1- or 2-wide body.
                return Grid.OffsetCell(building.GetCell(),
                    building.GetRotatedOffset(ChlorAlkaliCellConfig.HydrogenEmissionOffset));
            }
        }

        public void Sim200ms(float dt)
        {
            bool reacted = false;
            try
            {
                reacted = React(dt);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning(LogPrefix + "tick failed: " + e);
            }
            if (operational != null)
            {
                operational.SetActive(reacted);
            }
        }

        private bool React(float dt)
        {
            if (HoldForRig || building == null || storage == null || dt <= 0f)
            {
                return false;
            }
            if (operational != null && !operational.IsOperational)
            {
                return false;
            }
            if (!Chemistry.TryGetReaction(ReactionId, out ChemReaction row))
            {
                WarnMissing("reaction \"" + ReactionId + "\" is not registered (Mod 2 absent or older)");
                return false;
            }
            if (ElementLoader.FindElementByHash(CausticSolution) == null)
            {
                WarnMissing("element CausticSolution is not loaded (Mod 2 absent or older)");
                return false;
            }

            int emissionCell = HydrogenEmissionCell;
            if (!Grid.IsValidCell(emissionCell) || Grid.Solid[emissionCell]
                || storage.GetMassAvailable(SimHashes.ChlorineGas) >= ChlorineBufferKg
                || storage.GetMassAvailable(CausticSolution) >= CausticBufferKg)
            {
                Stalls++;
                return false;
            }

            PrimaryElement feed = storage.FindPrimaryElement(SimHashes.SaltWater);
            if (feed == null || feed.Mass <= 0f)
            {
                return false;
            }

            float chlorinePerExtent = 0f;
            foreach (ChemTerm t in row.Products)
            {
                if (t.Element == SimHashes.ChlorineGas)
                {
                    chlorinePerExtent = t.KgPerExtent;
                }
            }
            if (!(chlorinePerExtent > 0f))
            {
                WarnMissing("reaction \"" + ReactionId + "\" makes no Chlorine Gas");
                return false;
            }

            // extent = P dt / (2 F V) mol of Cl2, as kg of the row's extent.
            double joules = ChlorAlkaliCellConfig.Watts * (double)dt;
            double molChlorinePerExtentKg = chlorinePerExtent * 1000.0 / ChlorineGPerMol;
            double extentKg = joules / (2.0 * Faraday * CellVoltage * molChlorinePerExtentKg);
            float feedPerExtent = row.Reactants[0].KgPerExtent;
            if (extentKg * feedPerExtent > feed.Mass)
            {
                // Not enough feed for a full tick: run what there is, and only that much work.
                extentKg = feed.Mass / feedPerExtent;
                joules = extentKg * 2.0 * Faraday * CellVoltage * molChlorinePerExtentKg;
            }

            float feedTemperature = feed.Temperature;  // read before the consume can empty it
            inputs[0] = new ChemMass(SimHashes.SaltWater, feed.Mass, feedTemperature);
            if (!Chemistry.Apply(ReactionId, inputs, (float)extentKg, joules, output, out ChemApplyResult result))
            {
                return false;
            }

            float consumed = output[0].Kg;
            storage.ConsumeAndGetDisease(SimHashes.SaltWater.CreateTag(), consumed, out float took,
                out Klei.SimUtil.DiseaseInfo disease, out float _);
            SaltWaterConsumedKg += took;

            for (int i = result.ReactantCount; i < result.ReactantCount + result.ProductCount; i++)
            {
                ChemMass m = output[i];
                if (FaultNoHeat)
                {
                    m = new ChemMass(m.Element, m.Kg, feedTemperature);  // F1: the heat write dropped
                }
                if (m.Element == SimHashes.Hydrogen)
                {
                    if (FaultNoHydrogen)
                    {
                        HydrogenEmittedKg += m.Kg;  // F2: counted but never placed
                        continue;
                    }
                    SimMessages.AddRemoveSubstance(emissionCell, SimHashes.Hydrogen,
                        CellEventLogger.Instance.ElementEmitted, m.Kg, m.TemperatureK, byte.MaxValue, 0);
                    HydrogenEmittedKg += m.Kg;
                }
                else if (m.Element == SimHashes.ChlorineGas && FaultChlorineToRoom)
                {
                    SimMessages.AddRemoveSubstance(emissionCell, SimHashes.ChlorineGas,
                        CellEventLogger.Instance.ElementEmitted, m.Kg, m.TemperatureK, byte.MaxValue, 0);
                    ChlorineMadeKg += m.Kg;  // F3: the membrane breached
                }
                else if (m.Element == SimHashes.ChlorineGas)
                {
                    storage.AddGasChunk(m.Element, m.Kg, m.TemperatureK, byte.MaxValue, 0, false);
                    ChlorineMadeKg += m.Kg;
                }
                else
                {
                    // The solution keeps the feed's germs: they were in its water.
                    storage.AddLiquid(m.Element, m.Kg, m.TemperatureK, disease.idx, disease.count);
                    if (m.Element == CausticSolution)
                    {
                        CausticMadeKg += m.Kg;
                        LastProductTemperatureK = m.TemperatureK;  // as placed, so F1 shows
                    }
                }
            }
            DrivenJ += result.DrivenJ;
            EnthalpyJ += result.EnthalpyJ;
            HeatJ += result.HeatJ;
            Applies++;
            LastFeedKg = consumed;
            LastFeedTemperatureK = feedTemperature;
            LastHeatJ = result.HeatJ;
            return true;
        }

        private void WarnMissing(string why)
        {
            if (!warnedMissing)
            {
                warnedMissing = true;
                Debug.LogWarning(LogPrefix + "idle: " + why + ". Logged once.");
            }
        }
    }
}
