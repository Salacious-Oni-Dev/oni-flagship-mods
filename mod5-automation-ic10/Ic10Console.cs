using System.Collections.Generic;
using System.Runtime.Serialization;
using HarmonyLib;
using Ic10;
using KSerialization;
using STRINGS;
using TUNING;
using UnityEngine;

namespace Mod5AutomationIc10
{
    // The Console provides Stationeers-style Airlock and Advanced Airlock circuitboards through
    // IIc10AirlockBoard. A duplicant installs the selected board. The side screen displays the
    // board controls because the one-cell building is too small to show them; the building displays
    // a status lamp and currently uses IC Housing art.
    //
    // A running board cycle continues without power, matching Stationeers airlock-control behavior.
    // Starting a cycle from the side screen or a duplicant's door press requires the console to be
    // powered.
    public class Ic10ConsoleConfig : IBuildingConfig
    {
        public const string Id = "Ic10Console";

        // Stationeers' Device.UsedPower default, as the housing; the Console prefab's own
        // figure is prefab data the the game's does not hold. unverified.
        public const float Watts = 10f;

        public override BuildingDef CreateBuildingDef()
        {
            // Refined metal, as the bricks: the Console kit's recipe (electronics.xml) is not
            // read yet. UNVERIFIED.
            BuildingDef def = BuildingTemplates.CreateBuildingDef(Id, 1, 1,
                "StructureCircuitHousing_kanim", 30, 30f, TUNING.BUILDINGS.CONSTRUCTION_MASS_KG.TIER0,
                MATERIALS.REFINED_METALS, 1600f, BuildLocationRule.Anywhere,
                TUNING.BUILDINGS.DECOR.PENALTY.TIER0, NOISE_POLLUTION.NONE);
            def.Overheatable = false;
            def.Floodable = false;
            def.Entombable = true;
            def.ViewMode = Ic10DataOverlay.ID;
            def.AudioCategory = "Metal";
            def.SceneLayer = Grid.SceneLayer.Building;
            def.RequiresPowerInput = true;
            // No automation port, as the housing.
            def.AddLogicPowerPort = false;
            def.EnergyConsumptionWhenActive = Watts;
            def.PowerInputOffset = new CellOffset(0, 0);
            def.SelfHeatKilowattsWhenActive = Watts / 1000f;
            def.ExhaustKilowattsWhenActive = 0f;
            def.AddSearchTerms(SEARCH_TERMS.AUTOMATION);
            return def;
        }

        public override void DoPostConfigureComplete(GameObject go)
        {
            go.AddOrGet<Ic10ConsoleBuilding>();
            go.AddOrGet<Ic10ConsoleInstaller>();
            go.AddOrGet<UserNameable>();
        }
    }

    // The circuitboards a console can take: Stationeers' Airlock and Advanced Airlock.
    public static class Ic10ConsoleBoards
    {
        public const string Airlock = "Airlock";
        public const string AdvancedAirlock = "AdvancedAirlock";

        public static readonly string[] Ids = { Airlock, AdvancedAirlock };

        public static string Name(string id)
        {
            return string.IsNullOrEmpty(id) ? "None" : id == Airlock ? "Airlock"
                : id == AdvancedAirlock ? "Advanced Airlock" : id;
        }

        // A new board of that id, or null for none.
        public static IIc10AirlockBoard Create(string id)
        {
            if (id == Airlock)
            {
                return new Ic10AirlockBoard(Ic10Devices.Enums);
            }
            return id == AdvancedAirlock ? new Ic10AdvancedAirlockBoard(Ic10Devices.Enums) : null;
        }

        public static bool Known(string id)
        {
            return string.IsNullOrEmpty(id) || System.Array.IndexOf(Ids, id) >= 0;
        }
    }

    [SerializationConfig(MemberSerialization.OptIn)]
    public class Ic10ConsoleBuilding : KMonoBehaviour, ISim200ms, OniFramework.IDataDeviceSource
    {
        private Operational operational;
        private KSelectable selectable;
        private KBatchedAnimController animController;
        private Ic10ConsoleInstaller installer;

