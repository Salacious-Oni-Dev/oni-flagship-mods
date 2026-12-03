using System.Collections.Generic;

namespace Ic10
{
    // What the Console needs from whichever circuitboard is in its slot. The console keeps the board as this, so the save, the side screen and the links
    // work the same for both.
    public interface IIc10AirlockBoard
    {
        // The value the console's Setting reads (Console): the board's state enum as a number.
        int StateValue { get; }

        // The state is Disabled (Motherboard.IsError for both airlock boards).
        bool IsDisabled { get; }

        double Pressure { get; }

        bool Busy { get; }

        bool IsOperable { get; }

        IList<IIc10Device> Linked { get; }

        Ic10AirlockRole RoleFor(IIc10Device device);

        Ic10AirlockRole Link(IIc10Device device);

        bool Relink(IIc10Device device, Ic10AirlockRole role);

        void Unlink(IIc10Device device, bool touch = true);

        void InitializeAirlock();

        void Cycle();

        void Tick(double dt);

        int TaskStep { get; }

        double TaskWait { get; }

        double TaskCountdown { get; }

        // The state the running task is taking the chamber through (AdvancedAirlockControl's
        // transitState argument); 0 for a board whose task does not need it.
        int TaskTransit { get; }

        void Restore(int state, int step, double wait, double countdown, int transit);

        // The two lines of the board's Cycle button (RefreshScreen).
        string StateText { get; }
    }

    // AdvancedAirlockState (AdvancedAirlockState.cs), the values the console's Setting reads.
    public enum Ic10AdvancedAirlockState
    {
        Disabled = 0,
        PressurizingInternal = 1,
        PressurizedInternal = 2,
        DepressurizingInternal = 3,
        PressurizingExternal = 4,
        PressurizedExternal = 5,
        DepressurizingExternal = 6,
    }

    // Stationeers' Advanced Airlock circuitboard (AdvancedAirlockControl: AirlockControlBase,
    // AdvancedAirlockControl.cs, 894 lines) as rules with no game in them, in the same shape as
    // Ic10AirlockBoard: each async task is a list of steps, each wait game seconds counted down
    // by Tick's dt.
    //
    // Two vents and a target per side. Going out, the interior vent drains the chamber into its
    // own pipe (the store) and the exterior vent fills it to PressureExternal; coming in, the
    // exterior vent drains it into its pipe (to the outside) and the interior vent fills it from
    // the store to PressureInternal. So the chamber's air goes back where it came from on each
    // side.
    //
    // Behavior :
    // states, transitions, Cycle mapping, vent writes, 0.99 target, vacuum countdown,
    // 1 s settle, vent roles by link order (exterior first) same behavior
    // "locked" is the door in Logic mode game-specific behavior (B-)
    // the doors are Locked only while a task runs (close to open), not
    // while connected: a Locked ONI door is not pathed
    // through (Door), and a duplicant reaching the shut
    // door is the only press (B-) game-specific behavior
    // an unlinked door gets Lock 0 and Mode Operate (:651-682 unlock) same behavior
    // a duplicant at the shut door is the Cycle press game-specific behavior (B-)
    // depressurize and pressurize wait for both doors to read OpenNow 0 game-specific behavior (Door;
    // WaitDoorClose's IsDeviceActive loop, AirlockControlBase, is the same wait)
    // no warning lights, no speakers, no screen buttons: PressureInternal and
    // PressureExternal are set by another mod (BuildingSettings) or keep the
    // OneAtmosphere default design choice, signed
    //
    // MasterMotherboard / slave boards not ported (one console)
    public sealed class Ic10AdvancedAirlockBoard : IIc10AirlockBoard
    {
        // AdvancedAirlockControl, AirlockControlBase.VacuumPressure.
        public const double DefaultPressure = Ic10AirlockBoard.OneAtmosphere;
        public const double DefaultPressureMax = Ic10AirlockBoard.DefaultInternalPressure;

        private const double Epsilon = 1e-6;

        // Numbers are saved (TaskStep); append only.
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
            DepressurizeDoorsStill,
            DepressurizeVentsOn,
            DepressurizeDrain,
            DepressurizeVentsOff,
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

        private Step _step;
        private double _wait;
        private double _countdown;
        private Ic10AdvancedAirlockState _transit;
        // _pressurizeToo (AdvancedAirlockControl): the target the running fill was given.
        private double _pressurizeToo = DefaultPressure;

