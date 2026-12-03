using System.Collections.Generic;
using KSerialization;
using OniFramework;
using TUNING;
using UnityEngine;

namespace Mod2MatterEnvironment
{
    /// <summary>
    /// The Sabatier reactor.
    /// Carbon Dioxide and Hydrogen in, Natural Gas (Methane) and Steam out, by the real row
    /// <see cref="ChemReactions.SabatierId"/> (CO2 + 4 -> CH4 + 2 H2O(g)) run through
    /// <see cref="Chemistry.Apply(string, ChemMass, float, double, ChemMass, out ChemApplyResult)"/>,
    /// not an ElementConverter's fixed ratios. Shaped like Mod 1's ChlorAlkaliCell: its own storage,
    /// one apply per Sim200ms, the products placed by the building.
    ///
    /// LIGHT-OFF. The nickel catalyst only works hot, so the feed must reach
    /// <see cref="LightOffK"/> before it reacts. A COLD reactor (unlit) runs its heater: the full
    /// <see cref="SabatierReactorConfig.Watts"/> goes into the reaction as drivenJ, and the extent is
    /// what that power can bring from feed temperature to light-off, so a cold start is slow and
    /// every joule of it leaves in the products. After <see cref="LightOffKg"/> of feed has reacted
    /// the bed is LIT and the heater stops: the reaction is exothermic (-165 kJ/mol), and the
    /// internal recuperator preheats the feed with the products' own heat. The recuperator is
    /// internal and closed, so it nets to nothing: a lit reactor applies with drivenJ = 0 and the
    /// products leave at (c_in T_feed + q) / c_out, about 980 K from a 300 K feed (1063 K while the
    /// heater runs, the feed then being at 573 K). The outlet is hot; the
    /// colony cools it. Heat is never deleted. A reactor with no feed for <see cref="UnlitAfterIdleS"/>
    /// goes cold again. LIT is not saved: a loaded reactor relights on its heater, which costs
    /// power and conserves energy all the same.
    ///
    /// The heater's draw goes into the products through the reaction, not into the body, so the
    /// building is exempt from PowerHeat's body heat, as the chlor-alkali cell is. Power is drawn
    /// only while the heater runs (EnergyConsumer.WattsUsed is 0 unless Active).
    ///
    /// STALLS, NEVER DELETES. A full Methane or Steam buffer (its pipe is blocked) stops the
    /// reaction; nothing is made that has nowhere to go.
    ///
    /// ART: no kanim of its own yet; the Oil Refinery's 4x4 body as a donor (kanim-needed list).
    /// Ports are offsets from the origin (bottom, second column), each gas port on a corner so its
    /// pipe leaves the footprint at once: CO2 in (-1,0), in the secondary gas input (2,0),
    /// power (0,0), logic (1,0), Methane out (-1,3), Steam out the secondary gas output (2,3).
    ///
    /// Behavior : Behavior (Stationeers has no
    /// Sabatier), same behavior in mechanism (the Enthalpy operation, via fw Chemistry/Hess), same behavior
    /// (H2CombustorMachine's contained pipe-in, react, pipe-out shape).
    /// </summary>
    public class SabatierReactorConfig : IBuildingConfig
    {
        internal const string Id = "SabatierReactor";
        internal const string DonorKanim = "oilrefinery_kanim";

        /// <summary>The start heater, W. A GAMEPLAY value.</summary>
        internal const float Watts = 1200f;

        /// <summary>The tech that unlocks it.</summary>
        internal const string TechId = "HVAC";

        internal static readonly CellOffset CarbonDioxideInputOffset = new CellOffset(-1, 0);
        internal static readonly CellOffset HydrogenInputOffset = new CellOffset(2, 0);
        internal static readonly CellOffset MethaneOutputOffset = new CellOffset(-1, 3);
        internal static readonly CellOffset SteamOutputOffset = new CellOffset(2, 3);

