using System.Collections.Generic;

namespace Ic10
{
    // AirlockControlState, the values the console's Setting reads (Console). None, Override
    // and OverrideCount belong to AdvancedAirlockControl, which this board is not.
    public enum Ic10AirlockState
    {
        Disabled = 0,
        Pressurizing = 1,
        Pressurized = 2,
        Depressurizing = 3,
        Depressurized = 4,
    }

    // What a linked device does on the board, as DeviceListChangeTask labels it
    // (AirlockControl). Speakers are not here: ONI has no speaker device.
    public enum Ic10AirlockRole
    {
        None = 0,
        Exterior,
        Interior,
        Vent,
        Sensor,
        Light,
        // AdvancedAirlockControl's two vents (Ic10AdvancedAirlockBoard). Appended: a save holds
        // the role as its number.
        ExteriorVent,
        InteriorVent,
    }

    // Stationeers' Airlock circuitboard (AirlockControl: AirlockControlBase) as rules with no
    // game in them. The game half is the Console building, which calls Tick from its Sim200ms
    // .
    //
    // Stationeers runs each cycle as one async task (AirlockPressurize, AirlockDepressurize) on
    // UniTask.Delay in scaled game time. Here the same task is a list of steps, and each wait is
    // game seconds counted down by Tick's dt. A wait starts on the tick it is set and ends on the
    // tick its time has run out, so at ONI's 0.2 s step the 2 s warning, 0.2 s door delay and 1 s
    // vent settle are exact, and a 0.1 s delay takes one step (register B-).
    //
    // Two things ONI's door forces (register B-, B-):
    // "locked" is the door in Logic mode (Mode 1), not the door's Lock: an ONI door has one
    // control state, Opened, Auto or Locked, so a Locked door
    // cannot also be Open, and a Stationeers airlock door is both. A Logic door that is not
    // Opened is held shut against duplicants, which is what the
    // lock is for.
    // a duplicant arriving at the shut door is the press; at rest the board reads that as the console's Cycle button (B-).
    public sealed class Ic10AirlockBoard : IIc10AirlockBoard
    {
        // AirlockControlBase and AirlockControl, in seconds and kPa.
        public const double WarningDelay = 2.0;
        public const double DoorDelay = 0.2;
        public const double BusyDelay = 0.1;
        public const double EndDelay = 0.1;
        public const double SettleDelay = 1.0;
        public const double VacuumCountdown = 1.0;
        public const double VacuumPressure = 0.004999999888241291;
        public const double OneAtmosphere = 101.325;
        public const double PressurizedFraction = 0.9900000095367432;
        public const double DefaultInternalPressure = 50662.5;

        // A wait has run out when what is left is below this: ten 0.2 s steps do not sum to
        // exactly 2.0 in doubles.
        private const double Epsilon = 1e-6;

        private enum Step
        {
            Idle = 0,
            PressurizeStart,
            PressurizeCloseDoors,
            PressurizeDoorsStill,
            PressurizeVentsOn,
            PressurizeFill,
            PressurizeVentsOff,
            PressurizeOpen,
            DepressurizeStart,
            DepressurizeCloseDoors,
            DepressurizeVentsOn,
            DepressurizeDrain,
            DepressurizeVentsOff,
            DepressurizeOpen,
            // Appended, not placed after DepressurizeCloseDoors: a save holds the step as its
            // number (TaskStep/Restore), so the values above keep their meaning.
            DepressurizeDoorsStill,
        }

        private readonly int _open;
        private readonly int _openNow;
        private readonly int _mode;
        private readonly int _setting;
        private readonly int _on;
        private readonly int _lock;
        private readonly int _pressure;
        private readonly int _pressureExternal;
        private readonly int _pressureInternal;

        private readonly List<IIc10Device> _linked = new List<IIc10Device>();
        private readonly List<IIc10Device> _vents = new List<IIc10Device>();
        private readonly List<IIc10Device> _sensors = new List<IIc10Device>();
        private readonly List<IIc10Device> _lights = new List<IIc10Device>();

        private Step _step;
        private double _wait;
        private double _countdown;

        public Ic10AirlockBoard(Ic10EnumSet enums)
        {
            Ic10EnumTable t = enums.LogicType;
            _open = t.ValueOf("Open");
            _openNow = t.ValueOf("OpenNow");
            _mode = t.ValueOf("Mode");
            _setting = t.ValueOf("Setting");
            _on = t.ValueOf("On");
            _lock = t.ValueOf("Lock");
            _pressure = t.ValueOf("Pressure");
            _pressureExternal = t.ValueOf("PressureExternal");
            _pressureInternal = t.ValueOf("PressureInternal");
        }