        public Ic10AdvancedAirlockBoard(Ic10EnumSet enums)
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
            PressureInternal = DefaultPressure;
            PressureExternal = DefaultPressure;
        }

        public Ic10AdvancedAirlockState State { get; private set; }

        public int StateValue
        {
            get { return (int)State; }
        }

        public bool IsDisabled
        {
            get { return State == Ic10AdvancedAirlockState.Disabled; }
        }

        // The per-side targets, kPa (AdvancedAirlockControl.PressureInternal/PressureExternal).
        public double PressureInternal { get; set; }
        public double PressureExternal { get; set; }

        public double Pressure { get; private set; }

        public IIc10Device Exterior { get; private set; }
        public IIc10Device Interior { get; private set; }
        public IIc10Device ExteriorVent { get; private set; }
        public IIc10Device InteriorVent { get; private set; }

        public IList<IIc10Device> Linked
        {
            get { return _linked.AsReadOnly(); }
        }

        public bool Busy
        {
            get { return _step != Step.Idle; }
        }

        // AdvancedAirlockControl.IsOperable (:173-187): both doors locked, a sensor, both vents.
        public bool IsOperable
        {
            get
            {
                return Exterior != null && Interior != null && IsLogicDoor(Exterior) && IsLogicDoor(Interior)
                    && _sensors.Count > 0 && ExteriorVent != null && InteriorVent != null;
            }
        }

        public string StateText
        {
            get
            {
                // RefreshScreen (:510-553).
                switch (State)
                {
                    case Ic10AdvancedAirlockState.PressurizingInternal:
                    case Ic10AdvancedAirlockState.PressurizingExternal:
                        return "CANCEL / PRESSURIZE";
                    case Ic10AdvancedAirlockState.PressurizedInternal:
                        return "CYCLE / TO EXTERIOR";
                    case Ic10AdvancedAirlockState.DepressurizingInternal:
                    case Ic10AdvancedAirlockState.DepressurizingExternal:
                        return "CANCEL / DEPRESSURIZE";
                    case Ic10AdvancedAirlockState.PressurizedExternal:
                        return "CYCLE / TO INTERIOR";
                    default:
                        return "ERROR / IN CONFIG";
                }
            }
        }

        public Ic10AirlockRole RoleFor(IIc10Device device)
        {
            if (_linked.Contains(device))
            {
                return RoleOfLinked(device);
            }
            if (IsDoor(device))
            {
                return Exterior == null ? Ic10AirlockRole.Exterior : Interior == null ? Ic10AirlockRole.Interior : Ic10AirlockRole.None;
            }
            if (IsVent(device))
            {
                // OnDeviceListChanged (:747-757): the first free vent is the exterior one.
                return ExteriorVent == null ? Ic10AirlockRole.ExteriorVent
                    : InteriorVent == null ? Ic10AirlockRole.InteriorVent : Ic10AirlockRole.Vent;
            }
            if (IsSensor(device))
            {
                return Ic10AirlockRole.Sensor;
            }
            return Ic10AirlockRole.None;
        }

