using OniFramework;
using TUNING;
using UnityEngine;

namespace Mod1ThermoFluid
{
    /// <summary>
    /// STATIONEERS' DIRECT HEAT EXCHANGER (DirectHeatExchanger.OnAtmosphericTick:108-123): two
    /// pipe networks touch through a 5 m^2 surface and trade heat, never matter, at
    /// Q = 100 W/m^2K x 5 m^2 x ratioA x ratioB x (TA - TB) x dt, clamped to the two bodies'
    /// shared equilibrium (GasMixture.TransferEnergyTo:1943-1969). No power, no logic port.
    ///
    /// Design: the mod. ships the Liquid+Gas def only (LOXCHAIN arm 3 needs it);
    /// Gas+Gas and Liquid+Liquid wait for the chain verdict (unverified).
    ///
    /// Ports: A is the def's UtilityInputOffset (liquid), B a ConduitSecondaryInput (gas) on the
    /// other tile, the Phase Chambers' layout (PhaseChambers). Neither port moves
    /// matter: the vanilla consumer is removed, and a pipe that ends at a port is read as that
    /// port's network by <see cref="PipeHeatExchange.TryReadNetworkBody"/>.
    ///
    /// Cadence ISim1000ms.
    /// </summary>
    public static class DirectHeatExchangers
    {
        internal const string LiquidGasId = "DirectHeatExchangerLiquidGas";

        internal static void Install()
        {
            string prefix = "STRINGS.BUILDINGS.PREFABS." + LiquidGasId.ToUpperInvariant() + ".";
            Strings.Add(prefix + "NAME", "Direct Heat Exchanger (Liquid/Gas)");
            Strings.Add(prefix + "DESC",
                "Two pipe networks, one liquid and one gas, share a metal wall and trade heat "
                + "through it. Nothing but heat crosses.");
            Strings.Add(prefix + "EFFECT",
                "Moves heat from the warmer network to the colder one, faster the bigger the "
                + "difference, until both reach the same temperature. A gas side below one "
                + "atmosphere exchanges less; a vacuum does not exchange at all. Needs no power.");
            ModUtil.AddBuildingToPlanScreen(new HashedString("HVAC"), LiquidGasId,
                BUILDINGS.PlanSubcategoryName.valves.ToString());
        }
    }

    /// <summary>
    /// 2x1: the liquid port A on the left tile, the gas port B on the right tile. Two ports of
    /// different conduit types on separate tiles, so the runs can never merge.
    /// </summary>
    public class DirectHeatExchangerLiquidGasConfig : IBuildingConfig
    {
        internal static readonly CellOffset PortAOffset = new CellOffset(0, 0);
        internal static readonly CellOffset PortBOffset = new CellOffset(1, 0);

        public override BuildingDef CreateBuildingDef()
        {
            // PLACEHOLDER ART: the Sublimation Station's 2x1 animation. The look goes to
            // playtesting.
            BuildingDef def = BuildingTemplates.CreateBuildingDef(DirectHeatExchangers.LiquidGasId,
                2, 1, "sublimation_station_kanim", 30, 30f, new float[] { 100f },
                MATERIALS.REFINED_METALS, 1600f, BuildLocationRule.Anywhere,
                BUILDINGS.DECOR.PENALTY.TIER0, NOISE_POLLUTION.NONE);
            def.RequiresPowerInput = false;
            def.ExhaustKilowattsWhenActive = 0f;
            def.SelfHeatKilowattsWhenActive = 0f;
            def.InputConduitType = ConduitType.Liquid;
            def.UtilityInputOffset = PortAOffset;
            def.Floodable = false;
            def.ViewMode = OverlayModes.LiquidConduits.ID;
            def.AudioCategory = "Metal";
            def.PermittedRotations = PermittedRotations.R360;
            GeneratedBuildings.RegisterWithOverlay(OverlayScreen.LiquidVentIDs,
                DirectHeatExchangers.LiquidGasId);
            return def;
        }

