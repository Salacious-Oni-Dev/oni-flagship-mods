using System;
using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using Ic10;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Mod5AutomationIc10
{
    // Display console controls in ONI's details panel. The board row shows the installed board, the
    // board awaiting delivery and a Change control with every board plus None. State and pressure
    // rows show the board status, sensor mean and pressure bar. Cycle requests a cycle only while
    // the console is powered.
    //
    // List compatible devices on the console cable by role, red when linked and green when free.
    // Clicking a device toggles its link. Link in world opens the device-picking tool. Build the
    // frame and rows for each clone as Ic10UnitSideScreen does.
    public sealed class Ic10ConsoleSideScreen : SideScreenContent
    {
        private const float RowHeight = 26f;
        private const float WideButton = 64f;
        private const float RefreshSeconds = 0.25f;
        private const int BarCells = 20;

        private Ic10ConsoleBuilding target;
        private TextMeshProUGUI boardText;
        private TextMeshProUGUI status;
        private TextMeshProUGUI pressure;
        private TextMeshProUGUI cycleCaption;
        private Transform boardList;
        private Transform deviceRows;
        private TextMeshProUGUI devicesTitle;
        private readonly List<KeyValuePair<int, TextMeshProUGUI>> deviceText = new List<KeyValuePair<int, TextMeshProUGUI>>();
        private string shownRows;
        private float nextRefresh;

        public Ic10ConsoleBuilding Target
        {
            get { return target; }
        }

        // The text the screen shows, for the self-test.
        public string StatusLine
        {
            get { return status != null ? status.text : null; }
        }

        public string PressureLine
        {
            get { return pressure != null ? pressure.text : null; }
        }

        public string DeviceLine(int instanceId)
        {
            foreach (KeyValuePair<int, TextMeshProUGUI> row in deviceText)
            {
                if (row.Key == instanceId && row.Value != null)
                {
                    return row.Value.text;
                }
            }
            return null;
        }

        public override bool IsValidForTarget(GameObject go)
        {
            return go != null && go.GetComponent<Ic10ConsoleBuilding>() != null;
        }

        public override string GetTitle()
        {
            return "Console";
        }

        public override void SetTarget(GameObject go)
        {
            target = go != null ? go.GetComponent<Ic10ConsoleBuilding>() : null;
            shownRows = null;
            Refresh();
        }

        public override void ClearTarget()
        {
            target = null;
        }

        protected override void OnPrefabInit()
        {
            base.OnPrefabInit();
            BuildFrame();
        }

        private void Update()
        {
            if (target == null || Time.unscaledTime < nextRefresh)
            {
                return;
            }
            nextRefresh = Time.unscaledTime + RefreshSeconds;
            Refresh();
        }

        private void Refresh()
        {
            if (target == null || status == null)
            {
                return;
            }
            string slot = Ic10ConsoleBoards.Name(target.BoardId);
            boardText.text = "<b>Circuitboard:</b> " + slot
                + (target.InstallPending ? "  (to install: " + Ic10ConsoleBoards.Name(target.PendingId) + ")" : string.Empty);

            IIc10AirlockBoard board = target.Board;
            if (board == null)
            {
                status.text = "No circuitboard";
                status.color = Ic10Ui.HintColour;
                pressure.text = string.Empty;
                cycleCaption.text = "Cycle";
            }
            else
            {
                status.text = "<b>" + target.StateText() + "</b>" + (target.ScreenOn ? string.Empty : "  (no power: the screen is dark)");
                status.color = board.IsDisabled ? Ic10Ui.ErrorColour : Ic10Ui.TextColour;
                double ratio = Math.Max(0.0, Math.Min(1.0, board.Pressure / Ic10AirlockBoard.OneAtmosphere));
                int filled = (int)Math.Round(ratio * BarCells);
                pressure.text = board.Pressure.ToString("0.0") + " kPa  <mspace=0.6em>["
                    + new string('|', filled) + new string('.', BarCells - filled) + "]</mspace> " + Math.Round(ratio * 100) + "%";
                cycleCaption.text = board.Busy ? "Cancel (hurry)" : "Cycle";
            }
            RefreshDevices(board);
        }

        private void RefreshDevices(IIc10AirlockBoard board)
        {
            List<KPrefabID> candidates = board == null ? new List<KPrefabID>() : target.Candidates();
            // Linked devices off the cable still show, so they can be unlinked.
            List<int> shown = new List<int>();
            foreach (KPrefabID c in candidates)
            {
                shown.Add(c.InstanceID);
            }
            foreach (int id in target.LinkedIds)
            {
                if (!shown.Contains(id))
                {
                    shown.Add(id);
                }
            }
            string key = string.Join(",", shown.ConvertAll(i => i.ToString()).ToArray());
            if (key != shownRows)
            {
                shownRows = key;
                RebuildRows(shown);
            }
            devicesTitle.text = board == null ? string.Empty
                : shown.Count == 0 ? "<b>Devices:</b> none on this console's data cable" : "<b>Devices</b> (click to link or unlink)";
            foreach (KeyValuePair<int, TextMeshProUGUI> row in deviceText)
            {
                if (row.Value != null)
                {
                    row.Value.text = DeviceLabel(row.Key);
                }
            }
        }

        private string DeviceLabel(int id)
        {
            string name = STRINGS.UI.StripLinkFormatting(Ic10Devices.Name(id) ?? "(gone)");
            Ic10AirlockRole role = target.RoleOf(id);
            bool linked = target.IsLinked(id);
            StringBuilder text = new StringBuilder(name);
            if (role != Ic10AirlockRole.None)
            {
                text.Append(linked ? " <color=#B02A2A><b>" : " <color=#2E8B3A><b>");
                // A vent's side, as DeviceListChangeTask labels it (AdvancedAirlockControl).
                text.Append(role == Ic10AirlockRole.ExteriorVent ? "EXTERIOR" : role == Ic10AirlockRole.InteriorVent ? "INTERIOR"
                    : role.ToString().ToUpperInvariant());
                text.Append("</b></color>");
            }
            return text.ToString();
        }

        private void RebuildRows(List<int> shown)
        {
            deviceText.Clear();
            for (int i = deviceRows.childCount - 1; i >= 0; i--)
            {
                GameObject old = deviceRows.GetChild(i).gameObject;
                old.SetActive(false);
                old.transform.SetParent(null, false);
                Destroy(old);
            }
            foreach (int id in shown)
            {
                int device = id;
                GameObject row = Ic10Ui.Button(deviceRows, "Device" + id, string.Empty, 0f);
                row.GetComponent<LayoutElement>().minHeight = RowHeight;
                row.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.35f);
                TextMeshProUGUI caption = row.GetComponentInChildren<TextMeshProUGUI>();
                caption.alignment = TextAlignmentOptions.MidlineLeft;
                caption.margin = new Vector4(6f, 0f, 6f, 0f);
                caption.overflowMode = TextOverflowModes.Ellipsis;
                caption.color = Color.white;
                Ic10Ui.Wire(row.transform, () => OnToggle(device), "Link this building to the board, or unlink it");
                deviceText.Add(new KeyValuePair<int, TextMeshProUGUI>(id, caption));
            }
        }

        private void OnToggle(int id)
        {
            if (target != null)
            {
                target.Toggle(id);
                shownRows = null;
                Refresh();
            }
        }

        private void OnCycle()
        {
            if (target != null && !target.PressCycle())
            {
                KMonoBehaviour.PlaySound(GlobalAssets.GetSound("Negative"));
            }
            Refresh();
        }

        private void OnChange()
        {
            if (boardList != null)
            {
                boardList.gameObject.SetActive(!boardList.gameObject.activeSelf);
            }
        }

        private void OnPick(string id)
        {
            if (target != null)
            {
                target.RequestBoard(id);
            }
            boardList.gameObject.SetActive(false);
            shownRows = null;
            Refresh();
        }

        private void OnLinkInWorld()
        {
            if (target == null || target.Board == null)
            {
                return;
            }
            List<Ic10LinkSlot> slots = Ic10Links.For(target.gameObject);
            if (slots.Count > 0)
            {
                Ic10LinkTool.Begin(target.gameObject, slots[slots.Count - 1], () =>
                {
                    shownRows = null;
                    Refresh();
                });
            }
        }

        // Picks a board as a click on its list button does: for the self-test.
        public void PickBoard(string id)
        {
            OnPick(id);
        }

        // ---------------------------------------------------------------------------------
        // The frame, on each clone.
        // ---------------------------------------------------------------------------------

        private void BuildFrame()
        {
            RectTransform root = gameObject.GetComponent<RectTransform>();
            if (root == null)
            {
                root = gameObject.AddComponent<RectTransform>();
            }
            root.sizeDelta = new Vector2(320f, 0f);
            Ic10Ui.Column(gameObject, 0, 4f).padding = new RectOffset(10, 10, 8, 8);
            ContentSizeFitter fitter = gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            Transform boardRow = Ic10Ui.Row(transform, "BoardRow", RowHeight).transform;
            boardText = Ic10Ui.Text(boardRow, "Board", 15f, false);
            LayoutElement grow = boardText.gameObject.AddComponent<LayoutElement>();
            grow.flexibleWidth = 1f;
            grow.minWidth = 120f;
            boardText.overflowMode = TextOverflowModes.Ellipsis;
            Ic10Ui.Wire(Ic10Ui.Button(boardRow, "Change", "Change", WideButton).transform, OnChange,
                "Choose the circuitboard a duplicant puts in this console");

            GameObject list = new GameObject("Boards", typeof(RectTransform));
            list.transform.SetParent(transform, false);
            Ic10Ui.Column(list, 0, 2f);
            boardList = list.transform;
            List<string> choices = new List<string> { string.Empty };
            choices.AddRange(Ic10ConsoleBoards.Ids);
            foreach (string id in choices)
            {
                string board = id;
                GameObject item = Ic10Ui.Button(boardList, "Board" + board, Ic10ConsoleBoards.Name(board), 0f);
                item.GetComponent<LayoutElement>().minHeight = 24f;
                Ic10Ui.Wire(item.transform, () => OnPick(board),
                    string.IsNullOrEmpty(board) ? "Take the circuitboard out" : "Put the " + Ic10ConsoleBoards.Name(board) + " circuitboard in");
            }
            list.SetActive(false);

            status = Ic10Ui.Text(transform, "Status", 16f, true);
            status.gameObject.AddComponent<LayoutElement>().minHeight = RowHeight;
            pressure = Ic10Ui.Text(transform, "Pressure", 15f, false);
            pressure.gameObject.AddComponent<LayoutElement>().minHeight = RowHeight;

            GameObject cycle = Ic10Ui.Button(transform, "Cycle", "Cycle", 0f);
            cycle.GetComponent<LayoutElement>().minHeight = RowHeight + 4f;
            cycleCaption = cycle.GetComponentInChildren<TextMeshProUGUI>();
            Ic10Ui.Wire(cycle.transform, OnCycle,
                "Cycle the airlock to its other side; while it is cycling, open the door now (Stationeers' CANCEL)");

            devicesTitle = Ic10Ui.Text(transform, "DevicesTitle", 15f, false);
            devicesTitle.gameObject.AddComponent<LayoutElement>().minHeight = RowHeight;
            GameObject rowsGo = new GameObject("Devices", typeof(RectTransform));
            rowsGo.transform.SetParent(transform, false);
            Ic10Ui.Column(rowsGo, 0, 2f);
            deviceRows = rowsGo.transform;

            GameObject link = Ic10Ui.Button(transform, "LinkInWorld", "Link in world", 0f);
            link.GetComponent<LayoutElement>().minHeight = RowHeight;
            Ic10Ui.Wire(link.transform, OnLinkInWorld, "Click a building on the console's data cable to link it");
        }

        // ---------------------------------------------------------------------------------
        // Registration, as Ic10UnitSideScreen.
        // ---------------------------------------------------------------------------------

        // Registered through OniFramework.SideScreens, which
        // makes the inactive DontDestroyOnLoad prefab and adds it to each DetailsScreen's list;
        // was a DetailsScreen.OnPrefabInit postfix here and in the other two side screens.
        public static bool Registered => OniFramework.SideScreens.IsRegistered<Ic10ConsoleSideScreen>();

        internal static void Hook()
        {
            OniFramework.SideScreens.Register<Ic10ConsoleSideScreen>("Ic10ConsoleSideScreen");
        }
    }
}