        public Ic10AirlockState State { get; private set; }

        // AirlockControlBase._pressure: the mean of the linked sensors at the last Tick.
        public double Pressure { get; private set; }

        public IIc10Device Exterior { get; private set; }
        public IIc10Device Interior { get; private set; }

        // Every linked device in link order, which is what a save keeps: the roles come
        // back from the order and what each device answers.
        public IList<IIc10Device> Linked
        {
            get { return _linked.AsReadOnly(); }
        }

        // AirlockProcessing.Status == Pending.
        public bool Busy
        {
            get { return _step != Step.Idle; }
        }

        // AirlockControlBase.DoWarnings, without speakers.
        public bool DoWarnings
        {
            get { return _lights.Count > 0; }
        }

        // AirlockControlBase.IsOperable (AirlockControlBase).
        public bool IsOperable
        {
            get
            {
                return Exterior != null && Interior != null && IsLogicDoor(Exterior) && IsLogicDoor(Interior)
                    && _sensors.Count > 0 && _vents.Count > 0;
            }
        }

        // What a device would be if linked now; None if the board has no use for it. A device
        // qualifies by the logic it answers (B-: a vanilla building takes no marker interface).
        public Ic10AirlockRole RoleFor(IIc10Device device)
        {
            int index = _linked.IndexOf(device);
            if (index >= 0)
            {
                return RoleOfLinked(device);
            }
            if (IsDoor(device))
            {
                // A third door is not taken (DeviceListChangeTask leaves its button dead).
                return Exterior == null ? Ic10AirlockRole.Exterior : Interior == null ? Ic10AirlockRole.Interior : Ic10AirlockRole.None;
            }
            if (IsVent(device))
            {
                return Ic10AirlockRole.Vent;
            }
            if (IsSensor(device))
            {
                return Ic10AirlockRole.Sensor;
            }
            if (IsLight(device))
            {
                return Ic10AirlockRole.Light;
            }
            return Ic10AirlockRole.None;
        }

        // OnDeviceListChanged for one device added. Doors are locked at once; vents and lights
        // are switched off and locked (AirlockControl: vents:457-460, lights:470-473, doors:482-495). Then InitializeAirlock.
        public Ic10AirlockRole Link(IIc10Device device)
        {
            if (device == null || _linked.Contains(device))
            {
                return device == null ? Ic10AirlockRole.None : RoleOfLinked(device);
            }
            Ic10AirlockRole role = RoleFor(device);
            switch (role)
            {
                case Ic10AirlockRole.None:
                    return role;
                case Ic10AirlockRole.Exterior:
                    Exterior = device;
                    Write(device, _mode, Ic10DoorButton.Logic);
                    break;
                case Ic10AirlockRole.Interior:
                    Interior = device;
                    Write(device, _mode, Ic10DoorButton.Logic);
                    break;
                case Ic10AirlockRole.Vent:
                    _vents.Add(device);
                    Write(device, _on, 0);
                    Write(device, _lock, 1);
                    break;
                case Ic10AirlockRole.Sensor:
                    _sensors.Add(device);
                    break;
                case Ic10AirlockRole.Light:
                    _lights.Add(device);
                    Write(device, _on, 0);
                    Write(device, _lock, 1);
                    break;
            }
            _linked.Add(device);
            InitializeAirlock();
            return role;
        }

        // A device back from a save in the role it had: no write and no InitializeAirlock, so a
        // vent running mid-cycle stays on (Stationeers skips its writes while loading, the
        // _initialize gate at AirlockControl/:470). False, and nothing linked, when the
        // device no longer answers for the role or the role is taken. Restore follows.
        public bool Relink(IIc10Device device, Ic10AirlockRole role)
        {
            if (device == null || _linked.Contains(device))
            {
                return false;
            }
            switch (role)
            {
                case Ic10AirlockRole.Exterior:
                    if (Exterior != null || !IsDoor(device))
                    {
                        return false;
                    }
                    Exterior = device;
                    break;
                case Ic10AirlockRole.Interior:
                    if (Interior != null || !IsDoor(device))
                    {
                        return false;
                    }
                    Interior = device;
                    break;
                case Ic10AirlockRole.Vent:
                    if (!IsVent(device))
                    {
                        return false;
                    }
                    _vents.Add(device);
                    break;
                case Ic10AirlockRole.Sensor:
                    if (!IsSensor(device))
                    {
                        return false;
                    }
                    _sensors.Add(device);
                    break;
                case Ic10AirlockRole.Light:
                    if (!IsLight(device))
                    {
                        return false;
                    }
                    _lights.Add(device);
                    break;
                default:
                    return false;
            }
            _linked.Add(device);
            return true;
        }

