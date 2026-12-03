using System;
using System.Collections.Generic;
using System.Globalization;
using Klei.AI;
using OniFramework;
using UnityEngine;

namespace Mod3DynamicPlanet
{
	/// <summary>
	/// MARS TUTORIALS: the tutorial rows of <see cref="MarsNotices"/>' registry
	/// (<see cref="MarsNoticeKind.Tutorial"/>), T-02..T-18. T-00 is the welcome (<see cref="MarsIntro"/>).
	/// Vanilla's Basic Controls and Priorities remain beside the Mars set, so no duplicate tutorial is needed.
	/// <list type="bullet">
	/// <item>Delivery ( 4.5): each tutorial is one vanilla <see cref="GenericMessage"/> queued on the Messenger, so it is
	/// an entry in the message list. No pause, no auto-open: the body opens in vanilla's message dialog only on the player's
	/// click (NotificationScreen.ShowMessage, NotificationScreen), which also removes it from the Messenger. A
	/// GenericMessage is a vanilla type, so a save loaded without Mod 3 keeps an unread one as plain text, and MarsPrompts
	/// passes it (it suppresses only <see cref="TutorialMessage"/>).</item>
	/// <item>Read = no longer in the Messenger. Matched by title, so it holds across a save and load.</item>
	/// <item>One at a time: no tutorial is shown while the last one shown is unread and less than one cycle old.
	/// When several are due, the lowest number goes first; the others stay due.</item>
	/// <item>Once per save: each shown id is a serialized tag on the Mars asteroid's KPrefabID
	/// (<c>Mod3Tut.&lt;id&gt;.&lt;game second&gt;</c>; serializedTags, KPrefabID). A save loaded without Mod 3
	/// keeps the tags as names nothing reads, so no new type goes into the save.</item>
	/// </list>
	/// Trigger notes, against section 3: T-03's "first duplicant reaches the suit room" is read as a Duplicant
	/// wearing a suit. T-13 uses only the sanitizer's ethanol, not germ exposure. T-18 waits on W-LAUNCH-1, which is not
	/// built (its ladder state is Mod 6's), so it fires on that row's own start condition: the first lander part dug out
	/// (<see cref="MarsPrompts.DugOutTag"/>). T-17's body is corrected: a bionic refills its tank from oxygen canisters or
	/// the air (BionicOxygenTankMonitor), so it is not independent of the cabin's air.
	/// </summary>
	internal static class MarsTutorials
	{
		private const string Log = "[Mod3DynamicPlanet] MarsTutorials: ";

		private const string TagPrefix = "Mod3Tut.";

		/// <summary>How often the building scan for a Mod 1 phase valve runs (T-14), game seconds.</summary>
		private const float ValveScanSeconds = 10f;

		/// <summary>Mod 1's phase valve prefab ids (mod1-thermo-fluid/PhaseChangeValves). Mod 3 references no assembly.</summary>
		private static readonly HashSet<string> PhaseValves = new HashSet<string> { "CondensationValve", "PurgeValve" };

		/// <summary>The facts only the tutorials read, filled once per pass while a tutorial is still unseen.</summary>
		internal sealed class Facts
		{
			internal float CycleTime;
			internal bool SunsetSeen;
			internal bool Night;
			internal float AmbientK = float.MaxValue;
			internal SuitLocker Dock;
			internal bool SuitWorn;
			internal bool DockSelected;
			internal bool ResearchQueued;
			internal bool SplitterTechDone;
			internal float MaxStress;
			internal HandSanitizer Sanitizer;
			internal bool SanitizerLow;
			internal float LiquidCo2Kg;
			internal bool PhaseValveBuilt;
			internal bool Irradiated;
			internal bool StarmapOpen;
			internal MinionIdentity Bionic;
			internal bool DugOut;
			internal int HabTiles;
			internal GameObject HabTile;
			internal GameObject HabDoor;
			internal GameObject HabLock;
			internal bool HabAir;
		}

		private static readonly Facts facts = new Facts();
		private static readonly List<MarsNotice> tutorials = new List<MarsNotice>();
		private static readonly Dictionary<string, float> seen = new Dictionary<string, float>();
		private static Game game;
		private static string lastId;
		private static float lastAt;
		private static int sunUp = -1;
		private static float sinceValveScan = ValveScanSeconds;
		private static float sinceHabScan = HabScanSeconds;