        // The board in the slot, "" for none, and the one a duplicant has been asked to put in.
        [Serialize]
        private string boardId = string.Empty;

        [Serialize]
        private bool installPending;

        [Serialize]
        private string pendingId = string.Empty;

        // Store linked devices as KPrefabID.InstanceIDs in link order, with an explicit role for
        // each. Link order alone cannot identify the exterior door after a device is unlinked and
        // another is linked.
        [Serialize]
        private int[] linkedIds;

        [Serialize]
        private int[] linkedRoles;

        // The board's state and running task (Ic10AirlockBoard.Restore).
        [Serialize]
        private int boardState;

        [Serialize]
        private int taskStep;

        [Serialize]
        private double taskWait;

        [Serialize]
        private double taskCountdown;

        // The Advanced Airlock's running task's transit state and its two targets, kPa
        // (AdvAirlockControldSaveData.PressureInternal/PressureExternal).
        [Serialize]
        private int taskTransit;

        [Serialize]
        private double pressureInternal = Ic10AdvancedAirlockBoard.DefaultPressure;

        [Serialize]
        private double pressureExternal = Ic10AdvancedAirlockBoard.DefaultPressure;

        private IIc10AirlockBoard board;
        // The board's devices and their ids, in the board's link order.
        private readonly List<int> ids = new List<int>();
        private readonly List<IIc10Device> devices = new List<IIc10Device>();
        // The saved links are found on the first tick, once every building has spawned.
        private bool resolved = true;
        private Chore installChore;
        private string shownAnim;
        private bool shownPending;
        private System.Guid pendingGuid;

        private static StatusItem pendingStatus;

        public IIc10AirlockBoard Board
        {
            get
            {
                Resolve();
                return board;
            }
        }

        public string BoardId
        {
            get { return boardId; }
        }

        public bool InstallPending
        {
            get { return installPending; }
        }

        public string PendingId
        {
            get { return pendingId; }
        }

        // The screen is on: switched on, powered, not broken (Computer.ShowComputerScreen).
        public bool ScreenOn
        {
            get { return operational != null && operational.IsOperational; }
        }

        public IList<int> LinkedIds
        {
            get
            {
                Resolve();
                return ids.AsReadOnly();
            }
        }

        protected override void OnSpawn()
        {
            base.OnSpawn();
            operational = GetComponent<Operational>();
            selectable = GetComponent<KSelectable>();
            animController = GetComponent<KBatchedAnimController>();
            installer = GetComponent<Ic10ConsoleInstaller>();
            if (!Ic10ConsoleBoards.Known(boardId))
            {
                Mod5Log.Warn("console: unknown board '" + boardId + "' in the save; the slot is empty");
                boardId = string.Empty;
            }
            if (!string.IsNullOrEmpty(boardId))
            {
                board = Ic10ConsoleBoards.Create(boardId);
                ApplyTargets();
                resolved = false;
            }
            Ic10Links.Register(this);
            // Chores are not saved: an install asked for before the save is asked for again.
            if (installPending)
            {
                QueueInstall();
            }
            Show(force: true);
        }

        // A console demolished lets go of its devices as a board swap does (InstallNow): a door
        // left in Logic mode stays held shut, and one the board Locked for a task would stay
        // Locked and closed to duplicants. Not on quit or scene load: the save keeps the links.
        protected override void OnCleanUp()
        {
            CancelInstall();
            if (board != null && !Game.IsQuitting() && !isLoadingScene)
            {
                Resolve();
                for (int i = ids.Count - 1; i >= 0; i--)
                {
                    Unlink(ids[i]);
                }
            }
            Ic10Links.Unregister(this);
            base.OnCleanUp();
        }

        public void Sim200ms(float dt)
        {
            Resolve();
            bool on = ScreenOn;
            operational.SetActive(on);
            if (board != null)
            {
                DropGone();
                // A cycle runs on without power; at rest the board waits for the screen, so a
                // duplicant's press is not taken while the console is dark.
                if (on || board.Busy)
                {
                    board.Tick(dt);
                }
            }
            Show(force: false);
        }