        // OnDeviceListChanged for one device removed: it is unlocked, and a door's role is left
        // empty for the next door linked (AirlockControl). touch false
        // drops a device that is gone (demolished) without writing to it.
        public void Unlink(IIc10Device device, bool touch = true)
        {
            if (!_linked.Remove(device))
            {
                return;
            }
            IIc10Device written = touch ? device : null;
            if (device == Exterior || device == Interior)
            {
                Write(written, _mode, Ic10DoorButton.Operate);
                if (device == Exterior)
                {
                    Exterior = null;
                }
                else
                {
                    Interior = null;
                }
            }
            else if (_vents.Remove(device))
            {
                // Off, unlocked, and ResetVent (ActiveVent): its mode's setpoints.
                Write(written, _on, 0);
                Write(written, _lock, 0);
                bool outward = Read(written, _mode) < 1.0;
                Write(written, _pressureExternal, outward ? OneAtmosphere : 0);
                Write(written, _pressureInternal, outward ? 0 : DefaultInternalPressure);
            }
            else if (_lights.Remove(device))
            {
                Write(written, _on, 0);
                Write(written, _lock, 0);
            }
            else
            {
                _sensors.Remove(device);
            }
            InitializeAirlock();
        }

        // AirlockControl.InitializeAirlock (AirlockControl).
        public void InitializeAirlock()
        {
            if (!IsOperable)
            {
                State = Ic10AirlockState.Disabled;
                return;
            }
            if (State != Ic10AirlockState.Disabled)
            {
                return;
            }
            bool interiorOpen = Read(Interior, _open) >= 1.0;
            bool exteriorOpen = Read(Exterior, _open) >= 1.0;
            if (!interiorOpen && exteriorOpen)
            {
                State = Ic10AirlockState.Depressurized;
                SetVents(_on, 0);
            }
            if (interiorOpen && !exteriorOpen)
            {
                State = Ic10AirlockState.Pressurized;
                SetVents(_on, 0);
            }
            if (interiorOpen == exteriorOpen)
            {
                // QUIRK: Stationeers sets the state, whose setter starts AirlockPressurize, and
                // then starts a second one itself (:301-302). Both send the same writes; one runs.
                SetState(Ic10AirlockState.Pressurizing);
            }
        }

        // ButtonCycleAirlock (AirlockControl). At rest it starts the other cycle. While
        // cycling it flips the state, which ends the running task's wait at once: the task goes
        // on to open the door it was heading for (the "Hurry Up" achievement), it does not turn
        // back.
        public void Cycle()
        {
            switch (State)
            {
                case Ic10AirlockState.Pressurized:
                case Ic10AirlockState.Pressurizing:
                    SetState(Ic10AirlockState.Depressurizing);
                    break;
                case Ic10AirlockState.Depressurized:
                case Ic10AirlockState.Depressurizing:
                    SetState(Ic10AirlockState.Pressurizing);
                    break;
            }
        }

        // One game step of dt seconds: read the sensors (OnThreadUpdate), run the task, and at
        // rest take a duplicant's press on the shut door as Cycle.
        public void Tick(double dt)
        {
            Pressure = MeanPressure();
            if (_step != Step.Idle)
            {
                Advance(dt);
                return;
            }
            if (!IsOperable)
            {
                return;
            }
            IIc10Device shut = State == Ic10AirlockState.Pressurized ? Exterior
                : State == Ic10AirlockState.Depressurized ? Interior : null;
            if (shut != null && shut.CanLogicRead(_setting) && shut.GetLogicValue(_setting) >= 1.0)
            {
                Write(shut, _setting, 0);
                Cycle();
            }
        }

        // The AirlockControlState setter: a cycle state starts its task unless one is running.
        private void SetState(Ic10AirlockState state)
        {
            State = state;
            if (_step != Step.Idle)
            {
                return;
            }
            if (state == Ic10AirlockState.Pressurizing)
            {
                _step = Step.PressurizeStart;
                _wait = 0;
            }
            else if (state == Ic10AirlockState.Depressurizing)
            {
                _step = Step.DepressurizeStart;
                _wait = 0;
            }
        }