        public override void ConfigureBuildingTemplate(GameObject go, Tag prefabTag)
        {
            BuildingConfigManager.Instance.IgnoreDefaultKComponent(typeof(RequiresFoundation),
                prefabTag);
            ConduitSecondaryInput portB = go.AddOrGet<ConduitSecondaryInput>();
            portB.portInfo = new ConduitPortInfo(ConduitType.Gas, PortBOffset);
            DirectHeatExchangerComponent exchanger = go.AddOrGet<DirectHeatExchangerComponent>();
            exchanger.TypeA = ConduitType.Liquid;
            exchanger.TypeB = ConduitType.Gas;
            exchanger.PortBOffset = PortBOffset;
        }

        public override void DoPostConfigureComplete(GameObject go)
        {
            // The Phase Chambers' removals (PhaseChambers.cs PostConfigure): the device moves
            // no matter, so a vanilla consumer would drain the run into a buffer, and the
            // Require* components would gate on flags nothing sets.
            Object.DestroyImmediate(go.GetComponent<RequireInputs>());
            Object.DestroyImmediate(go.GetComponent<RequireOutputs>());
            Object.DestroyImmediate(go.GetComponent<ConduitConsumer>());
            Object.DestroyImmediate(go.GetComponent<ConduitDispenser>());
            go.AddOrGet<BuildingComplete>();
            go.GetComponent<KPrefabID>().AddTag(GameTags.OverlayInFrontOfConduits);
        }
    }

    /// <summary>
    /// The tick (technical contract) and its ledger counters (technical contract). Counters are runtime-only,
    /// like the Phase Chambers': the rig reads them, nothing in play depends on them.
    /// </summary>
    public class DirectHeatExchangerComponent : KMonoBehaviour, ISim1000ms
    {
        private const string LogPrefix = "[Mod1ThermoFluid] DHX: ";

        /// <summary>DirectHeatExchanger.HeatExchangeArea (:22), m^2.</summary>
        internal const float HeatExchangeAreaM2 = 5f;

        private const float JoulesPerKilojoule = 1000f;

        /// <summary>Set on the prefab by the config.</summary>
        public ConduitType TypeA = ConduitType.Liquid;
        public ConduitType TypeB = ConduitType.Gas;
        public CellOffset PortBOffset = new CellOffset(1, 0);

        private Building building;
        private ConduitSecondaryInput secondaryInput;
        private bool loggedFirstTick;
        private bool loggedLoss;

        /// <summary>Signed cumulative heat moved from A to B, kJ.</summary>
        public float MovedKJ { get; private set; }

        /// <summary>Last tick's rate, A to B, W.</summary>
        public float LastW { get; private set; }

        /// <summary>Ticks in which both bodies were read and the exchange was evaluated.</summary>
        public int Ticks { get; private set; }

        /// <summary>Ticks in which the equilibrium clamp cut the requested heat.</summary>
        public int ClampedTicks { get; private set; }

        /// <summary>Heat whose B half was refused and whose A half was refunded, kJ.</summary>
        public float RefundedKJ { get; private set; }

        /// <summary>Heat removed from A that neither B nor the refund took, kJ. Must be 0.</summary>
        public float LostKJ { get; private set; }

        /// <summary>Last tick's per-side exchange ratios (logged for diagnostics).</summary>
        public float LastRatioA { get; private set; }
        public float LastRatioB { get; private set; }

        /// <summary>Last tick's body temperatures, K (0 when the side could not be read).</summary>
        public float LastTemperatureAK { get; private set; }
        public float LastTemperatureBK { get; private set; }

        protected override void OnSpawn()
        {
            base.OnSpawn();
            building = GetComponent<Building>();
            secondaryInput = GetComponent<ConduitSecondaryInput>();
        }

        /// <summary>Port A's cell: the building's utility input cell, rotated.</summary>
        public int PortACell => building != null ? building.GetUtilityInputCell() : Grid.InvalidCell;

        /// <summary>Port B's cell, rotated with the building (PhaseChambers.cs PortCell).</summary>
        public int PortBCell
        {
            get
            {
                if (building == null)
                {
                    return Grid.InvalidCell;
                }
                CellOffset offset = secondaryInput != null
                    ? secondaryInput.GetSecondaryConduitOffset(TypeB)
                    : PortBOffset;
                return Grid.OffsetCell(building.GetBottomLeftCell(),
                    building.GetRotatedOffset(offset));
            }
        }