        // The saved links back on their devices with no write to any of them, then the task
        // where it was (Ic10AirlockBoard.Relink). A device that is gone or no longer fits its
        // role is dropped, and the board then looks at its doors again, as Stationeers does
        // when a device leaves (OnDeviceListChanged -> InitializeAirlock).
        private void Resolve()
        {
            if (resolved)
            {
                return;
            }
            resolved = true;
            ids.Clear();
            devices.Clear();
            bool dropped = false;
            int count = linkedIds == null ? 0 : linkedIds.Length;
            for (int i = 0; i < count; i++)
            {
                IIc10Device device = Ic10Devices.Find(linkedIds[i]);
                Ic10AirlockRole role = linkedRoles != null && i < linkedRoles.Length ? (Ic10AirlockRole)linkedRoles[i] : Ic10AirlockRole.None;
                if (device != null && board.Relink(device, role))
                {
                    ids.Add(linkedIds[i]);
                    devices.Add(device);
                }
                else
                {
                    dropped = true;
                }
            }
            board.Restore(boardState, taskStep, taskWait, taskCountdown, taskTransit);
            if (dropped)
            {
                Mod5Log.Info("console: " + (count - ids.Count) + " saved link(s) gone on load");
                board.InitializeAirlock();
            }
        }

        // A linked building demolished: off the board without a write to what is left of it.
        private void DropGone()
        {
            for (int i = ids.Count - 1; i >= 0; i--)
            {
                if (Ic10Devices.Building(ids[i]) == null)
                {
                    board.Unlink(devices[i], touch: false);
                    ids.RemoveAt(i);
                    devices.RemoveAt(i);
                }
            }
        }

        // The buildings on the console's cable the board has a use for, by name, with the ones
        // already linked: Stationeers' screen lists the console's network devices
        // (AirlockControl) and tags each by role.
        public List<KPrefabID> Candidates()
        {
            List<KPrefabID> found = new List<KPrefabID>();
            Ic10DataGrid grid = Ic10DataGrid.Current;
            IIc10AirlockBoard b = Board;
            if (grid == null || b == null)
            {
                return found;
            }
            grid.Tick();
            Ic10Network here = grid.NetworkAt(Grid.PosToCell(transform.GetPosition()));
            if (here == null)
            {
                return found;
            }
            foreach (KPrefabID building in grid.BuildingsOn(here, gameObject))
            {
                IIc10Device device = Ic10Devices.Find(building.InstanceID);
                if (device != null && (ids.Contains(building.InstanceID) || b.RoleFor(device) != Ic10AirlockRole.None))
                {
                    found.Add(building);
                }
            }
            found.Sort((x, y) => string.Compare(
                UI.StripLinkFormatting(x.gameObject.GetProperName()),
                UI.StripLinkFormatting(y.gameObject.GetProperName()),
                System.StringComparison.CurrentCulture));
            return found;
        }

        // The role a building has on the board, or would have if linked now.
        public Ic10AirlockRole RoleOf(int instanceId)
        {
            IIc10AirlockBoard b = Board;
            IIc10Device device = b == null ? null : DeviceOf(instanceId);
            return device == null ? Ic10AirlockRole.None : b.RoleFor(device);
        }

        public bool IsLinked(int instanceId)
        {
            Resolve();
            return ids.Contains(instanceId);
        }

        // A click on a device in the list: linked if it was not, unlinked if it was
        // (Stationeers' device buttons on the board's screen).
        public Ic10AirlockRole Toggle(int instanceId)
        {
            if (IsLinked(instanceId))
            {
                Unlink(instanceId);
                return Ic10AirlockRole.None;
            }
            return Link(instanceId);
        }

        public Ic10AirlockRole Link(int instanceId)
        {
            IIc10AirlockBoard b = Board;
            IIc10Device device = Ic10Devices.Find(instanceId);
            if (b == null || device == null || ids.Contains(instanceId))
            {
                return Ic10AirlockRole.None;
            }
            Ic10AirlockRole role = b.Link(device);
            if (role != Ic10AirlockRole.None)
            {
                ids.Add(instanceId);
                devices.Add(device);
            }
            return role;
        }