		/// <summary>How often the Mars surface is scanned for the player's hab, game seconds.</summary>
		private const float HabScanSeconds = 5f;

		/// <summary>Tiles standing on Mars before the second hab card: enough to show a wall has been started.</summary>

		/// <summary>Two doors in one row this many cells apart or fewer are an airlock (the card asks for two cells between).</summary>
		private const int HabLockSpan = 6;

		/// <summary>Oxygen in the cell behind a lock door that reads as a filled hab, kg. Mars' own air holds none.</summary>
		private const float HabAirKg = 0.3f;

		/// <summary>The doors a hab's airlock is made of (PressureDoorConfig, ManualPressureDoorConfig), both 1x2.</summary>
		private static readonly HashSet<string> HabDoors = new HashSet<string> { "PressureDoor", "ManualPressureDoor" };

		/// <summary>
		/// The hab walk-through: each card is raised by what stands on Mars,
		/// so these are shown as soon as they are due, without the one-cycle wait an unread tutorial puts on the others.
		/// </summary>
		private static readonly HashSet<string> Steps = new HashSet<string> { "T-20", "T-21", "T-22", "T-23", "T-24", "T-25", "T-26", "T-27", "T-28", "T-29", "T-30", "T-31" };
		private static readonly List<GameObject> doors = new List<GameObject>();

		/// <summary>Set by <see cref="MarsPrompts.WatchDigOut"/>: a lander part has been dug out (now, or in an development).</summary>
		internal static bool AnyDugOut;

		internal static int Count => tutorials.Count;

		/// <summary>The widest an opened message card's text may be, canvas units (the notification column is 278 wide).</summary>
		private const float CardWidth = 460f;

		/// <summary>
		/// Wraps the text of an opened message card. The card sizes itself to its text's preferred width (MessageDialogFrame and StandardMessageDialog
		/// carry ContentSizeFitters and layout groups, with no width set anywhere), so a body with no line break is laid
		/// out as one line: T-20 measured 3086 units wide on a 1920 screen. StandardMessageDialog.
		/// SetMessage (StandardMessageDialog) is the one place every such card's text is set.
		/// </summary>
		internal static void Patch(HarmonyLib.Harmony harmony)
		{
			PatchTable.Declare(harmony.Id, typeof(StandardMessageDialog), "SetMessage", null,
				PatchKind.Postfix, typeof(MarsTutorials), nameof(WrapPostfix));
			PatchTable.Declare(harmony.Id, typeof(Constructable), "OnSpawn", null,
				PatchKind.Postfix, typeof(MarsTutorials), nameof(TilePlannedPostfix));
		}

		/// <summary>The last Tile blueprint placed outside a rocket; Unity-null once it is built or cancelled.</summary>
		private static GameObject tilePlanned;

		/// <summary>The hab is started: a Tile is planned or built on the surface, or a door stands there.</summary>
		private static bool HabStarted => tilePlanned != null || facts.HabTiles >= 1 || facts.HabDoor != null;

		/// <summary>Constructable.OnSpawn (Constructable) runs once for every blueprint, placed or loaded.</summary>
		internal static void TilePlannedPostfix(Constructable __instance)
		{
			if (__instance == null || __instance.PrefabID().Name != TileConfig.ID + "UnderConstruction")
			{
				return;
			}
			WorldContainer world = __instance.GetMyWorld();
			if (world != null && !world.IsModuleInterior)
			{
				tilePlanned = __instance.gameObject;
			}
		}

		internal static void WrapPostfix(StandardMessageDialog __instance)
		{
			LocText text = __instance != null ? __instance.GetComponentInChildren<LocText>(true) : null;
			if (text == null)
			{
				return;
			}
			float oneLine = text.GetPreferredValues(text.text, float.PositiveInfinity, float.PositiveInfinity).x;
			if (oneLine <= CardWidth)
			{
				return;
			}
			text.textWrappingMode = TMPro.TextWrappingModes.Normal;
			UnityEngine.UI.LayoutElement width = text.gameObject.AddOrGet<UnityEngine.UI.LayoutElement>();
			width.preferredWidth = CardWidth;
			Debug.Log(Log + "CARD wrapped at " + CardWidth.ToString("F0") + " (one line " + oneLine.ToString("F0") + ")");
		}