        private void Advance(double dt)
        {
            if (_wait > 0)
            {
                _wait -= dt;
                if (_wait > Epsilon)
                {
                    return;
                }
                _wait = 0;
            }
            while (true)
            {
                switch (_step)
                {
                    // AirlockPressurize (AirlockControl), with WaitDoorClose
                    // (AirlockControlBase).
                    case Step.PressurizeStart:
                        if (!IsOperable)
                        {
                            _step = Step.Idle;
                            return;
                        }
                        _step = Step.PressurizeCloseDoors;
                        if (DoWarnings)
                        {
                            SetLights(true);
                            _wait = WarningDelay;
                            return;
                        }
                        break;
                    case Step.PressurizeCloseDoors:
                        Write(Exterior, _open, 0);
                        Write(Interior, _open, 0);
                        _step = Step.PressurizeDoorsStill;
                        _wait = DoorDelay;
                        return;
                    case Step.PressurizeDoorsStill:
                        if (Read(Exterior, _openNow) >= 1.0 || Read(Interior, _openNow) >= 1.0)
                        {
                            return;
                        }
                        _step = Step.PressurizeVentsOn;
                        break;
                    case Step.PressurizeVentsOn:
                        SetVents(_on, 1);
                        SetVents(_mode, 0);
                        _step = Step.PressurizeFill;
                        break;
                    case Step.PressurizeFill:
                        if (IsOperable && State == Ic10AirlockState.Pressurizing && Pressure < OneAtmosphere * PressurizedFraction)
                        {
                            return;
                        }
                        _step = Step.PressurizeVentsOff;
                        break;
                    case Step.PressurizeVentsOff:
                        SetVents(_on, 0);
                        SetVents(_mode, 1);
                        _step = Step.PressurizeOpen;
                        _wait = EndDelay;
                        return;
                    case Step.PressurizeOpen:
                        Write(Interior, _open, 1);
                        SetLights(false);
                        _step = Step.Idle;
                        // UseComputerAfter(Pressurized): set once the task has ended.
                        SetState(Ic10AirlockState.Pressurized);
                        return;

                    // AirlockDepressurize (AirlockControl).
                    case Step.DepressurizeStart:
                        if (!IsOperable)
                        {
                            _step = Step.Idle;
                            return;
                        }
                        _step = Step.DepressurizeCloseDoors;
                        if (DoWarnings)
                        {
                            SetLights(true);
                            _wait = WarningDelay;
                            return;
                        }
                        break;
                    case Step.DepressurizeCloseDoors:
                        // Wait for both doors to report OpenNow zero before depressurizing, as
                        // pressurization already does. Stationeers doors close when commanded, but an ONI
                        // door can remain closeblocked while a Duplicant or blocking object occupies it.
                        // Draining before it closes would pull gas from the cabin through the open inner
                        // door at the full pipe setpoint.
                        Write(Exterior, _open, 0);
                        Write(Interior, _open, 0);
                        _step = Step.DepressurizeDoorsStill;
                        _wait = DoorDelay;
                        return;
                    case Step.DepressurizeDoorsStill:
                        if (Read(Exterior, _openNow) >= 1.0 || Read(Interior, _openNow) >= 1.0)
                        {
                            return;
                        }
                        _step = Step.DepressurizeVentsOn;
                        break;
                    case Step.DepressurizeVentsOn:
                        SetVents(_pressureExternal, 0);
                        SetVents(_on, 1);
                        SetVents(_mode, 1);
                        SetVents(_pressureInternal, DefaultInternalPressure);
                        _countdown = VacuumCountdown;
                        _step = Step.DepressurizeDrain;
                        break;
                    case Step.DepressurizeDrain:
                        // The chamber must read vacuum for the whole countdown; any reading above
                        // it starts the countdown again. Stationeers takes 0.1 off per 0.1 s poll,
                        // this takes dt off per step: the same second.
                        if (IsOperable && State == Ic10AirlockState.Depressurizing)
                        {
                            _countdown = Pressure <= VacuumPressure ? _countdown - dt : VacuumCountdown;
                            if (_countdown > Epsilon)
                            {
                                return;
                            }
                        }
                        _step = Step.DepressurizeVentsOff;
                        break;
                    case Step.DepressurizeVentsOff:
                        SetVents(_pressureExternal, OneAtmosphere);
                        SetVents(_on, 0);
                        SetVents(_mode, 0);
                        SetVents(_pressureInternal, 0);
                        _step = Step.DepressurizeOpen;
                        _wait = SettleDelay;
                        return;
                    case Step.DepressurizeOpen:
                        Write(Exterior, _open, 1);
                        SetLights(false);
                        _step = Step.Idle;
                        SetState(Ic10AirlockState.Depressurized);
                        return;

                    default:
                        _step = Step.Idle;
                        return;
                }
            }
        }