        public void Unlink(int instanceId)
        {
            Resolve();
            int index = ids.IndexOf(instanceId);
            if (board == null || index < 0)
            {
                return;
            }
            IIc10Device device = devices[index];
            ids.RemoveAt(index);
            devices.RemoveAt(index);
            board.Unlink(device, touch: Ic10Devices.Building(instanceId) != null);
        }

        // The board's Cycle button (ButtonCycleAirlock), pressed on the side screen. Refused
        // while the screen is dark.
        public bool PressCycle()
        {
            IIc10AirlockBoard b = Board;
            if (b == null || !ScreenOn)
            {
                return false;
            }
            b.Cycle();
            return true;
        }

        private IIc10Device DeviceOf(int instanceId)
        {
            int index = ids.IndexOf(instanceId);
            return index >= 0 ? devices[index] : Ic10Devices.Find(instanceId);
        }

        // The board chosen from the list: a duplicant goes to put it in, or at once in instant
        // build mode, as vanilla's Toggleable.QueueToggle. Choosing the board already in the
        // slot calls off an install asked for.
        public void RequestBoard(string id)
        {
            id = id ?? string.Empty;
            if (!Ic10ConsoleBoards.Known(id))
            {
                return;
            }
            if (id == boardId)
            {
                installPending = false;
                pendingId = string.Empty;
                CancelInstall();
                Show(force: false);
                return;
            }
            if (DebugHandler.InstantBuildMode)
            {
                InstallNow(id);
                return;
            }
            installPending = true;
            pendingId = id;
            QueueInstall();
            Show(force: false);
        }

        // The duplicant's work done, or a setting from another mod.
        // The old board lets go of its devices first: a door left in Logic mode by a board that
        // is gone would stay shut (scope addendum 5, register B-).
        public void InstallNow(string id)
        {
            id = id ?? string.Empty;
            if (!Ic10ConsoleBoards.Known(id))
            {
                return;
            }
            CancelInstall();
            installPending = false;
            pendingId = string.Empty;
            if (board != null)
            {
                Resolve();
                for (int i = ids.Count - 1; i >= 0; i--)
                {
                    Unlink(ids[i]);
                }
            }
            boardId = id;
            board = Ic10ConsoleBoards.Create(id);
            ApplyTargets();
            ids.Clear();
            devices.Clear();
            linkedIds = null;
            linkedRoles = null;
            resolved = true;
            Show(force: false);
        }

        internal void InstallDone()
        {
            if (installPending)
            {
                InstallNow(pendingId);
            }
        }

        private void QueueInstall()
        {
            if (installChore != null || installer == null)
            {
                return;
            }
            installChore = new WorkChore<Ic10ConsoleInstaller>(Ic10ConsoleChores.Install ?? Db.Get().ChoreTypes.Toggle, installer,
                on_end: c => { if (installChore == c) installChore = null; },
                only_when_operational: false, is_preemptable: false, ignore_building_assignment: true);
        }

        private void CancelInstall()
        {
            if (installChore != null)
            {
                Chore c = installChore;
                installChore = null;
                c.Cancel("console install no longer wanted");
            }
        }

        // What the board's screen would say at the top: the Stationeers button text.
        public string StateText()
        {
            IIc10AirlockBoard b = Board;
            return b == null ? "No circuitboard" : b.StateText;
        }

        // The Advanced Airlock's per-side targets, kPa. Stationeers sets them on the board's
        // screen (ButtonPressureInternal/External); here another mod sets them
        // (Ic10ConsoleSettings "pressureinternal"/"pressureexternal"). They stay with the console
        // across a board change, and a board without them ignores them.
        public double PressureInternal
        {
            get { return pressureInternal; }
        }

        public double PressureExternal
        {
            get { return pressureExternal; }
        }

        public void SetTargets(double internalKPa, double externalKPa)
        {
            pressureInternal = internalKPa;
            pressureExternal = externalKPa;
            ApplyTargets();
        }

        private void ApplyTargets()
        {
            Ic10AdvancedAirlockBoard advanced = board as Ic10AdvancedAirlockBoard;
            if (advanced != null)
            {
                advanced.PressureInternal = pressureInternal;
                advanced.PressureExternal = pressureExternal;
            }
        }