		internal static void Register()
		{
			Add("T-02", Text.MOD3.NOTICES.T_02.NAME, Text.MOD3.NOTICES.T_02.BODY, s => facts.CycleTime >= 0.2f);
			Add("T-03", Text.MOD3.NOTICES.T_03.NAME, Text.MOD3.NOTICES.T_03.BODY, s => facts.SuitWorn || facts.DockSelected,
				s => facts.Dock != null ? facts.Dock.gameObject : null);
			Add("T-04", Text.MOD3.NOTICES.T_04.NAME, Text.MOD3.NOTICES.T_04.BODY, s => seen.ContainsKey("T-03") || facts.CycleTime >= 1f);
			// The guided hab build: T-20 starts it, MarsHabGuide picks the
			// site and shows each step's ghosts; a card is due once its step is reached and the card before it was shown.
			Add("T-20", Text.MOD3.NOTICES.T_20.NAME, Text.MOD3.NOTICES.T_20.BODY, s => facts.SuitWorn || facts.CycleTime >= 0.5f || HabStarted,
				s => MarsHabGuide.Focus);
			HabCard("T-21", "T-20", 2, Text.MOD3.NOTICES.T_21.NAME, Text.MOD3.NOTICES.T_21.BODY);
			HabCard("T-22", "T-21", 3, Text.MOD3.NOTICES.T_22.NAME, Text.MOD3.NOTICES.T_22.BODY);
			HabCard("T-23", "T-22", 4, Text.MOD3.NOTICES.T_23.NAME, Text.MOD3.NOTICES.T_23.BODY);
			HabCard("T-24", "T-23", 5, Text.MOD3.NOTICES.T_24.NAME, Text.MOD3.NOTICES.T_24.BODY);
			HabCard("T-25", "T-24", 6, Text.MOD3.NOTICES.T_25.NAME, Text.MOD3.NOTICES.T_25.BODY);
			HabCard("T-26", "T-25", 7, Text.MOD3.NOTICES.T_26.NAME, Text.MOD3.NOTICES.T_26.BODY);
			HabCard("T-27", "T-26", MarsHabGuide.PowerStep, Text.MOD3.NOTICES.T_27.NAME, Text.MOD3.NOTICES.T_27.BODY);
			// The hab's power: panels, Battery and Wire.
			HabCard("T-28", "T-27", MarsHabGuide.PowerStep, Text.MOD3.NOTICES.T_28.NAME, Text.MOD3.NOTICES.T_28.BODY);
			HabCard("T-29", "T-28", MarsHabGuide.LivingStep, Text.MOD3.NOTICES.T_29.NAME, Text.MOD3.NOTICES.T_29.BODY);
			// Moving in: Cots, Suit Docks,
			// a Checkpoint, the docks' Gas Pump and a second Battery, then each Duplicant given a hab Cot.
			HabCard("T-30", "T-29", MarsHabGuide.LivingStep, Text.MOD3.NOTICES.T_30.NAME, Text.MOD3.NOTICES.T_30.BODY);
			HabCard("T-31", "T-30", MarsHabGuide.LastStep + 1, Text.MOD3.NOTICES.T_31.NAME, Text.MOD3.NOTICES.T_31.BODY);
			Add("T-05", Text.MOD3.NOTICES.T_05.NAME, Text.MOD3.NOTICES.T_05.BODY,
				s => s.IceFound || (s.Cycle >= 3 && !s.IceFound) || s.WaterCycles < 5f);
			Add("T-06", Text.MOD3.NOTICES.T_06.NAME, Text.MOD3.NOTICES.T_06.BODY, s => s.OxygenCycles < 8f || facts.SplitterTechDone);
			Add("T-07", Text.MOD3.NOTICES.T_07.NAME, Text.MOD3.NOTICES.T_07.BODY, s => facts.CycleTime >= 1f && !facts.ResearchQueued);
			Add("T-08", Text.MOD3.NOTICES.T_08.NAME, Text.MOD3.NOTICES.T_08.BODY, s => facts.SunsetSeen);
			Add("T-09", Text.MOD3.NOTICES.T_09.NAME, Text.MOD3.NOTICES.T_09.BODY, s => facts.Night && facts.AmbientK < 230f);
			Add("T-10", Text.MOD3.NOTICES.T_10.NAME, Text.MOD3.NOTICES.T_10.BODY, s => s.BatteryFraction < 0.6f || facts.Night,
				s => s.CabinBattery);
			Add("T-11", Text.MOD3.NOTICES.T_11.NAME, Text.MOD3.NOTICES.T_11.BODY, s => s.FoodCycles < 8f);
			Add("T-12", Text.MOD3.NOTICES.T_12.NAME, Text.MOD3.NOTICES.T_12.BODY, s => facts.MaxStress > 40f);
			Add("T-13", Text.MOD3.NOTICES.T_13.NAME, Text.MOD3.NOTICES.T_13.BODY, s => facts.SanitizerLow,
				s => facts.Sanitizer != null ? facts.Sanitizer.gameObject : null);
			Add("T-14", Text.MOD3.NOTICES.T_14.NAME, Text.MOD3.NOTICES.T_14.BODY, s => facts.LiquidCo2Kg > 0f || facts.PhaseValveBuilt);
			Add("T-15", Text.MOD3.NOTICES.T_15.NAME, Text.MOD3.NOTICES.T_15.BODY, s => facts.Irradiated);
			Add("T-16", Text.MOD3.NOTICES.T_16.NAME, Text.MOD3.NOTICES.T_16.BODY, s => facts.StarmapOpen || facts.LiquidCo2Kg > 0f);
			Add("T-17", Text.MOD3.NOTICES.T_17.NAME, Text.MOD3.NOTICES.T_17.BODY, s => facts.Bionic != null,
				s => facts.Bionic != null ? facts.Bionic.gameObject : null);
			Add("T-18", Text.MOD3.NOTICES.T_18.NAME, Text.MOD3.NOTICES.T_18.BODY, s => facts.DugOut);
		}