        // The running task, for a save: the step, the time its wait has left, and the
        // vacuum countdown. Restore puts all of them back with the state.
        public int TaskStep
        {
            get { return (int)_step; }
        }

        public double TaskWait
        {
            get { return _wait; }
        }

        public double TaskCountdown
        {
            get { return _countdown; }
        }

        public void Restore(Ic10AirlockState state, int step, double wait, double countdown)
        {
            State = state;
            _step = step >= (int)Step.Idle && step <= (int)Step.DepressurizeDoorsStill ? (Step)step : Step.Idle;
            _wait = wait;
            _countdown = countdown;
        }

        // IIc10AirlockBoard, for the console.
        public int StateValue
        {
            get { return (int)State; }
        }

        public bool IsDisabled
        {
            get { return State == Ic10AirlockState.Disabled; }
        }

        public int TaskTransit
        {
            get { return 0; }
        }

        void IIc10AirlockBoard.Restore(int state, int step, double wait, double countdown, int transit)
        {
            Restore((Ic10AirlockState)state, step, wait, countdown);
        }

        // RefreshScreen (AirlockControl).
        public string StateText
        {
            get
            {
                switch (State)
                {
                    case Ic10AirlockState.Pressurizing:
                        return "CANCEL / PRESSURIZE";
                    case Ic10AirlockState.Pressurized:
                        return "CYCLE / TO EXTERIOR";
                    case Ic10AirlockState.Depressurizing:
                        return "CANCEL / DEPRESSURIZE";
                    case Ic10AirlockState.Depressurized:
                        return "CYCLE / TO INTERIOR";
                    default:
                        return "ERROR / IN CONFIG";
                }
            }
        }

        private Ic10AirlockRole RoleOfLinked(IIc10Device device)
        {
            if (device == Exterior)
            {
                return Ic10AirlockRole.Exterior;
            }
            if (device == Interior)
            {
                return Ic10AirlockRole.Interior;
            }
            if (_vents.Contains(device))
            {
                return Ic10AirlockRole.Vent;
            }
            if (_sensors.Contains(device))
            {
                return Ic10AirlockRole.Sensor;
            }
            return _lights.Contains(device) ? Ic10AirlockRole.Light : Ic10AirlockRole.None;
        }

        // A door answers Open and the button Mode.
        private bool IsDoor(IIc10Device device)
        {
            return device.CanLogicWrite(_open) && device.CanLogicWrite(_mode);
        }

        // An IPoweredVent: On, Mode and PressureExternal.
        private bool IsVent(IIc10Device device)
        {
            return device.CanLogicWrite(_on) && device.CanLogicWrite(_mode) && device.CanLogicWrite(_pressureExternal);
        }

        // A GasSensor: Pressure to read.
        private bool IsSensor(IIc10Device device)
        {
            return device.CanLogicRead(_pressure);
        }

        // A WallLight: On.
        private bool IsLight(IIc10Device device)
        {
            return device.CanLogicWrite(_on);
        }

        private bool IsLogicDoor(IIc10Device door)
        {
            return Read(door, _mode) >= Ic10DoorButton.Logic;
        }

        // OnThreadUpdate (AirlockControlBase): the mean, NaN read as 0.
        private double MeanPressure()
        {
            if (_sensors.Count == 0)
            {
                return 0;
            }
            double sum = 0;
            foreach (IIc10Device sensor in _sensors)
            {
                sum += Read(sensor, _pressure);
            }
            double mean = sum / _sensors.Count;
            return double.IsNaN(mean) ? 0 : mean;
        }

        private void SetVents(int logicType, double value)
        {
            foreach (IIc10Device vent in _vents)
            {
                Write(vent, logicType, value);
            }
        }

        private void SetLights(bool on)
        {
            foreach (IIc10Device light in _lights)
            {
                Write(light, _on, on ? 1 : 0);
            }
        }

        private static double Read(IIc10Device device, int logicType)
        {
            return device != null && logicType >= 0 && device.CanLogicRead(logicType) ? device.GetLogicValue(logicType) : 0;
        }

        private static void Write(IIc10Device device, int logicType, double value)
        {
            if (device != null && logicType >= 0 && device.CanLogicWrite(logicType))
            {
                device.SetLogicValue(logicType, value);
            }
        }
    }
}