        // Console.GetLogicValue(Setting) is the board's state (Console); 0 with none.
        public void DescribeDataDevice(OniFramework.DataDeviceMap map)
        {
            map.Read("Setting", () => board == null ? 0 : (double)board.StateValue);
        }

        private void Show(bool force)
        {
            // Stationeers' Computer is in error while its board is (Computer.IsOperable:
            // a missing board or Motherboard.IsError, which for the airlock is !IsOperable).
            bool error = board == null || !board.IsOperable;
            string anim = !operational.IsActive ? "off" : error ? "error" : "on";
            if (force || anim != shownAnim)
            {
                shownAnim = anim;
                if (animController != null)
                {
                    animController.Play(anim);
                }
            }
            if (force || installPending != shownPending)
            {
                shownPending = installPending;
                pendingGuid = selectable.ToggleStatusItem(PendingStatus(), pendingGuid, installPending, this);
            }
        }

        private static StatusItem PendingStatus()
        {
            if (pendingStatus == null)
            {
                pendingStatus = new StatusItem(
                    "Mod5Ic10ConsoleInstall",
                    "Circuitboard Install Pending",
                    "A duplicant will put the {Board} circuitboard in this console.",
                    "status_item_pending_switch_toggle",
                    StatusItem.IconType.Custom,
                    NotificationType.Neutral,
                    allow_multiples: false,
                    render_overlay: OverlayModes.None.ID);
                pendingStatus.resolveTooltipCallback = (text, data) =>
                {
                    Ic10ConsoleBuilding console = data as Ic10ConsoleBuilding;
                    return text.Replace("{Board}", console == null ? "new" : Ic10ConsoleBoards.Name(console.PendingId));
                };
            }
            return pendingStatus;
        }

        [OnSerializing]
        private void OnSerializing()
        {
            if (board == null)
            {
                linkedIds = null;
                linkedRoles = null;
                return;
            }
            Resolve();
            linkedIds = ids.ToArray();
            linkedRoles = new int[devices.Count];
            for (int i = 0; i < devices.Count; i++)
            {
                linkedRoles[i] = (int)board.RoleFor(devices[i]);
            }
            boardState = board.StateValue;
            taskTransit = board.TaskTransit;
            taskStep = board.TaskStep;
            taskWait = board.TaskWait;
            taskCountdown = board.TaskCountdown;
        }
    }

    // PUT THE BOARD IN: the errand a console raises. Vanilla's Toggleable work, in shape
    // (Toggleable): the inverted standard reach, three seconds, the remote-use
    // animation.
    public class Ic10ConsoleInstaller : Workable
    {
        public Ic10ConsoleInstaller()
        {
            SetOffsetTable(OffsetGroups.InvertedStandardTable);
        }

        protected override void OnPrefabInit()
        {
            faceTargetWhenWorking = true;
            base.OnPrefabInit();
            SetWorkTime(3f);
            workerStatusItem = Db.Get().DuplicantStatusItems.Toggling;
            overrideAnims = new KAnimFile[] { Assets.GetAnim("anim_use_remote_kanim") };
            synchronizeAnims = false;
        }

        protected override void OnCompleteWork(WorkerBase worker)
        {
            base.OnCompleteWork(worker);
            Ic10ConsoleBuilding console = GetComponent<Ic10ConsoleBuilding>();
            if (console != null)
            {
                console.InstallDone();
            }
        }
    }

    // The Install errand type, in the Toggle errand group so the priorities screen files it
    // beside Toggle (scope addendum 2). ChoreType's constructor adds itself to Db.ChoreTypes
    // (Resource) and to its groups (ChoreType). The interrupt priorities are
    // handed out once, inside ChoreTypes' constructor, so this one copies Toggle's by hand.
    // Handles GameEvents.DbInitialized. Previously used Db.Initialize postfix.
    public static class Ic10ConsoleChores
    {
        public const string InstallId = "Ic10Install";

        public static ChoreType Install { get; private set; }