		private static void HabCard(string id, string after, int step, LocString title, LocString body)
		{
			Add(id, title, body, s => seen.ContainsKey(after) && MarsHabGuide.Step >= step, s => MarsHabGuide.Focus);
		}

		private static void Add(string id, LocString title, LocString body, Func<MarsState, bool> due, Func<MarsState, GameObject> focus = null)
		{
			var row = new MarsNotice
			{
				Id = id,
				Kind = MarsNoticeKind.Tutorial,
				Severity = NotificationType.Messages,
				Title = title,
				Body = body,
				Raise = due,
				Clear = s => false,
				Focus = focus,
				OncePerSave = true,
			};
			tutorials.Add(row);
			MarsNotices.Register(row);
		}

		/// <summary>From <see cref="MarsNotices"/>' pass, after the warnings, with the same state.</summary>
		internal static void Pass(MarsState s, WorldContainer mars, float seconds)
		{
			if (mars == null || Messenger.Instance == null || GameClock.Instance == null)
			{
				return;
			}
			KPrefabID marsId = mars.GetComponent<KPrefabID>();
			if (marsId == null)
			{
				return;
			}
			if (Game.Instance != game)
			{
				game = Game.Instance;
				Load(marsId);
			}
			if (seen.Count >= tutorials.Count)
			{
				return;
			}
			float now = GameClock.Instance.GetTime();
			Read(s, mars, seconds);
			bool waiting = lastId != null && Unread(lastId) && now - lastAt < Constants.SECONDS_PER_CYCLE;
			foreach (MarsNotice row in tutorials)
			{
				if (seen.ContainsKey(row.Id) || (waiting && !Steps.Contains(row.Id)) || !row.Raise(s))
				{
					continue;
				}
				Show(row, s, marsId, now);
				return;
			}
		}