        public override BuildingDef CreateBuildingDef()
        {
            BuildingDef def = BuildingTemplates.CreateBuildingDef(Id, 4, 4, DonorKanim,
                30, 30f, BUILDINGS.CONSTRUCTION_MASS_KG.TIER3, MATERIALS.ALL_METALS, 1600f,
                BuildLocationRule.OnFloor, BUILDINGS.DECOR.PENALTY.TIER1,
                NOISE_POLLUTION.NOISY.TIER3);
            def.RequiresPowerInput = true;
            def.PowerInputOffset = new CellOffset(0, 0);
            def.EnergyConsumptionWhenActive = Watts;
            // The heater's draw goes into the products through the reaction, not into the body.
            def.ExhaustKilowattsWhenActive = 0f;
            def.SelfHeatKilowattsWhenActive = 0f;
            // The bed runs at 573 K and over by design; the products are stored insulated.
            def.Overheatable = false;
            def.InputConduitType = ConduitType.Gas;
            def.UtilityInputOffset = CarbonDioxideInputOffset;
            def.OutputConduitType = ConduitType.Gas;
            def.UtilityOutputOffset = MethaneOutputOffset;
            def.LogicInputPorts = LogicOperationalController.CreateSingleInputPortList(new CellOffset(1, 0));
            def.PermittedRotations = PermittedRotations.FlipH;
            def.ViewMode = OverlayModes.GasConduits.ID;
            def.AudioCategory = "HollowMetal";
            def.Floodable = false;
            return def;
        }

        public override void ConfigureBuildingTemplate(GameObject go, Tag prefabTag)
        {
            go.GetComponent<KPrefabID>().AddTag(RoomConstraints.ConstraintTags.IndustrialMachinery);

            Storage storage = go.AddOrGet<Storage>();
            storage.capacityKg = 10f;
            storage.showInUI = true;
            storage.SetDefaultStoredItemModifiers(new List<Storage.StoredItemModifier>
            {
                Storage.StoredItemModifier.Hide,
                Storage.StoredItemModifier.Insulate,
                Storage.StoredItemModifier.Seal,
            });

            ConduitConsumer carbonDioxide = go.AddComponent<ConduitConsumer>();
            carbonDioxide.conduitType = ConduitType.Gas;
            carbonDioxide.consumptionRate = 1f;
            carbonDioxide.capacityKG = SabatierReactor.CarbonDioxideBufferKg;
            carbonDioxide.capacityTag = SimHashes.CarbonDioxide.CreateTag();
            carbonDioxide.forceAlwaysSatisfied = true;
            carbonDioxide.wrongElementResult = ConduitConsumer.WrongElementResult.Dump;

            ConduitSecondaryInput hydrogenPort = go.AddOrGet<ConduitSecondaryInput>();
            hydrogenPort.portInfo = new ConduitPortInfo(ConduitType.Gas, HydrogenInputOffset);

            ConduitConsumer hydrogen = go.AddComponent<ConduitConsumer>();
            hydrogen.conduitType = ConduitType.Gas;
            hydrogen.useSecondaryInput = true;
            hydrogen.consumptionRate = 1f;
            hydrogen.capacityKG = SabatierReactor.HydrogenBufferKg;
            hydrogen.capacityTag = SimHashes.Hydrogen.CreateTag();
            hydrogen.forceAlwaysSatisfied = true;
            hydrogen.wrongElementResult = ConduitConsumer.WrongElementResult.Dump;

            ConduitSecondaryOutput steamPort = go.AddOrGet<ConduitSecondaryOutput>();
            steamPort.portInfo = new ConduitPortInfo(ConduitType.Gas, SteamOutputOffset);

            ConduitDispenser methane = go.AddComponent<ConduitDispenser>();
            methane.conduitType = ConduitType.Gas;
            methane.alwaysDispense = true;
            methane.elementFilter = new[] { SimHashes.Methane };

            ConduitDispenser steam = go.AddComponent<ConduitDispenser>();
            steam.conduitType = ConduitType.Gas;
            steam.useSecondaryOutput = true;
            steam.alwaysDispense = true;
            steam.elementFilter = new[] { SimHashes.Steam };

            go.AddOrGet<SabatierReactor>();
        }

        public override void DoPostConfigureComplete(GameObject go)
        {
            go.AddOrGet<LogicOperationalController>();
            go.AddOrGetDef<PoweredActiveController.Def>();
        }
    }