        internal static void Hook()
        {
            OniFramework.GameEvents.DbInitialized += OnDbInitialized;
        }

        private static void OnDbInitialized()
        {
            Db __instance = Db.Get();
            ChoreType toggle = __instance.ChoreTypes.Toggle;
            if (toggle == null || __instance.ChoreTypes.TryGet(InstallId) != null)
            {
                return;
            }
            Install = new ChoreType(InstallId, __instance.ChoreTypes, new[] { "Toggle" }, string.Empty,
                "Install Circuitboard", "Installing circuitboard",
                "This duplicant is putting a circuitboard in a console.",
                new Tag[0], toggle.priority, toggle.explicitPriority);
            Install.interruptPriority = toggle.interruptPriority;
        }
    }

    // What another mod may set on a console it did not build (OniFramework.BuildingSettings):
    // "board" puts a board in at once, "link" links one device to it (the Mars lander's
    // cabin, scope ).
    internal static class Ic10ConsoleSettings
    {
        internal const string BoardKey = "board";
        internal const string LinkKey = "link";
        internal const string PressureInternalKey = "pressureinternal";
        internal const string PressureExternalKey = "pressureexternal";

        internal static void Install()
        {
            OniFramework.BuildingSettings.Register(Ic10ConsoleConfig.Id, BoardKey, (go, id) =>
            {
                Ic10ConsoleBuilding console = go.GetComponent<Ic10ConsoleBuilding>();
                if (console == null || !Ic10ConsoleBoards.Known(id))
                {
                    return false;
                }
                console.InstallNow(id);
                return true;
            });
            OniFramework.BuildingSettings.Register(Ic10ConsoleConfig.Id, PressureInternalKey, (go, value) =>
                SetTarget(go, value, true));
            OniFramework.BuildingSettings.Register(Ic10ConsoleConfig.Id, PressureExternalKey, (go, value) =>
                SetTarget(go, value, false));
            OniFramework.BuildingSettings.RegisterLink(Ic10ConsoleConfig.Id, LinkKey, (go, target) =>
            {
                Ic10ConsoleBuilding console = go.GetComponent<Ic10ConsoleBuilding>();
                KPrefabID id = target.GetComponent<KPrefabID>();
                return console != null && id != null && console.Link(id.InstanceID) != Ic10AirlockRole.None;
            });
        }

        // A target in kPa, invariant culture; refused when it is not a number or below 0.
        private static bool SetTarget(GameObject go, string value, bool inside)
        {
            Ic10ConsoleBuilding console = go.GetComponent<Ic10ConsoleBuilding>();
            double kPa;
            if (console == null || !double.TryParse(value, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out kPa) || double.IsNaN(kPa) || kPa < 0)
            {
                return false;
            }
            if (inside)
            {
                console.SetTargets(kPa, console.PressureExternal);
            }
            else
            {
                console.SetTargets(console.PressureInternal, kPa);
            }
            return true;
        }
    }

    internal static class Ic10ConsoleStrings
    {
        internal static void Install()
        {
            string prefix = "STRINGS.BUILDINGS.PREFABS." + Ic10ConsoleConfig.Id.ToUpperInvariant() + ".";
            Strings.Add(prefix + "NAME", "Console");
            Strings.Add(prefix + "DESC",
                "Runs a circuitboard that controls the buildings linked to it.");
            Strings.Add(prefix + "EFFECT",
                "Holds one circuitboard, chosen in its side screen and put in by a duplicant. The "
                + "Airlock circuitboard runs an airlock: it locks two doors, a vent and any warning "
                + "lights, reads a gas sensor, and pumps the chamber up or down before it opens the "
                + "door on the other side. The Advanced Airlock circuitboard takes two vents: one "
                + "drains the chamber into its own pipe and fills it back from there going in, the "
                + "other does the same toward the outside. Link the buildings on the console's data cable in its "
                + "side screen. Needs power.");
            ModUtil.AddBuildingToPlanScreen(new HashedString("Automation"), Ic10ConsoleConfig.Id,
                TUNING.BUILDINGS.PlanSubcategoryName.logicmanager.ToString());
        }
    }
}