        // OnDeviceListChanged for one device added (:640-861): doors locked, vents off and
        // locked, then InitializeAirlock. A third vent is kept on the list and switched with
        // the rest (PoweredVents) but has no side.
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
                case Ic10AirlockRole.ExteriorVent:
                case Ic10AirlockRole.InteriorVent:
                case Ic10AirlockRole.Vent:
                    AddVent(device, role);
                    Write(device, _on, 0);
                    Write(device, _lock, 1);
                    break;
                case Ic10AirlockRole.Sensor:
                    _sensors.Add(device);
                    break;
            }
            _linked.Add(device);
            InitializeAirlock();
            return role;
        }

        // Back from a save in the role it had, with no write (the _initialize gate, :741/:764).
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
                case Ic10AirlockRole.ExteriorVent:
                    if (ExteriorVent != null || !IsVent(device))
                    {
                        return false;
                    }
                    AddVent(device, role);
                    break;
                case Ic10AirlockRole.InteriorVent:
                    if (InteriorVent != null || !IsVent(device))
                    {
                        return false;
                    }
                    AddVent(device, role);
                    break;
                case Ic10AirlockRole.Vent:
                    if (!IsVent(device))
                    {
                        return false;
                    }
                    AddVent(device, role);
                    break;
                case Ic10AirlockRole.Sensor:
                    if (!IsSensor(device))
                    {
                        return false;
                    }
                    _sensors.Add(device);
                    break;
                default:
                    return false;
            }
            _linked.Add(device);
            return true;
        }

        // A device removed (:651-714 and the PoweredVents sweep :793-811): unlocked, a vent off and
        // ResetVent, and its side left empty for the next one linked.
        public void Unlink(IIc10Device device, bool touch = true)
        {
            if (!_linked.Remove(device))
            {
                return;
            }
            IIc10Device written = touch ? device : null;
            if (device == Exterior || device == Interior)
            {
                Write(written, _lock, 0);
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
                if (device == ExteriorVent)
                {
                    ExteriorVent = null;
                }
                if (device == InteriorVent)
                {
                    InteriorVent = null;
                }
                Write(written, _on, 0);
                Write(written, _lock, 0);
                bool outward = Read(written, _mode) < 1.0;
                Write(written, _pressureExternal, outward ? Ic10AirlockBoard.OneAtmosphere : 0);
                Write(written, _pressureInternal, outward ? 0 : DefaultPressureMax);
            }
            else
            {
                _sensors.Remove(device);
            }
            InitializeAirlock();
        }

        // InitializeAirlock (:454-502).
        public void InitializeAirlock()
        {
            if (!IsOperable)
            {
                State = Ic10AdvancedAirlockState.Disabled;
                return;
            }
            if (State != Ic10AdvancedAirlockState.Disabled)
            {
                return;
            }
            bool interiorOpen = Read(Interior, _open) >= 1.0;
            bool exteriorOpen = Read(Exterior, _open) >= 1.0;
            if (!interiorOpen && exteriorOpen)
            {
                State = Ic10AdvancedAirlockState.PressurizedExternal;
                SetVents(_on, 0);
            }
            if (interiorOpen && !exteriorOpen)
            {
                State = Ic10AdvancedAirlockState.PressurizedInternal;
                SetVents(_on, 0);
            }
            if (interiorOpen == exteriorOpen)
            {
                // QUIRK (:494-495): the state is set to PressurizedInternal first and the task is
                // then started for PressurizingInternal, so its fill loop (State == transit)
                // ends at once: the doors shut, the vents switch, and after the 1 s settle the
                // inner door opens without a fill.
                State = Ic10AdvancedAirlockState.PressurizedInternal;
                StartTask(Ic10AdvancedAirlockState.PressurizingInternal);
            }
        }

        // ButtonCycleAirlock (:863-893): the state each press asks for. A press while a task
        // runs flips the state, which ends the running loop at once; the task still goes on to
        // its end state ("Hurry Up").
        public void Cycle()
        {
            switch (State)
            {
                case Ic10AdvancedAirlockState.PressurizingInternal:
                case Ic10AdvancedAirlockState.PressurizedInternal:
                    SetState(Ic10AdvancedAirlockState.DepressurizingInternal);
                    break;
                case Ic10AdvancedAirlockState.DepressurizingInternal:
                    SetState(Ic10AdvancedAirlockState.PressurizingInternal);
                    break;
                case Ic10AdvancedAirlockState.PressurizingExternal:
                case Ic10AdvancedAirlockState.PressurizedExternal:
                    SetState(Ic10AdvancedAirlockState.DepressurizingExternal);
                    break;
                case Ic10AdvancedAirlockState.DepressurizingExternal:
                    SetState(Ic10AdvancedAirlockState.PressurizingExternal);
                    break;
            }
        }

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
            IIc10Device shut = State == Ic10AdvancedAirlockState.PressurizedInternal ? Exterior
                : State == Ic10AdvancedAirlockState.PressurizedExternal ? Interior : null;
            if (shut != null && shut.CanLogicRead(_setting) && shut.GetLogicValue(_setting) >= 1.0)
            {
                Write(shut, _setting, 0);
                Cycle();
            }
        }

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

        public int TaskTransit
        {
            get { return (int)_transit; }
        }

        public void Restore(int state, int step, double wait, double countdown, int transit)
        {
            State = state >= 0 && state <= (int)Ic10AdvancedAirlockState.DepressurizingExternal
                ? (Ic10AdvancedAirlockState)state : Ic10AdvancedAirlockState.Disabled;
            _step = step >= (int)Step.Idle && step <= (int)Step.DepressurizeVentsOff ? (Step)step : Step.Idle;
            _wait = wait;
            _countdown = countdown;
            _transit = transit >= 0 && transit <= (int)Ic10AdvancedAirlockState.DepressurizingExternal
                ? (Ic10AdvancedAirlockState)transit : Ic10AdvancedAirlockState.Disabled;
            _pressurizeToo = _transit == Ic10AdvancedAirlockState.PressurizingExternal ? PressureExternal : PressureInternal;
        }

        // The AirlockControlState setter (:131-171): a transit state starts its task unless one
        // is running.
        private void SetState(Ic10AdvancedAirlockState state)
        {
            State = state;
            if (_step != Step.Idle)
            {
                return;
            }
            switch (state)
            {
                case Ic10AdvancedAirlockState.PressurizingInternal:
                case Ic10AdvancedAirlockState.DepressurizingInternal:
                case Ic10AdvancedAirlockState.PressurizingExternal:
                case Ic10AdvancedAirlockState.DepressurizingExternal:
                    StartTask(state);
                    break;
            }
        }

        private void StartTask(Ic10AdvancedAirlockState transit)
        {
            _transit = transit;
            _wait = 0;
            _step = IsPressurizing(transit) ? Step.PressurizeStart : Step.DepressurizeStart;
        }

        private static bool IsPressurizing(Ic10AdvancedAirlockState transit)
        {
            return transit == Ic10AdvancedAirlockState.PressurizingInternal || transit == Ic10AdvancedAirlockState.PressurizingExternal;
        }

        private bool Internal
        {
            get
            {
                return _transit == Ic10AdvancedAirlockState.PressurizingInternal
                    || _transit == Ic10AdvancedAirlockState.DepressurizingInternal;
            }
        }

        // The endState each task is started with (:153-163).
        private Ic10AdvancedAirlockState EndState
        {
            get
            {
                switch (_transit)
                {
                    case Ic10AdvancedAirlockState.PressurizingInternal:
                        return Ic10AdvancedAirlockState.PressurizedInternal;
                    case Ic10AdvancedAirlockState.DepressurizingInternal:
                        return Ic10AdvancedAirlockState.PressurizingExternal;
                    case Ic10AdvancedAirlockState.PressurizingExternal:
                        return Ic10AdvancedAirlockState.PressurizedExternal;
                    default:
                        return Ic10AdvancedAirlockState.PressurizingInternal;
                }
            }
        }

        // UseComputerAfter(endState): set once the task has ended, so a transit end state starts
        // the next task.
        private void Finish()
        {
            Ic10AdvancedAirlockState end = EndState;
            _step = Step.Idle;
            SetState(end);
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
                    // Pressurizing with WaitDoorClose (AirlockControlBase);
                    // no lights, so no 2 s warning.
                    case Step.PressurizeStart:
                        if (!IsOperable)
                        {
                            ReleaseDoors();
                            _step = Step.Idle;
                            return;
                        }
                        _step = Step.PressurizeCloseDoors;
                        break;
                    case Step.PressurizeCloseDoors:
                        if (!IsOperable || State != _transit)
                        {
                            ReleaseDoors();
                            _step = Step.PressurizeVentsOff;
                            break;
                        }
                        SetVents(_on, 0);
                        if (!LockDoors())
                        {
                            return;
                        }
                        _step = Step.PressurizeDoorsStill;
                        _wait = Ic10AirlockBoard.DoorDelay;
                        return;
                    case Step.PressurizeDoorsStill:
                        if (!IsOperable || State != _transit)
                        {
                            ReleaseDoors();
                            _step = Step.PressurizeVentsOff;
                            break;
                        }
                        if (ReleaseOccupiedDoors())
                        {
                            SetVents(_on, 0);
                            _step = Step.PressurizeCloseDoors;
                            return;
                        }
                        if (DoorsUnsealed())
                        {
                            return;
                        }
                        _step = Step.PressurizeVentsOn;
                        break;
                    case Step.PressurizeVentsOn:
                        {
                            IIc10Device fill = Internal ? InteriorVent : ExteriorVent;
                            IIc10Device other = Internal ? ExteriorVent : InteriorVent;
                            Write(fill, _on, 1);
                            Write(fill, _mode, 0);
                            Write(other, _on, 0);
                            _pressurizeToo = Internal ? PressureInternal : PressureExternal;
                            Write(fill, _pressureExternal, _pressurizeToo);
                            Write(fill, _pressureInternal, 0);
                            _step = Step.PressurizeFill;
                            break;
                        }
                    case Step.PressurizeFill:
                        // Continuous interlock:
                        // Stationeers checks the doors only before the vents start. Here a
                        // door that unseals while filling stops both vents and sends the task back
                        // through the close/wait sequence. Cancellation and inoperability keep
                        // precedence, and the door check runs before the pressure completion check.
                        if (IsOperable && State == _transit)
                        {
                            if (ReleaseOccupiedDoors() || DoorsUnsealed())
                            {
                                SetVents(_on, 0);
                                _step = Step.PressurizeCloseDoors;
                                break;
                            }
                            if (Pressure < _pressurizeToo * Ic10AirlockBoard.PressurizedFraction)
                            {
                                return;
                            }
                        }
                        _step = Step.PressurizeVentsOff;
                        break;
                    case Step.PressurizeVentsOff:
                        {
                            IIc10Device fill = Internal ? InteriorVent : ExteriorVent;
                            Write(fill, _on, 0);
                            Write(fill, _mode, 1);
                            SetVents(_on, 0);
                            SetVents(_mode, 1);
                            _step = Step.PressurizeOpen;
                            _wait = Ic10AirlockBoard.SettleDelay;
                            return;
                        }
                    case Step.PressurizeOpen:
                        {
                            bool inward = EndState == Ic10AdvancedAirlockState.PressurizedInternal;
                            Write(inward ? Interior : Exterior, _open, 1);
                            Write(inward ? Exterior : Interior, _lock, 0);
                            Finish();
                            return;
                        }

                    // Depressurizing (:375-426).
                    case Step.DepressurizeStart:
                        if (!IsOperable)
                        {
                            ReleaseDoors();
                            _step = Step.Idle;
                            return;
                        }
                        _step = Step.DepressurizeCloseDoors;
                        break;
                    case Step.DepressurizeCloseDoors:
                        if (!IsOperable || State != _transit)
                        {
                            ReleaseDoors();
                            _step = Step.DepressurizeVentsOff;
                            break;
                        }
                        SetVents(_on, 0);
                        if (!LockDoors())
                        {
                            return;
                        }
                        _step = Step.DepressurizeDoorsStill;
                        _wait = Ic10AirlockBoard.DoorDelay;
                        return;
                    case Step.DepressurizeDoorsStill:
                        if (!IsOperable || State != _transit)
                        {
                            ReleaseDoors();
                            _step = Step.DepressurizeVentsOff;
                            break;
                        }
                        if (ReleaseOccupiedDoors())
                        {
                            SetVents(_on, 0);
                            _countdown = Ic10AirlockBoard.VacuumCountdown;
                            _step = Step.DepressurizeCloseDoors;
                            return;
                        }
                        if (DoorsUnsealed())
                        {
                            return;
                        }
                        _step = Step.DepressurizeVentsOn;
                        break;
                    case Step.DepressurizeVentsOn:
                        {
                            IIc10Device drain = Internal ? InteriorVent : ExteriorVent;
                            IIc10Device other = Internal ? ExteriorVent : InteriorVent;
                            Write(drain, _pressureExternal, 0);
                            Write(drain, _pressureInternal, DefaultPressureMax);
                            Write(drain, _on, 1);
                            Write(drain, _mode, 1);
                            Write(other, _on, 0);
                            _countdown = Ic10AirlockBoard.VacuumCountdown;
                            _step = Step.DepressurizeDrain;
                            break;
                        }
                    case Step.DepressurizeDrain:
                        if (IsOperable && State == _transit)
                        {
                            // Continuous interlock (see PressurizeFill): an unsealed door stops both
                            // vents, resets the vacuum countdown and re-runs the close/wait sequence.
                            if (ReleaseOccupiedDoors() || DoorsUnsealed())
                            {
                                SetVents(_on, 0);
                                _countdown = Ic10AirlockBoard.VacuumCountdown;
                                _step = Step.DepressurizeCloseDoors;
                                break;
                            }
                            _countdown = Pressure <= Ic10AirlockBoard.VacuumPressure ? _countdown - dt : Ic10AirlockBoard.VacuumCountdown;
                            if (_countdown > Epsilon)
                            {
                                return;
                            }
                        }
                        _step = Step.DepressurizeVentsOff;
                        break;
                    case Step.DepressurizeVentsOff:
                        // :419-424: every vent back to 1 atm outward, off; no settle delay.
                        SetVents(_pressureExternal, Ic10AirlockBoard.OneAtmosphere);
                        SetVents(_on, 0);
                        SetVents(_mode, 0);
                        Finish();
                        return;

                    default:
                        ReleaseDoors();
                        _step = Step.Idle;
                        return;
                }
            }
        }

        // Wait until both doors are shut. An Auto door can remain open while openCount is positive; forcing
        // Locked makes its cells impassable and can strand a Duplicant already inside. Gate locking on
        // occupancy of the door's own cells and wait without a timeout, as Stationeers airlock control
        // does. A Duplicant waiting beside the door does not count as occupying it. Keep the IC10 Lock
        // write timing unchanged.
        private bool LockDoors()
        {
            Write(Exterior, _open, 0);
            Write(Interior, _open, 0);
            // An occupied door gets no Lock 1, and one that already holds it (written on an
            // earlier tick of this wait, the duplicant entering before Door.Sim200ms applied
            // it) is handed back to Auto, or the wait would hold its occupant in a Locked door.
            bool exteriorOccupied = Occupied(Exterior);
            bool interiorOccupied = Occupied(Interior);
            if (exteriorOccupied) ReleaseOccupiedDoor(Exterior); else Write(Exterior, _lock, 1);
            if (interiorOccupied) ReleaseOccupiedDoor(Interior); else Write(Interior, _lock, 1);
            return !exteriorOccupied && !interiorOccupied;
        }

        private static bool Occupied(IIc10Device door)
        {
            return door is Ic10OniBuilding building && building.DoorOccupied;
        }

        private bool ReleaseOccupiedDoors()
        {
            // Evaluate both doors even when the first one needs releasing.
            bool exterior = ReleaseOccupiedDoor(Exterior);
            bool interior = ReleaseOccupiedDoor(Interior);
            return exterior || interior;
        }

        private bool ReleaseOccupiedDoor(IIc10Device door)
        {
            if (Read(door, _lock) < 1 || !Occupied(door)) return false;
            Write(door, _lock, 0);
            return true;
        }

        // A task that ends without opening a door hands both back to Auto, shut, so a duplicant
        // can path to one and press. Lock 0 changes only a Locked door (Ic10OniBuilding).
        private void ReleaseDoors()
        {
            Write(Exterior, _lock, 0);
            Write(Interior, _lock, 0);
        }

        // Either door reads OpenNow (Ic10OniViews DoorUnsealed: open, opening or closing, or a door
        // cell not solid).
        private bool DoorsUnsealed()
        {
            return Read(Exterior, _openNow) >= 1.0 || Read(Interior, _openNow) >= 1.0;
        }

        private void AddVent(IIc10Device device, Ic10AirlockRole role)
        {
            _vents.Add(device);
            if (role == Ic10AirlockRole.ExteriorVent)
            {
                ExteriorVent = device;
            }
            else if (role == Ic10AirlockRole.InteriorVent)
            {
                InteriorVent = device;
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
            if (device == ExteriorVent)
            {
                return Ic10AirlockRole.ExteriorVent;
            }
            if (device == InteriorVent)
            {
                return Ic10AirlockRole.InteriorVent;
            }
            if (_vents.Contains(device))
            {
                return Ic10AirlockRole.Vent;
            }
            return _sensors.Contains(device) ? Ic10AirlockRole.Sensor : Ic10AirlockRole.None;
        }

        private bool IsDoor(IIc10Device device)
        {
            return device.CanLogicWrite(_open) && device.CanLogicWrite(_mode);
        }

        private bool IsVent(IIc10Device device)
        {
            return device.CanLogicWrite(_on) && device.CanLogicWrite(_mode) && device.CanLogicWrite(_pressureExternal);
        }

        private bool IsSensor(IIc10Device device)
        {
            return device.CanLogicRead(_pressure);
        }

        private bool IsLogicDoor(IIc10Device door)
        {
            return Read(door, _mode) >= Ic10DoorButton.Logic;
        }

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