    [SerializationConfig(MemberSerialization.OptIn)]
    public class SabatierReactor : KMonoBehaviour, ISim200ms
    {
        private const string LogPrefix = "[Mod2MatterEnvironment] SABATIER: ";

        /// <summary>Catalyst light-off, K.</summary>
        internal const float LightOffK = 573f;

        /// <summary>Feed reacted on the heater before the bed counts as lit, kg. A GAMEPLAY value.</summary>
        internal const float LightOffKg = 0.5f;

        /// <summary>Seconds with no reaction before a lit bed is cold again. A GAMEPLAY value.</summary>
        internal const float UnlitAfterIdleS = 5f;

        /// <summary>The most feed a lit bed turns over, kg/s. A GAMEPLAY value: the CH4 stage needs a
        /// charge, not a stream, so this is a small machine.</summary>
        internal const float MaxFeedKgPerS = 0.25f;

        internal const float CarbonDioxideBufferKg = 1f;
        internal const float HydrogenBufferKg = 0.25f;
        internal const float MethaneBufferKg = 1f;
        internal const float SteamBufferKg = 2f;

        /// <summary>Totals since spawn, for a rig.</summary>
        public double CarbonDioxideConsumedKg { get; private set; }
        public double HydrogenConsumedKg { get; private set; }
        public double MethaneMadeKg { get; private set; }
        public double SteamMadeKg { get; private set; }
        public double DrivenJ { get; private set; }
        public double EnthalpyJ { get; private set; }
        public double HeatJ { get; private set; }
        public int Applies { get; private set; }
        public int Stalls { get; private set; }
        public float LastFeedTemperatureK { get; private set; }
        public float LastProductTemperatureK { get; private set; }

        /// <summary>True once the bed is self-heating (not saved; see the class summary).</summary>
        public bool Lit { get; private set; }

        /// <summary>Rig hook, off unless a rig sets it: every reactor skips its reaction while true.</summary>
        internal static bool HoldForRig;

        private readonly ChemMass[] inputs = new ChemMass[2];
        private readonly ChemMass[] output = new ChemMass[Chemistry.MaxTerms];

        private Operational operational;
        private Storage storage;
        private bool warnedMissing;
        private float heatedKg;
        private float idleS;

        // ConduitSecondaryInput and ConduitSecondaryOutput describe ports but do not register network
        // endpoints. Register the secondary endpoints explicitly, as JetSuitLocker does, so ConduitFlow can
        // direct the network from its sources to the reactor's sinks. Without registration, only material
        // already at the port can reach the reactor.
        private FlowUtilityNetwork.NetworkItem hydrogenSink;
        private FlowUtilityNetwork.NetworkItem steamSource;

        protected override void OnSpawn()
        {
            base.OnSpawn();
            operational = GetComponent<Operational>();
            storage = GetComponent<Storage>();
            Building building = GetComponent<Building>();
            int origin = Grid.PosToCell(transform.GetPosition());
            IUtilityNetworkMgr gas = Conduit.GetNetworkManager(ConduitType.Gas);
            int h2Cell = Grid.OffsetCell(origin, building.GetRotatedOffset(SabatierReactorConfig.HydrogenInputOffset));
            int steamCell = Grid.OffsetCell(origin, building.GetRotatedOffset(SabatierReactorConfig.SteamOutputOffset));
            hydrogenSink = new FlowUtilityNetwork.NetworkItem(ConduitType.Gas, Endpoint.Sink, h2Cell, gameObject);
            steamSource = new FlowUtilityNetwork.NetworkItem(ConduitType.Gas, Endpoint.Source, steamCell, gameObject);
            gas.AddToNetworks(h2Cell, hydrogenSink, is_endpoint: true);
            gas.AddToNetworks(steamCell, steamSource, is_endpoint: true);
        }

        protected override void OnCleanUp()
        {
            IUtilityNetworkMgr gas = Conduit.GetNetworkManager(ConduitType.Gas);
            if (hydrogenSink != null)
            {
                gas.RemoveFromNetworks(hydrogenSink.Cell, hydrogenSink, is_endpoint: true);
            }
            if (steamSource != null)
            {
                gas.RemoveFromNetworks(steamSource.Cell, steamSource, is_endpoint: true);
            }
            base.OnCleanUp();
        }

