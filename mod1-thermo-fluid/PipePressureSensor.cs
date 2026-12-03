using System.Collections.Generic;
using KSerialization;
using OniFramework;
using TUNING;
using UnityEngine;

namespace Mod1ThermoFluid
{
    /// <summary>
    /// GAS AND LIQUID PIPE PRESSURE SENSORS.
    ///
    /// ONI has no pipe pressure sensor. Vanilla's pipe sensors read temperature, disease and
    /// element (ConduitTemperatureSensor, ConduitDiseaseSensor, ConduitElementSensor), and
    /// LogicPressureSensor reads Grid.Mass of a world cell, not a pipe. Pipes here have a
    /// pressure (PipeNetworkFacade), so this one reads it: a gas pipe's network pressure, or a
    /// liquid pipe's HEADSPACE pressure, which is the same reading the Purge Valve regulates on
    /// (PhaseChangeValves).
    ///
    /// DIVERGENCE (game-specific behavior): the corresponding PipeAnalysizer in Stationeers.GetLogicValue(LogicType.Pressure)
    /// (PipeAnalysizer) returns the network's PressureGassesAndLiquids as a number. An
    /// ONI automation wire carries one bit, and every vanilla sensor is a threshold switch, so
    /// this is a threshold switch over the same whole-network pressure (same behavior on what it reads).
    ///
    /// SLIDER: range 0 to 6 MPa, the project's critical-point cap.
    /// NonLinearSlider ranges spend 40% of the bar on 0-10 kPa, 30% on 10-200 kPa and 30% on
    /// 0.2-6 MPa; the slider rounds to 1 Pa (ProcessedSliderValue) and the typed field takes kPa
    /// with decimals (ProcessedInputValue), so 1.722 kPa (1722 Pa, the Cl2 stage setpoint) is
    /// reachable both ways. Under 10 kPa the readout shows 3 decimals.
    /// </summary>
    [SerializationConfig(MemberSerialization.OptIn)]
    public class PipePressureSensor : ConduitThresholdSensor, IThresholdSwitch
    {
        internal const float MaxPa = 6000000f;
        private const float PascalsPerKilopascal = 1000f;
        private const float FineReadoutBelowPa = 10000f;

        [Serialize]
        private float lastValuePa;

        /// <summary>
        /// GameClock time of the sensor's last switch flip. The rig reads it to excuse a
        /// mismatch with the pump inside one logic tick (LogicCircuitManager.ClockTickInterval,
        /// LogicCircuitManager).
        /// </summary>
        public float LastToggleTime { get; private set; } = -1f;

        /// <summary>
        /// Logic ticks fired since the sensor's last switch flip (-1 before the first flip). The
        /// rig excuses a sensor/pump mismatch only while this is 0. Logic ticks run only on render
        /// frames (LogicCircuitManager, fed Time.deltaTime from Game), so a flip can
        /// wait 0.1 s plus one scaled frame for its tick; a time window misses that slack. The tick that follows the flip
        /// propagates it: LogicEventSender.SetValue stores the value at once (LogicEventSender),
        /// and PropagateSignals (LogicCircuitManager) delivers it to the pump's
        /// LogicOperationalController in that same tick (LogicOperationalController).
        /// </summary>
        public int LogicTicksSinceToggle { get; private set; } = -1;

        private void OnLogicTick()
        {
            if (LogicTicksSinceToggle >= 0)
            {
                LogicTicksSinceToggle++;
            }
        }

        protected override void OnSpawn()
        {
            base.OnSpawn();
            OnToggle += on =>
            {
                LastToggleTime = GameClock.Instance != null ? GameClock.Instance.GetTime() : -1f;
                LogicTicksSinceToggle = 0;
            };
            if (Game.Instance != null && Game.Instance.logicCircuitManager != null)
            {
                Game.Instance.logicCircuitManager.onLogicTick += OnLogicTick;
            }
        }

        protected override void OnCleanUp()
        {
            if (Game.Instance != null && Game.Instance.logicCircuitManager != null)
            {
                Game.Instance.logicCircuitManager.onLogicTick -= OnLogicTick;
            }
            base.OnCleanUp();
        }

        /// <summary>
        /// The base's update without its mass gate. ConduitThresholdSensor.ConduitUpdate
        /// (ConduitThresholdSensor) returns while the tile holds no mass, which is right for
        /// a temperature reading and wrong here: a liquid tile with no liquid in it still has a
        /// headspace pressure, and a sensor frozen on its last state would leave the pump gated
        /// open (or shut) on a reading that no longer exists. Same comparison as the base's: above the threshold is "above", at or under it is not.
        /// </summary>
        protected override void ConduitUpdate(float dt)
        {
            bool above = CurrentValue > Threshold;
            bool wantOn = ActivateAboveThreshold ? above : !above;
            if (wantOn != IsSwitchedOn)
            {
                Toggle();
            }
        }

        public override float CurrentValue
        {
            get
            {
                if (TryRead(out float pa))
                {
                    lastValuePa = pa;
                }
                return lastValuePa;
            }
        }

        private bool TryRead(out float pressurePa)
        {
            pressurePa = 0f;
            int cell = Grid.PosToCell(this);
            if (!Grid.IsValidCell(cell))
            {
                return false;
            }
            if (conduitType == ConduitType.Liquid)
            {
                return PipeNetworkFacade.TryReadNetwork(cell, PipeContentType.Liquid,
                        out PipeNetworkReading reading)
                    && reading.CellCount > 0
                    && PipeMatterFacade.TryGetLiquidHeadspacePressurePa(reading, out pressurePa);
            }
            if (PipeNetworkFacade.TryGetNetworkState(cell, PipeContentType.Gas,
                    out PipeNetworkState state))
            {
                pressurePa = state.PressurePa;
                return true;
            }
            return false;
        }