		/// <summary>The seen ids and the last one shown, from the Mars asteroid's saved tags.</summary>
		private static void Load(KPrefabID marsId)
		{
			seen.Clear();
			lastId = null;
			lastAt = float.MinValue;
			sunUp = -1;
			sinceValveScan = ValveScanSeconds;
			facts.Dock = null;
			facts.PhaseValveBuilt = false;
			// A part dug out in an development: its saved tag is back, but the live flag below may be the old game's.
			AnyDugOut = false;
			foreach (BuildingComplete building in Components.BuildingCompletes.Items)
			{
				if (building != null && building.HasTag(MarsPrompts.DugOutTag))
				{
					AnyDugOut = true;
					break;
				}
			}
			foreach (Tag tag in marsId.Tags)
			{
				string name = tag.Name;
				if (name == null || !name.StartsWith(TagPrefix, StringComparison.Ordinal))
				{
					continue;
				}
				int dot = name.LastIndexOf('.');
				float at;
				if (dot <= TagPrefix.Length || !float.TryParse(name.Substring(dot + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out at))
				{
					continue;
				}
				string id = name.Substring(TagPrefix.Length, dot - TagPrefix.Length);
				seen[id] = at;
				if (at >= lastAt)
				{
					lastAt = at;
					lastId = id;
				}
			}
			Debug.Log(Log + "loaded, " + seen.Count + " of " + tutorials.Count + " seen" + (lastId != null ? ", last " + lastId : ""));
		}

		private static bool Unread(string id)
		{
			string title = null;
			foreach (MarsNotice row in tutorials)
			{
				if (row.Id == id)
				{
					title = row.Title;
					break;
				}
			}
			if (title == null)
			{
				return false;
			}
			foreach (Message m in Messenger.Instance.Messages)
			{
				if (m is GenericMessage && m.GetTitle() == title)
				{
					return true;
				}
			}
			return false;
		}

		private static void Show(MarsNotice row, MarsState s, KPrefabID marsId, float now)
		{
			GameObject focus = row.Focus != null ? row.Focus(s) : null;
			KMonoBehaviour click = focus != null ? focus.GetComponent<KMonoBehaviour>() : null;
			Messenger.Instance.QueueMessage(new GenericMessage(row.Title, row.Body, Text.MOD3.NOTICES.TUTORIAL_TOOLTIP, click));
			int at = Mathf.FloorToInt(now);
			marsId.AddTag(new Tag(TagPrefix + row.Id + "." + at.ToString(CultureInfo.InvariantCulture)), serialize: true);
			seen[row.Id] = at;
			lastId = row.Id;
			lastAt = at;
			Debug.Log(Log + "SHOW " + row.Id + " \"" + row.Title + "\" at cycle " + facts.CycleTime.ToString("F2")
				+ (click != null ? ", focus " + click.name : "") + ", " + seen.Count + " of " + tutorials.Count + " seen");
		}

		private static void Read(MarsState s, WorldContainer mars, float seconds)
		{
			facts.CycleTime = GameClock.Instance.GetTimeInCycles();
			int up = s.HasSun ? (s.Sun.ElevationDegrees > 0f ? 1 : 0) : -1;
			facts.SunsetSeen = sunUp == 1 && up == 0;
			if (up >= 0)
			{
				sunUp = up;
			}
			facts.Night = up == 0;
			WorldEnvironment env;
			facts.AmbientK = PlanetaryEnvironment.TryGet(mars, out env) ? env.SinkKelvin : float.MaxValue;

			if ((facts.Dock == null || facts.Dock.gameObject == null) && s.Interior != null && !seen.ContainsKey("T-03"))
			{
				facts.Dock = null;
				foreach (BuildingComplete building in Components.BuildingCompletes.GetWorldItems(s.Interior.id))
				{
					SuitLocker dock = building != null ? building.GetComponent<SuitLocker>() : null;
					if (dock != null)
					{
						facts.Dock = dock;
						break;
					}
				}
			}
			KSelectable selected = SelectTool.Instance != null ? SelectTool.Instance.selected : null;
			facts.DockSelected = selected != null && selected.GetComponent<SuitLocker>() != null;

			Research research = Research.Instance;
			facts.ResearchQueued = research != null && research.GetActiveResearch() != null;
			Tech splitter = Db.Get().Techs.TryGet(LanderGating.SplitterTech);
			facts.SplitterTechDone = research != null && splitter != null && research.Get(splitter) != null && research.Get(splitter).IsComplete();

			facts.SuitWorn = false;
			facts.MaxStress = 0f;
			facts.Irradiated = false;
			facts.Bionic = null;
			bool radiation = DlcManager.FeatureRadiationEnabled();
			foreach (MinionIdentity minion in Components.LiveMinionIdentities.Items)
			{
				if (minion == null)
				{
					continue;
				}
				Equipment equipment = minion.GetEquipment();
				if (equipment != null && equipment.IsSlotOccupied(Db.Get().AssignableSlots.Suit))
				{
					facts.SuitWorn = true;
				}
				AmountInstance stress = Db.Get().Amounts.Stress.Lookup(minion.gameObject);
				if (stress != null && stress.value > facts.MaxStress)
				{
					facts.MaxStress = stress.value;
				}
				if (radiation)
				{
					AmountInstance dose = Db.Get().Amounts.RadiationBalance.Lookup(minion.gameObject);
					if (dose != null && dose.value > 0f)
					{
						facts.Irradiated = true;
					}
				}
				if (facts.Bionic == null && minion.model == GameTags.Minions.Models.Bionic)
				{
					facts.Bionic = minion;
				}
			}

			facts.Sanitizer = null;
			facts.SanitizerLow = false;
			foreach (HandSanitizer sanitizer in Components.HandSanitizers.Items)
			{
				Storage storage = sanitizer != null ? sanitizer.GetComponent<Storage>() : null;
				if (storage == null)
				{
					continue;
				}
				facts.Sanitizer = sanitizer;
				if (storage.GetMassAvailable(sanitizer.consumedElement) < 5f)
				{
					facts.SanitizerLow = true;
					break;
				}
			}

			Tag lco2 = SimHashes.LiquidCarbonDioxide.CreateTag();
			facts.LiquidCo2Kg = mars.worldInventory != null ? mars.worldInventory.GetAmount(lco2, true) : 0f;
			sinceValveScan += seconds;
			if (!facts.PhaseValveBuilt && !seen.ContainsKey("T-14") && sinceValveScan >= ValveScanSeconds)
			{
				sinceValveScan = 0f;
				foreach (BuildingComplete building in Components.BuildingCompletes.Items)
				{
					if (building != null && PhaseValves.Contains(building.PrefabID().Name))
					{
						facts.PhaseValveBuilt = true;
						break;
					}
				}
			}

			facts.StarmapOpen = ClusterMapScreen.Instance != null && ClusterMapScreen.Instance.gameObject.activeInHierarchy;
			facts.DugOut = AnyDugOut;

			MarsHabGuide.Tick(mars, seconds, seen.ContainsKey("T-20"), seen.ContainsKey("T-31"));
			// Include habitat splitters and RTG power in the early progression.
			// Tick also starts/orders construction at LivingStep; this completion signal still gates step.
			MarsStageGuide.Tick(seconds, seen.ContainsKey("T-31") || MarsHabGuide.Step > MarsHabGuide.LastStep);
			sinceHabScan += seconds;
			if (!seen.ContainsKey("T-20") && sinceHabScan >= HabScanSeconds)
			{
				sinceHabScan = 0f;
				ReadHab(mars);
			}
		}

		/// <summary>
		/// What the player has built on the Mars surface: Tiles, the first door, two doors in one row (the airlock), and
		/// oxygen in the cell behind either of them. The lander's template stamps no Tile and no Pressure Door on Mars
		/// (templates/bases/marsLander.yaml), so every one found here is the player's.
		/// </summary>
		private static void ReadHab(WorldContainer mars)
		{
			facts.HabTiles = 0;
			facts.HabTile = null;
			facts.HabDoor = null;
			facts.HabLock = null;
			facts.HabAir = false;
			doors.Clear();
			foreach (BuildingComplete building in Components.BuildingCompletes.GetWorldItems(mars.id))
			{
				if (building == null)
				{
					continue;
				}
				string id = building.PrefabID().Name;
				if (id == TileConfig.ID)
				{
					facts.HabTiles++;
					facts.HabTile = building.gameObject;
				}
				else if (HabDoors.Contains(id))
				{
					doors.Add(building.gameObject);
				}
			}
			if (doors.Count == 0)
			{
				return;
			}
			facts.HabDoor = doors[0];
			for (int i = 0; i < doors.Count && facts.HabLock == null; i++)
			{
				Vector2I a = Grid.PosToXY(doors[i].transform.GetPosition());
				for (int j = i + 1; j < doors.Count; j++)
				{
					Vector2I b = Grid.PosToXY(doors[j].transform.GetPosition());
					int span = Mathf.Abs(a.x - b.x);
					if (a.y != b.y || span < 2 || span > HabLockSpan)
					{
						continue;
					}
					facts.HabLock = doors[j];
					int left = Mathf.Min(a.x, b.x) - 1;
					int right = Mathf.Max(a.x, b.x) + 1;
					facts.HabAir = MarsNotices.CellOxygenKg(Grid.XYToCell(left, a.y)) >= HabAirKg
						|| MarsNotices.CellOxygenKg(Grid.XYToCell(right, a.y)) >= HabAirKg;
					break;
				}
			}
		}
	}
}