        public void Sim200ms(float dt)
        {
            bool heating = false;
            bool reacted = false;
            try
            {
                reacted = React(dt, out heating);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning(LogPrefix + "tick failed: " + e);
            }
            if (reacted)
            {
                idleS = 0f;
            }
            else if (Lit)
            {
                idleS += dt;
                if (idleS >= UnlitAfterIdleS)
                {
                    Lit = false;
                    heatedKg = 0f;
                }
            }
            // Active draws the heater's power (EnergyConsumer.WattsUsed); a lit bed draws none.
            if (operational != null)
            {
                operational.SetActive(heating);
            }
        }

        private bool React(float dt, out bool heating)
        {
            heating = false;
            if (HoldForRig || storage == null || operational == null || dt <= 0f)
            {
                return false;
            }
            // The logic port stops it lit or cold; power matters only to the heater.
            if (!operational.GetFlag(LogicOperationalController.LogicOperationalFlag))
            {
                return false;
            }
            if (!Chemistry.TryGetReaction(ChemReactions.SabatierId, out ChemReaction row))
            {
                WarnMissing("reaction \"" + ChemReactions.SabatierId + "\" is not registered");
                return false;
            }
            if (storage.GetMassAvailable(SimHashes.Methane) >= MethaneBufferKg
                || storage.GetMassAvailable(SimHashes.Steam) >= SteamBufferKg)
            {
                Stalls++;
                return false;
            }

            PrimaryElement co2 = storage.FindPrimaryElement(SimHashes.CarbonDioxide);
            PrimaryElement h2 = storage.FindPrimaryElement(SimHashes.Hydrogen);
            if (co2 == null || h2 == null || co2.Mass <= 0f || h2.Mass <= 0f)
            {
                return false;
            }

            float co2PerExtent = 0f;
            float h2PerExtent = 0f;
            foreach (ChemTerm t in row.Reactants)
            {
                if (t.Element == SimHashes.CarbonDioxide)
                {
                    co2PerExtent = t.KgPerExtent;
                }
                else if (t.Element == SimHashes.Hydrogen)
                {
                    h2PerExtent = t.KgPerExtent;
                }
            }
            if (!(co2PerExtent > 0f) || !(h2PerExtent > 0f))
            {
                WarnMissing("reaction \"" + ChemReactions.SabatierId + "\" lacks a CO2 or H2 term");
                return false;
            }

            float co2Temperature = co2.Temperature;  // read before the consume can empty them
            float h2Temperature = h2.Temperature;
            float extentKg = Mathf.Min(MaxFeedKgPerS * dt, Mathf.Min(co2.Mass / co2PerExtent, h2.Mass / h2PerExtent));

            // Feed temperature, by heat capacity (the cp-weighted mean is what a mixer settles at).
            float co2Cp = co2.Element.specificHeatCapacity * co2PerExtent;  // kJ/K per kg of extent
            float h2Cp = h2.Element.specificHeatCapacity * h2PerExtent;
            float feedTemperature = (co2Cp * co2Temperature + h2Cp * h2Temperature) / (co2Cp + h2Cp);

            double drivenJ = 0.0;
            if (!Lit && feedTemperature < LightOffK)
            {
                // Cold bed: only the feed the heater can bring to light-off this tick reacts.
                if (!operational.IsOperational)
                {
                    return false;
                }
                double preheatJPerKg = (co2Cp + h2Cp) * 1000.0 * (LightOffK - feedTemperature);
                // The heater's draw is all or nothing (EnergyConsumer.WattsUsed is the full rating
                // while Active), so it runs a whole tick into feed that can take a whole tick, or
                // not at all: a short feed waits for its pipe rather than leave joules unbooked.
                double heaterJ = SabatierReactorConfig.Watts * (double)dt;
                float heaterExtent = (float)(heaterJ / preheatJPerKg);
                if (heaterExtent > extentKg)
                {
                    return false;
                }
                extentKg = heaterExtent;
                drivenJ = heaterJ;
                heating = true;
            }
            if (!(extentKg > 0f))
            {
                return false;
            }

            inputs[0] = new ChemMass(SimHashes.CarbonDioxide, co2.Mass, co2Temperature);
            inputs[1] = new ChemMass(SimHashes.Hydrogen, h2.Mass, h2Temperature);
            if (!Chemistry.Apply(ChemReactions.SabatierId, inputs, extentKg, drivenJ, output, out ChemApplyResult result))
            {
                return false;
            }

            for (int i = 0; i < result.ReactantCount; i++)
            {
                ChemMass m = output[i];
                storage.ConsumeAndGetDisease(m.Element.CreateTag(), m.Kg, out float took,
                    out Klei.SimUtil.DiseaseInfo _, out float _);
                if (m.Element == SimHashes.CarbonDioxide)
                {
                    CarbonDioxideConsumedKg += took;
                }
                else if (m.Element == SimHashes.Hydrogen)
                {
                    HydrogenConsumedKg += took;
                }
            }
            for (int i = result.ReactantCount; i < result.ReactantCount + result.ProductCount; i++)
            {
                ChemMass m = output[i];
                storage.AddGasChunk(m.Element, m.Kg, m.TemperatureK, byte.MaxValue, 0, false);
                if (m.Element == SimHashes.Methane)
                {
                    MethaneMadeKg += m.Kg;
                }
                else if (m.Element == SimHashes.Steam)
                {
                    SteamMadeKg += m.Kg;
                }
                LastProductTemperatureK = m.TemperatureK;
            }

            if (!Lit)
            {
                heatedKg += extentKg;
                if (heatedKg >= LightOffKg || feedTemperature >= LightOffK)
                {
                    Lit = true;
                    Debug.Log(LogPrefix + "lit after " + heatedKg.ToString("F3") + " kg on the heater (feed "
                        + feedTemperature.ToString("F1") + " K, outlet " + LastProductTemperatureK.ToString("F1") + " K)");
                }
            }
            DrivenJ += result.DrivenJ;
            EnthalpyJ += result.EnthalpyJ;
            HeatJ += result.HeatJ;
            Applies++;
            LastFeedTemperatureK = feedTemperature;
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

        /// <summary>Strings, the build menu, the HVAC unlock and the PowerHeat exemption; from Mod 2's OnLoad.</summary>
        internal static void Install()
        {
            string prefix = "STRINGS.BUILDINGS.PREFABS." + SabatierReactorConfig.Id.ToUpperInvariant() + ".";
            Strings.Add(prefix + "NAME", "Sabatier Reactor");
            Strings.Add(prefix + "DESC",
                "A hot nickel catalyst that turns Carbon Dioxide and Hydrogen into Natural Gas and Steam.");
            Strings.Add(prefix + "EFFECT",
                "A real reaction, not a fixed recipe: CO2 + 4 H2 -> CH4 + 2 H2O. Per kilogram of feed, "
                + "0.85 kg Carbon Dioxide and 0.15 kg Hydrogen make 0.31 kg Natural Gas and 0.69 kg Steam. "
                + "The catalyst works only above 573 K: a cold reactor runs its heater and starts slowly. "
                + "Once lit, the reaction's own heat keeps it going and the heater stops. The products leave "
                + "very hot, near 1000 K from a room-temperature feed, and have to be cooled. Carbon Dioxide goes in the "
                + "main input and Hydrogen the second. Natural Gas leaves by the main output and Steam by "
                + "the second. It stops when an output has nowhere to go.");
            ModUtil.AddBuildingToPlanScreen(new HashedString("Refining"), SabatierReactorConfig.Id);
            PowerHeat.Exempt(SabatierReactorConfig.Id,
                "its heater's draw goes into the reaction and the products (SabatierReactor.cs)");
            GameEvents.DbInitialized += OnDbInitialized;
        }

        private static void OnDbInitialized()
        {
            Tech tech = Db.Get().Techs.TryGet(SabatierReactorConfig.TechId);
            if (tech == null)
            {
                Debug.LogWarning(LogPrefix + "no tech " + SabatierReactorConfig.TechId + "; the reactor stays buildable from the start");
                return;
            }
            if (!tech.unlockedItemIDs.Contains(SabatierReactorConfig.Id))
            {
                tech.unlockedItemIDs.Add(SabatierReactorConfig.Id);
            }
        }
    }
}