        private static PipeContentType ContentOf(ConduitType type)
        {
            return type == ConduitType.Gas ? PipeContentType.Gas : PipeContentType.Liquid;
        }

        public void Sim1000ms(float dt)
        {
            LastW = 0f;
            LastRatioA = 0f;
            LastRatioB = 0f;
            LastTemperatureAK = 0f;
            LastTemperatureBK = 0f;

            // 1. IsOperable (:47-60): both sides must be readable bodies. A refusal is not an
            //    empty run (CONDUIT-NETWORK-API bite 4): nothing happens this tick.
            int cellA = PortACell;
            int cellB = PortBCell;
            if (!Grid.IsValidCell(cellA) || !Grid.IsValidCell(cellB)
                || !PipeHeatExchange.TryReadNetworkBody(cellA, ContentOf(TypeA),
                    out PipeHeatExchange.NetworkBody a)
                || !PipeHeatExchange.TryReadNetworkBody(cellB, ContentOf(TypeB),
                    out PipeHeatExchange.NetworkBody b))
            {
                return;
            }
            LastTemperatureAK = a.TemperatureK;
            LastTemperatureBK = b.TemperatureK;
            LastRatioA = a.HeatExchangeRatio;
            LastRatioB = b.HeatExchangeRatio;
            Ticks++;

            // 2. HeatExchangerBase.HeatExchangeRatio (:8-11): the product of both sides.
            float ratio = a.HeatExchangeRatio * b.HeatExchangeRatio;

            // 3. Q = 100 x 5 x ratio x (TA - TB) x dt (:120).
            float requestedJ = ratio > 0f
                ? PipeHeatExchange.ConvectionHeatW(a.TemperatureK, b.TemperatureK,
                    HeatExchangeAreaM2 * ratio) * dt
                : 0f;

            // 4. TransferEnergyTo's clamp, on C x T.
            float joules = PipeHeatExchange.ClampToEquilibriumJ(requestedJ, a.TemperatureK,
                a.HeatCapacityJPerK, b.TemperatureK, b.HeatCapacityJPerK);
            if (Mathf.Abs(joules) < Mathf.Abs(requestedJ))
            {
                ClampedTicks++;
            }

            if (!loggedFirstTick)
            {
                loggedFirstTick = true;
                Debug.Log(LogPrefix + "first tick cell=" + Grid.PosToCell(this)
                    + " TA=" + a.TemperatureK.ToString("F3") + " CA=" + a.HeatCapacityJPerK.ToString("F1")
                    + " PA=" + a.PressurePa.ToString("F0") + " ratioA=" + a.HeatExchangeRatio.ToString("F4")
                    + " TB=" + b.TemperatureK.ToString("F3") + " CB=" + b.HeatCapacityJPerK.ToString("F1")
                    + " PB=" + b.PressurePa.ToString("F0") + " ratioB=" + b.HeatExchangeRatio.ToString("F4")
                    + " dt=" + dt.ToString("F3") + " reqJ=" + requestedJ.ToString("F1")
                    + " J=" + joules.ToString("F1"));
            }

            if (joules == 0f)
            {
                return;
            }

            // 5. RemoveEnergy then AddEnergy: A's half first; if it is refused nothing moves.
            if (!PipeHeatExchange.AddHeatToNetwork(a, -joules))
            {
                return;
            }
            if (!PipeHeatExchange.AddHeatToNetwork(b, joules))
            {
                if (PipeHeatExchange.AddHeatToNetwork(a, joules))
                {
                    RefundedKJ += Mathf.Abs(joules) / JoulesPerKilojoule;
                }
                else
                {
                    LostKJ += Mathf.Abs(joules) / JoulesPerKilojoule;
                    if (!loggedLoss)
                    {
                        loggedLoss = true;
                        Mod1Log.Error(LogPrefix + "ERROR heat lost: B refused " + joules.ToString("F1")
                            + " J and the refund to A was refused too (cell " + Grid.PosToCell(this) + ")");
                    }
                }
                return;
            }
            MovedKJ += joules / JoulesPerKilojoule;
            LastW = dt > 0f ? joules / dt : 0f;
        }
    }
}