        public float RangeMin => 0f;

        public float RangeMax => MaxPa;

        public LocString Title => new LocString("Pipe Pressure");

        public LocString ThresholdValueName => new LocString("Pressure");

        public string AboveToolTip => "Will send a Green Signal if the pipe is above this pressure";

        public string BelowToolTip => "Will send a Green Signal if the pipe is below this pressure";

        public ThresholdScreenLayoutType LayoutType => ThresholdScreenLayoutType.SliderBar;

        public int IncrementScale => 1;

        public NonLinearSlider.Range[] GetRanges => new NonLinearSlider.Range[3]
        {
            new NonLinearSlider.Range(40f, FineReadoutBelowPa),
            new NonLinearSlider.Range(30f, 200000f),
            new NonLinearSlider.Range(30f, MaxPa),
        };

        public float GetRangeMinInputField() => RangeMin / PascalsPerKilopascal;

        public float GetRangeMaxInputField() => RangeMax / PascalsPerKilopascal;

        public LocString ThresholdValueUnits() => new LocString("kPa");

        public string Format(float value, bool units)
        {
            string text = (value / PascalsPerKilopascal).ToString(
                value < FineReadoutBelowPa ? "F3" : "F1");
            return units ? text + " kPa" : text;
        }

        public float ProcessedSliderValue(float input) => Mathf.Round(input);

        public float ProcessedInputValue(float input) => input * PascalsPerKilopascal;
    }

    /// <summary>The two buildings: vanilla's ConduitSensorConfig shape, one per pipe kind.</summary>
    public abstract class PipePressureSensorConfigBase : ConduitSensorConfig
    {
        protected abstract string Id { get; }
        protected abstract string Anim { get; }
        protected abstract HashSet<Tag> OverlayIds { get; }

        public override BuildingDef CreateBuildingDef()
        {
            string key = "STRINGS.BUILDINGS.PREFABS." + Id.ToUpperInvariant() + ".";
            BuildingDef def = CreateBuildingDef(Id, Anim, BUILDINGS.CONSTRUCTION_MASS_KG.TIER0,
                MATERIALS.REFINED_METALS, new List<LogicPorts.Port>
                {
                    LogicPorts.Port.OutputPort(LogicSwitch.PORT_ID, new CellOffset(0, 0),
                        Strings.Get(key + "LOGIC_PORT"), Strings.Get(key + "LOGIC_PORT_ACTIVE"),
                        Strings.Get(key + "LOGIC_PORT_INACTIVE"), show_wire_missing_icon: true),
                });
            GeneratedBuildings.RegisterWithOverlay(OverlayIds, Id);
            return def;
        }

        public override void DoPostConfigureComplete(GameObject go)
        {
            base.DoPostConfigureComplete(go);
            PipePressureSensor sensor = go.AddComponent<PipePressureSensor>();
            sensor.conduitType = ConduitType;
            sensor.Threshold = 101325f;
            sensor.ActivateAboveThreshold = true;
            sensor.manuallyControlled = false;
            sensor.defaultState = false;
            go.GetComponent<KPrefabID>().AddTag(GameTags.OverlayInFrontOfConduits);
        }
    }

    public class GasPipePressureSensorConfig : PipePressureSensorConfigBase
    {
        public const string ID = "Mod1GasPipePressureSensor";
        protected override string Id => ID;
        protected override string Anim => "gas_temperature_sensor_kanim";
        protected override HashSet<Tag> OverlayIds => OverlayScreen.GasVentIDs;
        protected override ConduitType ConduitType => ConduitType.Gas;
    }

    public class LiquidPipePressureSensorConfig : PipePressureSensorConfigBase
    {
        public const string ID = "Mod1LiquidPipePressureSensor";
        protected override string Id => ID;
        protected override string Anim => "liquid_temperature_sensor_kanim";
        protected override HashSet<Tag> OverlayIds => OverlayScreen.LiquidVentIDs;
        protected override ConduitType ConduitType => ConduitType.Liquid;
    }

    internal static class PipePressureSensorStrings
    {
        internal static void Install()
        {
            Add(GasPipePressureSensorConfig.ID, "Gas Pipe Pressure Sensor",
                "the gas pipe network it sits on");
            Add(LiquidPipePressureSensorConfig.ID, "Liquid Pipe Pressure Sensor",
                "the vapour headspace over the liquid in the pipe network it sits on");
        }

        private static void Add(string id, string name, string reads)
        {
            string prefix = "STRINGS.BUILDINGS.PREFABS." + id.ToUpperInvariant() + ".";
            Strings.Add(prefix + "NAME", name);
            Strings.Add(prefix + "DESC",
                "Reads the pressure of " + reads + " and sends a signal on a threshold.");
            Strings.Add(prefix + "EFFECT",
                "Sends a Green Signal or a Red Signal when the pressure of " + reads
                + " crosses the set threshold. Gate a pump with it so the pump only runs while "
                + "there is gas to lift.");
            Strings.Add(prefix + "LOGIC_PORT", "Pipe Pressure");
            Strings.Add(prefix + "LOGIC_PORT_ACTIVE",
                "Sends a Green Signal when the pipe pressure is on the chosen side of the threshold");
            Strings.Add(prefix + "LOGIC_PORT_INACTIVE", "Otherwise, sends a Red Signal");
            ModUtil.AddBuildingToPlanScreen(new HashedString("Automation"), id,
                BUILDINGS.PlanSubcategoryName.sensors.ToString());
        }
    }
}
