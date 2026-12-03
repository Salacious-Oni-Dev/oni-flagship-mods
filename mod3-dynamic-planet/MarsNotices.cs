using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Klei.AI;
using OniFramework;
using UnityEngine;

namespace Mod3DynamicPlanet
{
	/// <summary>Whether a row is a warning (raised and cleared by state) or a tutorial.</summary>
	internal enum MarsNoticeKind
	{
		Warning,
		Tutorial,
	}

	/// <summary>
	/// One row of the Mars notice set. A row raises when
	/// <see cref="Raise"/> holds and it is not raised, and clears when <see cref="Clear"/> holds and it is: the band
	/// between the two is the row's hysteresis, so it never re-raises inside it.
	/// </summary>
	internal sealed class MarsNotice
	{
		internal string Id;
		internal MarsNoticeKind Kind;
		internal NotificationType Severity;
		internal LocString Title;
		/// <summary>The tooltip, with <c>{field}</c> slots that <see cref="Fields"/> fills.</summary>
		internal LocString Body;
		internal Func<MarsState, bool> Raise;
		internal Func<MarsState, bool> Clear;
		/// <summary>Fills the body's slots from the latest state; null for a body without slots.</summary>
		internal Action<MarsState, Dictionary<string, string>> Fields;
		/// <summary>The building the notice is raised on (its name in the list, its click focus); null = the cabin battery.</summary>
		internal Func<MarsState, GameObject> Focus;
		/// <summary>Tutorial rows only: shown once per save, and the row that follows it (a later step).</summary>
		internal bool OncePerSave;
		internal string Then;
		/// <summary>A row with two severities : while raised, it is shown at
		/// <see cref="WorseSeverity"/> from when <see cref="Worse"/> holds until <see cref="Better"/> does. Null = one severity.</summary>
		internal Func<MarsState, bool> Worse;
		internal Func<MarsState, bool> Better;
		internal NotificationType WorseSeverity;
	}

	/// <summary>
	/// What every row reads, built once per pass so each value is read once, not once per row.
	/// <see cref="Valid"/> is false until the lander's cabin is found; no row is evaluated then.
	/// </summary>
	internal sealed class MarsState
	{
		internal bool Valid;
		internal WorldContainer Interior;
		internal GameObject CabinBattery;
		/// <summary>Mod 6's nose deck battery, or null without one (the chip's d4 is then the cabin battery again).</summary>
		internal GameObject NoseBattery;
		/// <summary>The chip's own sum: (cabin + nose) charge over (cabin + nose) capacity, 0..1.</summary>
		internal float BatteryFraction;
		internal float BatteryJoules;
		/// <summary>Smoothed net draw on the two batteries, W; positive while they discharge.</summary>
		internal float DrawWatts;
		internal bool Discharging;
		/// <summary>The chip's stage 1 / stage 2 shed is in force: the charge is under that stage's threshold and at
		/// least one of its parts is switched off by its enable button (the program's <c>sd id On 0</c>).</summary>
		internal bool Shed1;
		internal bool Shed2;
		internal bool HasSun;
		internal SunState Sun;
		/// <summary>Game seconds to the next sunrise, or -1 when today has none.</summary>
		internal float SecondsToSunrise;
		/// <summary>The cabin: every open cell of the lander's interior world reachable from the crew's arrival cell
		/// (doors and hatches open between them count). Mean gas pressure over those cells, Pa.</summary>
		internal float CabinPa;
		internal int CabinCells;
		internal float CabinKg;
		internal float CabinVanillaKg;
		/// <summary>Mod3: the cabin's gas other than CO2, kg; the oxygen unsuited Duplicants standing in the cabin
		/// breathe, kg/s (their AirConsumptionRate); and the cabin's loss of that gas beyond the breathing, kg/s, over the
		/// last <see cref="MarsNotices"/> leak window (0 until one has closed). CO2 is left out because the scrubber takes
		/// it from the gas, which is no leak.</summary>
		internal float CabinNonCo2Kg;
		internal float CabinBreathKgPerSecond;
		internal float CabinLeakKgPerSecond;
		/// <summary>Helium's share of the cabin's gas mass, 0..1.</summary>
		internal float HeliumShare;
		/// <summary>Cabin air sent out through the hull door this cycle (<see cref="ExteriorDoorAir.KgOut"/> since the
		/// cycle began), kg.</summary>
		internal float DoorKgOutThisCycle;
		/// <summary>CO2's share of the gas at the chip's sensor cell (<see cref="LanderScrubber.Sensor"/>), 0..1, and the
		/// game seconds it has stayed over W-ATM-1's 2 % without a break.</summary>
		internal float SensorCo2Share;
		internal float Co2HighSeconds;
		/// <summary>Breathable oxygen in reach, kg: the cabin's gas plus the nose's Gas Reservoir (Mod 6's furnish).</summary>
		internal float OxygenKg;
		// Measure colony-wide status while retaining the cabin reference.
		internal float ColonyOxygenKg;
		/// <summary>Duplicants on Mars or in the lander, and their summed AirConsumptionRate, kg/s.</summary>
		internal int Crew;
		internal float CrewKgPerSecond;
		/// <summary>OxygenKg over a cycle of the crew's breathing; float.MaxValue with no one breathing.</summary>
		internal float OxygenCycles;
		/// <summary>A Mod 3 CO2 Splitter on Mars or in the lander is converting (Operational active; its ElementConverter
		/// runs only then, CO2Splitter).</summary>
		internal bool SplitterRunning;
		/// <summary>The most chlorine in one cell of the cabin or a crewed room, kg, the room it is in, and the game seconds
		/// every such cell has held none.</summary>
		internal float ChlorineKg;
		internal string ChlorineRoom;
		internal float ChlorineZeroSeconds;
		/// <summary>The highest methane share of any cabin or crewed room whose oxygen share is over 10 %, and that room.</summary>
		internal float MethaneShare;
		internal string MethaneRoom;
		/// <summary>The coldest mean air temperature of the cabin or a crewed room, K (Grid.Temperature over the cells that
		/// hold gas; a promoted mixture cell carries the mixture's temperature there), and that room. float.MaxValue when no
		/// room held gas.</summary>
		internal float ColdestK;
		internal string ColdRoom;
		/// <summary>Drinkable water in reach, kg: every accessible Water pickupable (the cabin's Water Jugs, water in
		/// storage) on Mars and in the lander, vanilla's WorldInventory count.</summary>
		internal float WaterKg;
		/// <summary>WaterKg over a cycle of the crew's hydration loss (Mod 2's registered "Hydration" need); float.MaxValue
		/// while the need is not active or no one is on Mars.</summary>
		internal float WaterCycles;
		/// <summary>A revealed Ice or Snow cell exists on Mars (latched once seen: a revealed cell stays revealed).</summary>
		internal bool IceFound;
		internal int Cycle;
		/// <summary>A revealed Cryo Tank on Mars still holds its sleeper and has no open errand (W-CRYO-1).</summary>
		internal bool CryoWaiting;
		/// <summary>A Cryo Tank on Mars has its open errand queued while the cell its occupant drops into is not breathable
		/// (W-CRYO-2).</summary>
		internal bool CryoUnsafe;
		/// <summary>Edible calories in reach on Mars and in the lander (vanilla's RationTracker count, the number the
		/// food screen shows) over a cycle of the crew's Calories drain; float.MaxValue with no one eating.</summary>
		internal float FoodCycles;
		/// <summary>A farm plot on Mars or in the lander holds a crop plant (its occupant has a Crop, so the cabin's
		/// decor pots do not count).</summary>
		internal bool Farming;
	}

	/// <summary>
	/// MARS NOTICES: Mod 3's registry of Mars warnings and tutorials, raised as vanilla
	/// notifications (vanilla's types, so they look and click like ONI's; no new UI). -REPORT section 4.4.
	/// <list type="bullet">
	/// <item>One static registry, <see cref="Register"/>; rows are <see cref="MarsNotice"/>.</item>
	/// <item>One evaluation pass per game second, from the framework's <see cref="SimTick.After200ms"/>: no per-building
	/// component. It builds one <see cref="MarsState"/> and evaluates every row against it.</item>
	/// <item>Each raised row keeps one <see cref="Notification"/> handle, removed on Clear. The notification is added on
	/// the row's focus building's <see cref="Notifier"/> (vanilla's, SkipSaveFileSerialization, so a runtime AddOrGet
	/// saves nothing), which gives it the building's name in the list and its click focus.</item>
	/// <item>MarsPrompts lets these through: none is a tutorial message or a vanilla status item.</item>
	/// <item>Warnings carry no saved state: they are re-derived from the colony on load. The tutorials' seen ids
	/// (<see cref="MarsTutorials"/>) are serialized tags on the Mars asteroid, so no new type goes into the save.</item>
	/// </list>
	/// Register warnings for lander power, hull integrity, atmosphere, water, cryogenics and food. RegisterHull and RegisterAtmosphere cover their respective warning conditions. RTG docking notices require a Mod 6 event and are not registered here.
	/// </summary>
	internal static class MarsNotices
	{
		private const string Log = "[Mod3DynamicPlanet] MarsNotices: ";

		/// <summary>
		/// Oxygen in Mod 1's mixture tank on <paramref name="building"/>, 0 when it has none. Mod 1 gives every Gas
		/// Reservoir a GasMixtureTankComponent and keeps the gas there, not in Storage. Read by reflection: this
		/// assembly does not reference Mod 1.
		/// </summary>
		private static float ReservoirTankOxygen(GameObject building)
		{
			foreach (Component c in building.GetComponents<Component>())
			{
				if (c == null || c.GetType().FullName != "Mod1ThermoFluid.GasMixtureTankComponent") continue;
				int o2 = ElementLoader.GetElementIndex(SimHashes.Oxygen);
				float kg = 0f;
				foreach (KeyValuePair<int, float> e in (KeyValuePair<int, float>[])c.GetType().GetMethod("Composition").Invoke(c, null))
				{
					if (e.Key == o2) kg += e.Value;
				}
				return kg;
			}
			return 0f;
		}

		/// <summary>The program's two shed thresholds, read from its own <c>define</c> lines so the warnings cannot
		/// drift from the chip; these are lander-scrubber.ic10's values, used only if the program has no such line.</summary>
		private const float DefaultBattLow = 0.25f;
		private const float DefaultShedHe = 0.025f;

		/// <summary>W-PWR-1 raises under 35 % and clears over 45 %.</summary>
		private const float LowRaise = 0.35f;
		private const float LowClear = 0.45f;

		/// <summary>W-PWR-4's charge condition.</summary>
		private const float NightRaise = 0.60f;

		/// <summary>How often the lander's parts are found again, game seconds; sooner if a cached part is gone.</summary>
		private const float ResolveSeconds = 10f;

		/// <summary>The draw's smoothing: each second moves the average this share of the way to the newest reading.</summary>
		private const float DrawSmoothing = 0.2f;

		private static readonly List<MarsNotice> rows = new List<MarsNotice>();
		private static readonly Dictionary<string, Notification> raised = new Dictionary<string, Notification>();
		private static readonly List<GameObject> shed1Parts = new List<GameObject>();
		private static readonly List<GameObject> shed2Parts = new List<GameObject>();
		private static readonly MarsState state = new MarsState();
		private static readonly Dictionary<string, string> fields = new Dictionary<string, string>();
		private static readonly List<int> cabinCells = new List<int>();
		private static readonly HashSet<int> visited = new HashSet<int>();
		private static readonly Queue<int> frontier = new Queue<int>();
		private static readonly ushort[] species = new ushort[GasMixtureFacade.MaxSpeciesPerCell];
		private static readonly float[] speciesKg = new float[GasMixtureFacade.MaxSpeciesPerCell];
		private static int heliumIdx = -1;
		private static int doorCycle = -1;
		private static double doorKgOutAtCycleStart;

		/// <summary>The most cells the cabin flood fill takes; the lander's interior is far smaller.</summary>
		private const int MaxCabinCells = 4096;

		/// <summary>W-HULL-1: under 80 kPa raises, over 120 kPa clears.</summary>
		private const float HullLowRaisePa = 80000f;
		private const float HullLowClearPa = 120000f;

		/// <summary>
		/// Leak detection compares the cabin's non-CO2 gas loss over 100 game seconds with oxygen breathed by its
		/// unsuited crew. Pressure alone cannot distinguish respiration from a leak. Raise the warning above 2 kg
		/// of unexplained loss per window and clear below 1 kg. Restart the window when door movement changes the
		/// cabin's cell count.
		/// </summary>
		private const float LeakWindowSeconds = 100f;
		private const float LeakRaiseKgPerSecond = 0.02f;
		private const float LeakClearKgPerSecond = 0.01f;
		private static float leakSeconds = -1f;
		private static float leakStartKg;
		private static float leakBreathKg;
		private static int leakCells = -1;

		/// <summary>W-PWR-2, 3: the band above the chip's shed threshold that the batteries must pass, with the shed lifted,
		/// before the row clears. The chip itself lifts its shed at the threshold, so the flag alone flaps on every recharge
		/// tick.</summary>
		private const float ShedClearBand = 0.05f;

		/// <summary>W-HULL-3: more than 10 kg out through the door in one cycle.</summary>
		private const float DoorKgLimit = 10f;

		/// <summary>W-HULL-4: helium over 5 % of the cabin's gas raises, under 2 % clears.</summary>
		private const float HeliumRaise = 0.05f;
		private const float HeliumClear = 0.02f;

		/// <summary>W-ATM-1: CO2 at the sensor over 2 % for 60 s raises, under 1 % clears.</summary>
		private const float Co2Raise = 0.02f;
		private const float Co2Clear = 0.01f;
		private const float Co2Sustain = 60f;

		/// <summary>W-ATM-2: under 3 cycles of oxygen raises (Bad under 1, back to BadMinor over 1.5), over 5 clears.</summary>
		private const float O2Raise = 3f;
		private const float O2Worse = 1f;
		private const float O2Better = 1.5f;
		private const float O2Clear = 5f;

		/// <summary>W-ATM-3: a trace of chlorine, 1 g in a cell, raises; 30 s with none clears.</summary>
		private const float ChlorineTrace = 0.001f;
		private const float ChlorineQuiet = 30f;

		/// <summary>W-ATM-4: methane over 1 % in a room with oxygen over 10 % raises, under 0.2 % clears.</summary>
		private const float MethaneRaise = 0.01f;
		private const float MethaneClear = 0.002f;
		private const float MethaneOxygen = 0.10f;

		/// <summary>W-TEMP-1: a room mean under 0 C raises, over 2 C clears (the base game's HUD caution line in StatusUpdates).</summary>
		private const float ColdRaiseK = 273.15f;
		private const float ColdClearK = 275.15f;

		/// <summary>W-TEMP-2: a room mean under -10 C, the lung line (<see cref="AtmosphereFacade.FrigidAirK"/>), raises, over
		/// -8 C clears. The time left uses Mod 1's cold lung rate, 6 x (1 - T/line) HP/s (AirPhysiology.ColdLungDamagePerSecond,
		/// Stationeers Lungs), against 100 HP: the human line, so a FrostProof Duplicant lasts longer than it says.</summary>
		private const float FrigidClearK = AtmosphereFacade.FrigidAirK + 2f;
		private const float ColdLungPerSecond = 6f;
		private const float CrewHitPoints = 100f;

		/// <summary>W-WAT-1: under 3 cycles of water raises (Bad under 1, back over 1.5), over 5 clears.</summary>
		private const float WaterRaise = 3f;
		private const float WaterWorse = 1f;
		private const float WaterBetter = 1.5f;
		private const float WaterClear = 5f;

		/// <summary>W-WAT-2 waits until cycle 3, and looks for ice every 10 game seconds until it is found.</summary>
		private const int IceCycle = 3;
		private const float IceScanSeconds = 10f;
		private static float sinceIceScan = IceScanSeconds;

		/// <summary>Mod 2's hydration need id (Mod2 Hydration.NeedId; read by name, Mod 3 does not reference Mod 2).</summary>
		private const string HydrationNeed = "Hydration";

		/// <summary>Every spawned Cryo Tank (vanilla's entity, not a building: CryoTankConfig is an IEntityConfig, so
		/// BuildingCompletes does not hold it), added from CryoTank.OnSpawn; destroyed ones drop out as null.</summary>
		private static readonly List<CryoTank> cryoTanks = new List<CryoTank>();

		/// <summary>W-FOOD-1: under 5 cycles and nothing growing raises, over 8 or a crop planted clears; W-FOOD-2: under 2
		/// cycles raises, over 3 clears.</summary>
		private const float FoodRaise = 5f;
		private const float FoodClear = 8f;
		private const float FoodLastRaise = 2f;
		private const float FoodLastClear = 3f;

		private static readonly HashSet<string> worse = new HashSet<string>();
		private static readonly List<Storage> reservoirs = new List<Storage>();
		private static readonly List<Operational> splitters = new List<Operational>();
		private static readonly HashSet<int> roomsSeen = new HashSet<int>();
		private static int sensorCell = -1;
		private static int o2Idx = -1;
		private static int co2Idx = -1;
		private static int cl2Idx = -1;
		private static int ch4Idx = -1;

		/// <summary>One cell's or one room's gas, kg by the species the rows read.</summary>
		private struct Gas
		{
			internal float Kg;
			internal float He;
			internal float O2;
			internal float Co2;
			internal float Cl2;
			internal float Ch4;
			/// <summary>The vanilla Grid.Mass of the cells read, counted in Kg only outside a promoted room (AddCell).</summary>
			internal float Vanilla;
		}

		private static float battLow = DefaultBattLow;
		private static float shedHe = DefaultShedHe;
		private static float pending;
		private static float sinceResolve = ResolveSeconds;
		private static float lastJoules = -1f;
		private static int lastWorld = -1;
		private static Game lastGame;

		// MIXING TRIAL: on a Mars game the sim's RoomMixingRate (tunables.def:130, stock 0.2) is
		// set to 1. The row scales every species' pair transfer (gas_mixture.h:377), so it sets how fast a sealed cabin's
		// CO2 reaches the scrubber's draw vent. A set row outlives a load (SimTunables), so a later non-Mars game puts the
		// stock value back. Divergence: a mod-set row on Mars games only; the platform default is unchanged.
		private const float MarsRoomMixingRate = 1f;
		private const float StockRoomMixingRate = 0.2f;
		private static OniFramework.ExtOwner mixOwner;
		private static Game mixGame;
		private static bool mixRaised;

		private static void RoomMixing(bool mars)
		{
			if (mars && mixGame != lastGame)
			{
				mixGame = lastGame;
				OniFramework.SimTunableResult r = OniFramework.SimTunables.Set(OniFramework.SimTunable.RoomMixingRate, MarsRoomMixingRate, mixOwner);
				mixRaised = r == OniFramework.SimTunableResult.Applied;
				Debug.Log(Log + "RoomMixingRate " + MarsRoomMixingRate + " on Mars: " + r + ", reads "
					+ OniFramework.SimTunables.GetFloat(OniFramework.SimTunable.RoomMixingRate, -1f));
			}
			else if (!mars && mixRaised)
			{
				mixRaised = false;
				Debug.Log(Log + "RoomMixingRate back to stock: "
					+ OniFramework.SimTunables.Set(OniFramework.SimTunable.RoomMixingRate, StockRoomMixingRate, mixOwner));
			}
		}

		/// <summary>Adds a row. Ids are unique; a second row with an id already registered is refused.</summary>
		internal static void Register(MarsNotice row)
		{
			if (row == null || string.IsNullOrEmpty(row.Id) || row.Raise == null || row.Clear == null)
			{
				Debug.LogWarning(Log + "row refused (needs an id, Raise and Clear)");
				return;
			}
			foreach (MarsNotice existing in rows)
			{
				if (existing.Id == row.Id)
				{
					Debug.LogWarning(Log + "row " + row.Id + " refused (id already registered)");
					return;
				}
			}
			rows.Add(row);
		}

		internal static void Install(string modPath)
		{
			Localisation.Register(typeof(Text.MOD3), modPath);
			ReadThresholds();
			mixOwner = OniFramework.SimExtRegistry.ClaimOwner("Mod3DynamicPlanet");
			RegisterPower();
			RegisterHull();
			RegisterAtmosphere();
			RegisterTemperature();
			RegisterWater();
			RegisterCryo();
			RegisterFood();
			int warnings = rows.Count;
			MarsTutorials.Register();
			SimTick.After200ms += Tick;
			Debug.Log(Log + "installed, " + warnings + " rows, " + MarsTutorials.Count + " tutorials, shed thresholds " + battLow + "/" + shedHe);
		}

		/// <summary>Lander power notices.</summary>
		private static void RegisterPower()
		{
			Register(new MarsNotice
			{
				Id = "W-PWR-1",
				Kind = MarsNoticeKind.Warning,
				Severity = NotificationType.BadMinor,
				Title = Text.MOD3.NOTICES.W_PWR_1.NAME,
				Body = Text.MOD3.NOTICES.W_PWR_1.TOOLTIP,
				Raise = s => s.BatteryFraction < LowRaise,
				Clear = s => s.BatteryFraction > LowClear,
				Fields = (s, f) => f["pct"] = GameUtil.GetFormattedPercent(s.BatteryFraction * 100f),
			});
			Register(new MarsNotice
			{
				Id = "W-PWR-2",
				Kind = MarsNoticeKind.Warning,
				Severity = NotificationType.Bad,
				Title = Text.MOD3.NOTICES.W_PWR_2.NAME,
				Body = Text.MOD3.NOTICES.W_PWR_2.TOOLTIP,
				Raise = s => s.Shed1,
				Clear = s => !s.Shed1 && s.BatteryFraction > battLow + ShedClearBand,
			});
			Register(new MarsNotice
			{
				Id = "W-PWR-3",
				Kind = MarsNoticeKind.Warning,
				Severity = NotificationType.Bad,
				Title = Text.MOD3.NOTICES.W_PWR_3.NAME,
				Body = Text.MOD3.NOTICES.W_PWR_3.TOOLTIP,
				Raise = s => s.Shed2,
				Clear = s => !s.Shed2 && s.BatteryFraction > shedHe + ShedClearBand,
			});
			// Clears only at sunrise, so it is raised at most once a night.
			Register(new MarsNotice
			{
				Id = "W-PWR-4",
				Kind = MarsNoticeKind.Warning,
				Severity = NotificationType.Neutral,
				Title = Text.MOD3.NOTICES.W_PWR_4.NAME,
				Body = Text.MOD3.NOTICES.W_PWR_4.TOOLTIP,
				Raise = s => s.HasSun && !s.Sun.IsUp && s.BatteryFraction < NightRaise && s.Discharging,
				Clear = s => !s.HasSun || s.Sun.IsUp,
				Fields = (s, f) =>
				{
					f["sunrise"] = s.SecondsToSunrise < 0f ? "-" : GameUtil.GetFormattedCycles(s.SecondsToSunrise);
					f["lasts"] = s.DrawWatts > 0f ? GameUtil.GetFormattedCycles(s.BatteryJoules / s.DrawWatts) : "-";
				},
			});
		}

		/// <summary>
		/// Hull notices. W-HULL-2 (breach: cabin mass falling faster than 2 kg per 100 s with the door shut) is NOT
		/// registered: one Duplicant breathing alone nets 0.098 kg/s of gas out of the cabin (OXYGEN_USED_PER_SECOND 0.1
		/// minus OXYGEN_TO_CO2_CONVERSION 0.02 of it back, DUPLICANTSTATS/:226), 9.8 kg per 100 s, so the row as
		/// specified raises on every crewed cabin. W-HULL-1 (pressure) covers a real leak.
		/// </summary>
		private static void RegisterHull()
		{
			Register(new MarsNotice
			{
				Id = "W-HULL-1",
				Kind = MarsNoticeKind.Warning,
				Severity = NotificationType.Bad,
				Title = Text.MOD3.NOTICES.W_HULL_1.NAME,
				Body = Text.MOD3.NOTICES.W_HULL_1.TOOLTIP,
				Raise = s => s.CabinCells > 0 && s.CabinPa < HullLowRaisePa && s.CabinLeakKgPerSecond > LeakRaiseKgPerSecond,
				Clear = s => s.CabinCells == 0 || s.CabinPa > HullLowClearPa || s.CabinLeakKgPerSecond < LeakClearKgPerSecond,
				Fields = (s, f) =>
				{
					f["kPa"] = (s.CabinPa / 1000f).ToString("F0") + " kPa";
					f["leak"] = (s.CabinLeakKgPerSecond * 100f).ToString("F1") + " kg per 100 s";
				},
			});
			Register(new MarsNotice
			{
				Id = "W-HULL-3",
				Kind = MarsNoticeKind.Warning,
				Severity = NotificationType.BadMinor,
				Title = Text.MOD3.NOTICES.W_HULL_3.NAME,
				Body = Text.MOD3.NOTICES.W_HULL_3.TOOLTIP,
				Raise = s => s.DoorKgOutThisCycle > DoorKgLimit,
				Clear = s => s.DoorKgOutThisCycle <= DoorKgLimit,
				Fields = (s, f) => f["kg"] = GameUtil.GetFormattedMass(s.DoorKgOutThisCycle),
			});
			Register(new MarsNotice
			{
				Id = "W-HULL-4",
				Kind = MarsNoticeKind.Warning,
				Severity = NotificationType.BadMinor,
				Title = Text.MOD3.NOTICES.W_HULL_4.NAME,
				Body = Text.MOD3.NOTICES.W_HULL_4.TOOLTIP,
				Raise = s => s.CabinKg > 0f && s.HeliumShare > HeliumRaise,
				Clear = s => s.CabinKg <= 0f || s.HeliumShare < HeliumClear,
				Fields = (s, f) => f["pct"] = GameUtil.GetFormattedPercent(s.HeliumShare * 100f),
			});
		}

		/// <summary>
		/// Atmosphere notices. W-ATM-5 (a Mod 1 phase-loop stage stalled) is NOT registered: Mod 3 has no read of
		/// Mod 1's Purge Valve state, and the loops are not in the Beta 1 lander.
		/// </summary>
		private static void RegisterAtmosphere()
		{
			Register(new MarsNotice
			{
				Id = "W-ATM-1",
				Kind = MarsNoticeKind.Warning,
				Severity = NotificationType.BadMinor,
				Title = Text.MOD3.NOTICES.W_ATM_1.NAME,
				Body = Text.MOD3.NOTICES.W_ATM_1.TOOLTIP,
				Raise = s => sensorCell >= 0 && s.Co2HighSeconds >= Co2Sustain,
				Clear = s => sensorCell < 0 || s.SensorCo2Share < Co2Clear,
				Fields = (s, f) => f["pct"] = GameUtil.GetFormattedPercent(s.SensorCo2Share * 100f),
			});
			// Raise needs no running splitter, since a running one clears it, so it cannot raise and clear in turn.
			Register(new MarsNotice
			{
				Id = "W-ATM-2",
				Kind = MarsNoticeKind.Warning,
				Severity = NotificationType.BadMinor,
				Title = Text.MOD3.NOTICES.W_ATM_2.NAME,
				Body = Text.MOD3.NOTICES.W_ATM_2.TOOLTIP,
				Raise = s => s.Crew > 0 && s.OxygenCycles < O2Raise && !s.SplitterRunning,
				Clear = s => s.Crew == 0 || s.OxygenCycles > O2Clear || s.SplitterRunning,
				Worse = s => s.OxygenCycles < O2Worse,
				Better = s => s.OxygenCycles > O2Better,
				WorseSeverity = NotificationType.Bad,
				Fields = (s, f) =>
				{
					f["n"] = s.Crew.ToString();
					f["cycles"] = s.OxygenCycles.ToString("F1");
				},
			});
			Register(new MarsNotice
			{
				Id = "W-ATM-3",
				Kind = MarsNoticeKind.Warning,
				Severity = NotificationType.DuplicantThreatening,
				Title = Text.MOD3.NOTICES.W_ATM_3.NAME,
				Body = Text.MOD3.NOTICES.W_ATM_3.TOOLTIP,
				Raise = s => s.ChlorineKg > ChlorineTrace,
				Clear = s => s.ChlorineZeroSeconds >= ChlorineQuiet,
				Fields = (s, f) => f["room"] = s.ChlorineRoom ?? Text.MOD3.NOTICES.CABIN,
			});
			Register(new MarsNotice
			{
				Id = "W-ATM-4",
				Kind = MarsNoticeKind.Warning,
				Severity = NotificationType.Bad,
				Title = Text.MOD3.NOTICES.W_ATM_4.NAME,
				Body = Text.MOD3.NOTICES.W_ATM_4.TOOLTIP,
				Raise = s => s.MethaneShare > MethaneRaise,
				Clear = s => s.MethaneShare < MethaneClear,
				Fields = (s, f) => f["room"] = s.MethaneRoom ?? Text.MOD3.NOTICES.CABIN,
			});
		}

		/// <summary>Heat scope: the cabin or a crewed room going cold, then frigid with the time left.
		/// Neither needs the cabin sensor; both read the room pass in <see cref="Room"/>.</summary>
		private static void RegisterTemperature()
		{
			Register(new MarsNotice
			{
				Id = "W-TEMP-1",
				Kind = MarsNoticeKind.Warning,
				Severity = NotificationType.BadMinor,
				Title = Text.MOD3.NOTICES.W_TEMP_1.NAME,
				Body = Text.MOD3.NOTICES.W_TEMP_1.TOOLTIP,
				// Plain 0 C / 2 C hysteresis: a frigid room keeps W-TEMP-1 up beside W-TEMP-2 (clearing it there flapped it, run 5).
				Raise = s => s.ColdestK < ColdRaiseK,
				Clear = s => s.ColdestK > ColdClearK,
				Fields = (s, f) =>
				{
					f["room"] = s.ColdRoom ?? Text.MOD3.NOTICES.CABIN;
					f["temp"] = GameUtil.GetFormattedTemperature(s.ColdestK);
				},
			});
			Register(new MarsNotice
			{
				Id = "W-TEMP-2",
				Kind = MarsNoticeKind.Warning,
				Severity = NotificationType.DuplicantThreatening,
				Title = Text.MOD3.NOTICES.W_TEMP_2.NAME,
				Body = Text.MOD3.NOTICES.W_TEMP_2.TOOLTIP,
				Raise = s => s.ColdestK < AtmosphereFacade.FrigidAirK,
				Clear = s => s.ColdestK > FrigidClearK,
				Fields = (s, f) =>
				{
					f["room"] = s.ColdRoom ?? Text.MOD3.NOTICES.CABIN;
					f["temp"] = GameUtil.GetFormattedTemperature(s.ColdestK);
					float rate = ColdLungPerSecond * (1f - Mathf.Max(0f, s.ColdestK) / AtmosphereFacade.FrigidAirK);
					f["time"] = GameUtil.GetFormattedTime(rate > 0f ? CrewHitPoints / rate : 0f);
				},
			});
		}

		/// <summary>Water notices. W-WAT-1 replaces vanilla's water warning; the focus on the nearest Ice cell is
		/// left out.</summary>
		private static void RegisterWater()
		{
			Register(new MarsNotice
			{
				Id = "W-WAT-1",
				Kind = MarsNoticeKind.Warning,
				Severity = NotificationType.BadMinor,
				Title = Text.MOD3.NOTICES.W_WAT_1.NAME,
				Body = Text.MOD3.NOTICES.W_WAT_1.TOOLTIP,
				Raise = s => s.WaterCycles < WaterRaise,
				Clear = s => s.WaterCycles > WaterClear,
				Worse = s => s.WaterCycles < WaterWorse,
				Better = s => s.WaterCycles > WaterBetter,
				WorseSeverity = NotificationType.Bad,
				Fields = (s, f) => f["cycles"] = s.WaterCycles.ToString("F1"),
			});
			Register(new MarsNotice
			{
				Id = "W-WAT-2",
				Kind = MarsNoticeKind.Warning,
				Severity = NotificationType.Neutral,
				Title = Text.MOD3.NOTICES.W_WAT_2.NAME,
				Body = Text.MOD3.NOTICES.W_WAT_2.TOOLTIP,
				Raise = s => s.Cycle >= IceCycle && !s.IceFound,
				Clear = s => s.IceFound,
			});
		}

		/// <summary>
		/// Cryo crew notices. A tank's state is vanilla's: closed with no chore is HasDefrostedFriend
		/// (CryoTank), closed with the chore queued is the ordered open. "Breathable" is the framework's rule,
		/// oxygen partial pressure at or over <see cref="AtmosphereFacade.BreathableOxygenPartialPressurePa"/> (16 kPa,
		/// the rule Mod 1's AirPhysiology breathes by), not 's 50 kPa, which would flag the cabin's own air.
		/// W-CRYO-1 stays up while a revealed tank waits; vanilla notifications have no dismiss.
		/// </summary>
		private static void RegisterCryo()
		{
			Register(new MarsNotice
			{
				Id = "W-CRYO-1",
				Kind = MarsNoticeKind.Warning,
				Severity = NotificationType.Neutral,
				Title = Text.MOD3.NOTICES.W_CRYO_1.NAME,
				Body = Text.MOD3.NOTICES.W_CRYO_1.TOOLTIP,
				Raise = s => s.CryoWaiting,
				Clear = s => !s.CryoWaiting,
			});
			Register(new MarsNotice
			{
				Id = "W-CRYO-2",
				Kind = MarsNoticeKind.Warning,
				Severity = NotificationType.DuplicantThreatening,
				Title = Text.MOD3.NOTICES.W_CRYO_2.NAME,
				Body = Text.MOD3.NOTICES.W_CRYO_2.TOOLTIP,
				Raise = s => s.CryoUnsafe,
				Clear = s => !s.CryoUnsafe,
			});
		}

		/// <summary>Food notices. Both replace vanilla's food warning.</summary>
		private static void RegisterFood()
		{
			Register(new MarsNotice
			{
				Id = "W-FOOD-1",
				Kind = MarsNoticeKind.Warning,
				Severity = NotificationType.BadMinor,
				Title = Text.MOD3.NOTICES.W_FOOD_1.NAME,
				Body = Text.MOD3.NOTICES.W_FOOD_1.TOOLTIP,
				Raise = s => s.FoodCycles < FoodRaise && !s.Farming,
				Clear = s => s.Farming || s.FoodCycles > FoodClear,
				Fields = (s, f) => f["cycles"] = s.FoodCycles.ToString("F1"),
			});
			Register(new MarsNotice
			{
				Id = "W-FOOD-2",
				Kind = MarsNoticeKind.Warning,
				Severity = NotificationType.Bad,
				Title = Text.MOD3.NOTICES.W_FOOD_2.NAME,
				Body = Text.MOD3.NOTICES.W_FOOD_2.TOOLTIP,
				Raise = s => s.FoodCycles < FoodLastRaise,
				Clear = s => s.FoodCycles > FoodLastClear,
				Fields = (s, f) => f["cycles"] = s.FoodCycles.ToString("F1"),
			});
		}

		/// <summary>From the CryoTank.OnSpawn postfix (<see cref="CryoTank_OnSpawn"/>).</summary>
		internal static void AddCryoTank(CryoTank tank)
		{
			cryoTanks.RemoveAll(t => t == null);
			if (tank != null && !cryoTanks.Contains(tank))
			{
				cryoTanks.Add(tank);
			}
		}

		/// <summary>BATTLOW and SHEDHE from lander-scrubber.ic10's <c>define</c> lines.</summary>
		private static void ReadThresholds()
		{
			string program = LanderScrubber.Program();
			if (program == null)
			{
				return;
			}
			battLow = Define(program, "BATTLOW", DefaultBattLow);
			shedHe = Define(program, "SHEDHE", DefaultShedHe);
		}

		private static float Define(string program, string name, float fallback)
		{
			Match m = Regex.Match(program, @"^define\s+" + name + @"\s+([0-9.]+)", RegexOptions.Multiline);
			float value;
			return m.Success && float.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.Float,
				System.Globalization.CultureInfo.InvariantCulture, out value) ? value : fallback;
		}

		private static void Tick(float dt)
		{
			pending += dt;
			if (pending < 1f)
			{
				return;
			}
			float seconds = pending;
			pending = 0f;
			try
			{
				Pass(seconds);
			}
			catch (Exception e)
			{
				Debug.LogWarning(Log + "pass failed: " + e);
			}
		}

		private static void Pass(float seconds)
		{
			if (Game.Instance != lastGame)
			{
				// A save was loaded: the old handles belong to the old game's NotificationManager and the cached parts to its
				// world, so start over without removing anything (there is nothing of ours in the new manager yet).
				lastGame = Game.Instance;
				raised.Clear();
				worse.Clear();
				state.Co2HighSeconds = 0f;
				state.ChlorineZeroSeconds = 0f;
				state.IceFound = false;
				sinceIceScan = IceScanSeconds;
				lastWorld = -1;
				lastJoules = -1f;
				state.DrawWatts = 0f;
				state.Interior = null;
				state.CabinBattery = null;
				doorCycle = -1;
			}
			bool mars = MarsCrew.OnMars();
			RoomMixing(mars);
			if (!mars || !Build(seconds))
			{
				ClearAll();
				return;
			}
			try
			{
				// Heat scope: read-only ledger of the cabin's energy, on this same 1 s pass.
				MarsHeatLedger.Pass(state.Interior, cabinCells, seconds);
			}
			catch (Exception e)
			{
				Debug.LogWarning(Log + "heat ledger failed: " + e);
			}
			foreach (MarsNotice row in rows)
			{
				if (row.Kind != MarsNoticeKind.Warning)
				{
					continue;
				}
				bool isRaised = raised.ContainsKey(row.Id);
				if (!isRaised && row.Raise(state))
				{
					Show(row, row.Worse != null && row.Worse(state));
				}
				else if (isRaised && row.Clear(state))
				{
					Hide(row.Id);
				}
				else if (isRaised && row.Worse != null && worse.Contains(row.Id) == false && row.Worse(state))
				{
					Hide(row.Id);
					Show(row, true);
				}
				else if (isRaised && row.Worse != null && worse.Contains(row.Id) && row.Better(state))
				{
					Hide(row.Id);
					Show(row, false);
				}
			}
			MarsTutorials.Pass(state, MarsWorld(), seconds);
		}

		/// <summary>Fills <see cref="state"/>; false while there is no lander cabin to read.</summary>
		private static bool Build(float seconds)
		{
			sinceResolve += seconds;
			if (sinceResolve >= ResolveSeconds || state.Interior == null || state.CabinBattery == null
				|| Gone(shed1Parts) || Gone(shed2Parts))
			{
				Resolve();
			}
			// Not before touchdown: during the crash descent the cabin is not yet stamped and the crew not yet counted, so every
			// row reads an empty lander.
			Clustercraft craft = state.Interior != null ? state.Interior.GetComponent<Clustercraft>() : null;
			state.Valid = state.Interior != null && state.CabinBattery != null
				&& (craft == null || craft.Status == Clustercraft.CraftStatus.Grounded);
			if (!state.Valid)
			{
				return false;
			}

			float joules = 0f;
			float capacity = 0f;
			Add(state.CabinBattery, ref joules, ref capacity);
			if (state.NoseBattery != null)
			{
				Add(state.NoseBattery, ref joules, ref capacity);
			}
			state.BatteryJoules = joules;
			state.BatteryFraction = capacity > 0f ? joules / capacity : 0f;
			if (lastJoules >= 0f && seconds > 0f)
			{
				float draw = (lastJoules - joules) / seconds;
				state.DrawWatts += (draw - state.DrawWatts) * DrawSmoothing;
			}
			lastJoules = joules;
			state.Discharging = state.DrawWatts > 0f;
			state.Shed1 = state.BatteryFraction < battLow && AnyOff(shed1Parts);
			state.Shed2 = state.BatteryFraction < shedHe && AnyOff(shed2Parts);

			WorldContainer mars = MarsWorld();
			state.HasSun = mars != null && SunPath.TryGetState(mars, out state.Sun);
			state.SecondsToSunrise = -1f;
			if (state.HasSun && state.Sun.DayFraction > 0f && state.Sun.DayFraction < 1f && GameClock.Instance != null)
			{
				float now = GameClock.Instance.GetCurrentCycleAsPercentage();
				float ahead = state.Sun.SunriseFraction - now;
				ahead -= Mathf.Floor(ahead);
				state.SecondsToSunrise = ahead * Constants.SECONDS_PER_CYCLE;
			}
			ReadCabin();
			int cycle = GameClock.Instance != null ? GameClock.Instance.GetCycle() : 0;
			if (cycle != doorCycle)
			{
				doorCycle = cycle;
				doorKgOutAtCycleStart = ExteriorDoorAir.KgOut;
			}
			state.DoorKgOutThisCycle = (float)(ExteriorDoorAir.KgOut - doorKgOutAtCycleStart);
			ReadAtmosphere(mars, seconds);
			state.Cycle = cycle;
			ReadWater(mars, seconds);
			ReadCryo(mars);
			ReadFood(mars);
			return true;
		}

		/// <summary>
		/// Finds the lander's cabin (the module interior whose chip housing stands: <see cref="LanderScrubber.NoseDeckStamped"/>'s
		/// test), its two batteries (the chip's d3 and d4, as <see cref="LanderScrubber.Wire"/> and NoseDeckStamped link them)
		/// and the shed parts (<see cref="LanderScrubber.ShedParts"/>). A different cabin drops every raised row, since
		/// each is raised on the old cabin's buildings.
		/// </summary>
		private static void Resolve()
		{
			sinceResolve = 0f;
			state.Interior = null;
			state.CabinBattery = null;
			state.NoseBattery = null;
			shed1Parts.Clear();
			shed2Parts.Clear();
			cabinCells.Clear();
			reservoirs.Clear();
			splitters.Clear();
			sensorCell = -1;
			if (ClusterManager.Instance != null)
			{
				foreach (WorldContainer world in ClusterManager.Instance.WorldContainers)
				{
					if (world == null || !world.IsModuleInterior)
					{
						continue;
					}
					int origin = LanderAirlock.Origin(world);
					if (origin < 0 || LanderScrubber.Find(world, origin, LanderScrubber.Housing, LanderScrubber.HousingId) == null)
					{
						continue;
					}
					state.Interior = world;
					state.CabinBattery = LanderScrubber.Find(world, origin, LanderScrubber.Battery, "Battery");
					foreach (DeckInfo deck in RocketInteriors.GetDecks(world.GetComponent<Clustercraft>()))
					{
						if (state.NoseBattery == null)
						{
							state.NoseBattery = LanderScrubber.NoseBatteryIn(deck);
						}
					}
					LanderScrubber.ShedParts(world, origin, shed1Parts, shed2Parts);
					FloodCabin(world, LanderAirlock.ArrivalCell(world));
					int sensor = Grid.OffsetCell(origin, LanderScrubber.Sensor.x, LanderScrubber.Sensor.y);
					sensorCell = Grid.IsValidCell(sensor) ? sensor : -1;
					FindAtmosphereParts(world);
					break;
				}
			}
			int id = state.Interior == null ? -1 : state.Interior.id;
			if (id != lastWorld)
			{
				ClearAll();
				lastJoules = -1f;
				state.DrawWatts = 0f;
				leakSeconds = -1f;
				state.CabinLeakKgPerSecond = 0f;
				Debug.Log(Log + "lander cabin " + (id < 0 ? "not found" : "world=" + id
					+ " cabin battery=" + (state.CabinBattery != null) + " nose battery=" + (state.NoseBattery != null)
					+ " shed=" + shed1Parts.Count + "/" + shed2Parts.Count + " cabin cells=" + cabinCells.Count));
				lastWorld = id;
			}
		}

		/// <summary>The cabin's cells: a flood fill over open (non-solid) cells of the interior world from
		/// <paramref name="start"/>. Redone at each <see cref="Resolve"/>, so a hatch opened or a wall dug is picked up.</summary>
		private static void FloodCabin(WorldContainer world, int start)
		{
			visited.Clear();
			frontier.Clear();
			if (!Grid.IsValidCell(start) || Grid.WorldIdx[start] != world.id || Grid.Solid[start])
			{
				return;
			}
			visited.Add(start);
			frontier.Enqueue(start);
			while (frontier.Count > 0 && cabinCells.Count < MaxCabinCells)
			{
				int cell = frontier.Dequeue();
				cabinCells.Add(cell);
				Step(world, Grid.CellAbove(cell));
				Step(world, Grid.CellBelow(cell));
				Step(world, Grid.CellLeft(cell));
				Step(world, Grid.CellRight(cell));
			}
		}

		private static void Step(WorldContainer world, int cell)
		{
			if (Grid.IsValidCell(cell) && Grid.WorldIdx[cell] == world.id && !Grid.Solid[cell] && visited.Add(cell))
			{
				frontier.Enqueue(cell);
			}
		}

		/// <summary>Cabin pressure, gas mass, helium share and oxygen (<see cref="Gas"/> per cell, <see cref="AddCell"/>).</summary>
		private static void ReadCabin()
		{
			float pa = 0f;
			int open = 0;
			Gas cabin = default(Gas);
			foreach (int cell in cabinCells)
			{
				if (Grid.Solid[cell])
				{
					continue;
				}
				open++;
				// The mixture's own pressure first: once a room is promoted to a gas mixture, vanilla Grid.Mass is no longer
				// replenished and drains to 0 (GasMixtureFacade), so Grid.Pressure read 0 kPa in a crewed cabin
				// holding 77 kg of oxygen. Grid.Pressure is mass x 101.3, kPa (Grid).
				float cellPa;
				pa += GasMixtureFacade.TryGetPressure(cell, out cellPa) ? cellPa : Grid.Pressure[cell] * 1000f;
				AddCell(cell, ref cabin);
			}
			state.CabinCells = open;
			state.CabinPa = open > 0 ? pa / open : 0f;
			state.CabinKg = cabin.Kg;
			state.CabinNonCo2Kg = cabin.Kg - cabin.Co2;
			state.CabinVanillaKg = cabin.Vanilla;
			state.HeliumShare = cabin.Kg > 0f ? cabin.He / cabin.Kg : 0f;
			state.OxygenKg = cabin.O2;
		}

		/// <summary>
		/// Adds one cell's gas to <paramref name="g"/>: its mixture species (<see cref="GasMixtureFacade.ReadComposition"/>,
		/// none on the stock sim) plus its vanilla element, as <see cref="ExteriorDoorAir"/> counts it when it trades a cell.
		/// Returns the cell's own chlorine, kg.
		/// </summary>
		private static float AddCell(int cell, ref Gas g)
		{
			if (heliumIdx < 0)
			{
				heliumIdx = ElementLoader.GetElementIndex(SimHashes.Helium);
				o2Idx = ElementLoader.GetElementIndex(SimHashes.Oxygen);
				co2Idx = ElementLoader.GetElementIndex(SimHashes.CarbonDioxide);
				cl2Idx = ElementLoader.GetElementIndex(SimHashes.ChlorineGas);
				ch4Idx = ElementLoader.GetElementIndex(SimHashes.Methane);
			}
			float cl2Before = g.Cl2;
			int n = GasMixtureFacade.ReadComposition(cell, species, speciesKg);
			for (int i = 0; i < n; i++)
			{
				if (speciesKg[i] > 0f)
				{
					Count(species[i], speciesKg[i], ref g);
				}
			}
			Element element = Grid.Element[cell];
			if (element != null && element.IsGas && Grid.Mass[cell] > 0f)
			{
				// A promoted room's Grid.Mass is a copy the sim no longer keeps (GasMixtureFacade): counted on
				// top of the mixture it read about 4 kg over the cabin's pressure.
				g.Vanilla += Grid.Mass[cell];
				if (n == 0 || !GasMixtureFacade.IsRoomOwned(cell))
				{
					Count(Grid.ElementIdx[cell], Grid.Mass[cell], ref g);
				}
			}
			return g.Cl2 - cl2Before;
		}

		/// <summary>The oxygen in one cell, kg, read as <see cref="ReadCabin"/> reads the cabin's (for the hab tutorials).</summary>
		internal static float CellOxygenKg(int cell)
		{
			if (!Grid.IsValidCell(cell) || Grid.Solid[cell])
			{
				return 0f;
			}
			var g = default(Gas);
			AddCell(cell, ref g);
			return g.O2;
		}

		// Measure colony-wide status while retaining the cabin reference.
		// Read-only site anchor + stood room prober; re-derived after reload, independent of crew location.
		internal static HashSet<int> HabAtmosphereCells()
		{
			var cells = new HashSet<int>();
			int seed = MarsHabGuide.SiteCell(3, 0);
			if (!Grid.IsValidCell(seed) || Game.Instance == null || Game.Instance.roomProber == null) return cells;
			CavityInfo cavity = Game.Instance.roomProber.GetCavityForCell(seed);
			// An unsealed site must not select the open Mars atmosphere.
			if (cavity != null && cavity.cells != null && cavity.NumCells > 0
				&& cavity.NumCells <= TuningData<RoomProber.Tuning>.Get().maxRoomSize)
			{
				foreach (int cell in cavity.cells)
					if (Grid.IsValidCell(cell) && !Grid.Solid[cell]) cells.Add(cell);
			}
			return cells;
		}

		// Measure colony-wide status while retaining the cabin reference.
		private static void ReadColonyOxygen()
		{
			var hab = HabAtmosphereCells();
			var counted = new HashSet<int>(cabinCells);
			state.ColonyOxygenKg = state.OxygenKg;
			foreach (int cell in hab)
				if (counted.Add(cell)) state.ColonyOxygenKg += CellOxygenKg(cell);
			// Hab reservoirs supply room gas; suits and docks are personal reserves, not room supply.
			foreach (BuildingComplete b in Components.BuildingCompletes.Items)
			{
				if (b == null || !hab.Contains(Grid.PosToCell(b))) continue;
				KPrefabID id = b.GetComponent<KPrefabID>();
				Storage storage = b.GetComponent<Storage>();
				if (id != null && id.HasTag(new Tag("GasReservoir")) && storage != null && !reservoirs.Contains(storage))
					state.ColonyOxygenKg += storage.GetMassAvailable(SimHashes.Oxygen)
						+ ReservoirTankOxygen(storage.gameObject);
			}
			// Loose hab O2 canisters are dumpable room stock; exclude stored/carried items.
			foreach (Pickupable p in Components.Pickupables.Items)
			{
				if (p == null || p.storage != null || !hab.Contains(Grid.PosToCell(p))
					|| p.GetComponent<Dumpable>() == null) continue;
				PrimaryElement pe = p.PrimaryElement;
				if (pe != null && pe.ElementID == SimHashes.Oxygen) state.ColonyOxygenKg += pe.Mass;
			}
		}

		/// <summary>
		/// Read-only probe for the live driver: every cell of the cabin flood (<see cref="FloodCabin"/>) as
		/// "x,y:kPa:kg" with a mark, m = the pressure is the mixture's, v = vanilla's, L = the cell holds liquid,
		/// S = solid now. Shows which flood cells read zero.
		/// </summary>
		internal static string CabinMap()
		{
			var sb = new System.Text.StringBuilder("cells=" + cabinCells.Count);
			foreach (int cell in cabinCells)
			{
				int x, y;
				Grid.CellToXY(cell, out x, out y);
				float cellPa;
				bool mixture = GasMixtureFacade.TryGetPressure(cell, out cellPa);
				float pa = mixture ? cellPa : Grid.Pressure[cell] * 1000f;
				var g = default(Gas);
				if (!Grid.Solid[cell])
				{
					AddCell(cell, ref g);
				}
				sb.Append(' ').Append(x).Append(',').Append(y).Append(':').Append((pa / 1000f).ToString("F1")).Append(':')
					.Append(g.Kg.ToString("F2")).Append(Grid.Solid[cell] ? "S" : Grid.IsLiquid(cell) ? "L" : mixture ? "m" : "v");
			}
			return sb.ToString();
		}

		private static void Count(int idx, float kg, ref Gas g)
		{
			g.Kg += kg;
			if (idx == heliumIdx)
			{
				g.He += kg;
			}
			else if (idx == o2Idx)
			{
				g.O2 += kg;
			}
			else if (idx == co2Idx)
			{
				g.Co2 += kg;
			}
			else if (idx == cl2Idx)
			{
				g.Cl2 += kg;
			}
			else if (idx == ch4Idx)
			{
				g.Ch4 += kg;
			}
		}

		/// <summary>The nose's Gas Reservoir(s) in the lander (Mod 6's furnish; HasTag, so a Lander variant counts, as
		/// MarsLanderRig.In finds it) and every Mod 3 CO2 Splitter on Mars or in the lander.</summary>
		private static void FindAtmosphereParts(WorldContainer interior)
		{
			WorldContainer mars = MarsWorld();
			Tag reservoir = new Tag("GasReservoir");
			Tag splitter = new Tag(CO2SplitterConfig.Id);
			foreach (BuildingComplete b in Components.BuildingCompletes.Items)
			{
				if (b == null)
				{
					continue;
				}
				int world = b.GetMyWorldId();
				KPrefabID id = b.GetComponent<KPrefabID>();
				if (id == null)
				{
					continue;
				}
				if (world == interior.id && id.HasTag(reservoir))
				{
					Storage storage = b.GetComponent<Storage>();
					if (storage != null)
					{
						reservoirs.Add(storage);
					}
				}
				else if ((world == interior.id || (mars != null && world == mars.id)) && id.HasTag(splitter))
				{
					Operational op = b.GetComponent<Operational>();
					if (op != null)
					{
						splitters.Add(op);
					}
				}
			}
		}

		/// <summary>
		/// The atmosphere rows' state: the sensor cell's CO2, the oxygen stock against the crew's breathing, the splitters,
		/// and chlorine and methane in the cabin and in each enclosed room a Mars Duplicant stands in (RoomProber's cavity,
		/// at most its maxRoomSize cells, so open ground is never a room).
		/// </summary>
		private static void ReadAtmosphere(WorldContainer mars, float seconds)
		{
			Gas sensor = default(Gas);
			if (sensorCell >= 0)
			{
				AddCell(sensorCell, ref sensor);
			}
			state.SensorCo2Share = sensor.Kg > 0f ? sensor.Co2 / sensor.Kg : 0f;
			state.Co2HighSeconds = state.SensorCo2Share > Co2Raise ? state.Co2HighSeconds + seconds : 0f;

			foreach (Storage storage in reservoirs)
			{
				if (storage != null)
				{
					state.OxygenKg += storage.GetMassAvailable(SimHashes.Oxygen);
					// Mod 1 keeps a reservoir's gas in its own tank component, not in Storage (ReservoirTankOxygen).
					state.OxygenKg += ReservoirTankOxygen(storage.gameObject);
				}
			}

			// Measure colony-wide status while retaining the cabin reference.
			ReadColonyOxygen();

			state.SplitterRunning = false;
			foreach (Operational op in splitters)
			{
				if (op != null && op.IsActive)
				{
					state.SplitterRunning = true;
				}
			}

			// The cabin first, then the crewed rooms outside it.
			state.ChlorineKg = 0f;
			state.ChlorineRoom = null;
			state.MethaneShare = 0f;
			state.MethaneRoom = null;
			state.ColdestK = float.MaxValue;
			state.ColdRoom = null;
			Room(cabinCells, Text.MOD3.NOTICES.CABIN);

			state.Crew = 0;
			state.CrewKgPerSecond = 0f;
			state.CabinBreathKgPerSecond = 0f;
			roomsSeen.Clear();
			int maxRoom = TuningData<RoomProber.Tuning>.Get().maxRoomSize;
			Klei.AI.Attribute air = Db.Get().Attributes.AirConsumptionRate;
			foreach (MinionIdentity minion in Components.LiveMinionIdentities.Items)
			{
				if (minion == null)
				{
					continue;
				}
				int world = minion.GetMyWorldId();
				if (world != state.Interior.id && (mars == null || world != mars.id))
				{
					continue;
				}
				state.Crew++;
				Klei.AI.AttributeInstance rate = air.Lookup(minion);
				if (rate != null)
				{
					state.CrewKgPerSecond += Mathf.Max(0f, rate.GetTotalValue());
				}
				// A suited Duplicant draws from SuitTank and carries HasSuitTank. Exclude its surrounding room from
				// breathing-temperature checks, or cold exterior cavities can repeatedly raise and clear the warning
				// while the crew remains protected.
				if (minion.HasTag(GameTags.HasSuitTank))
				{
					continue;
				}
				int cell = Grid.PosToCell(minion);
				// Mod3 0.5.83 W-HULL-1: the breathing an unsuited Duplicant standing in the cabin flood takes from its gas.
				if (rate != null && world == state.Interior.id && visited.Contains(cell))
				{
					state.CabinBreathKgPerSecond += Mathf.Max(0f, rate.GetTotalValue());
				}
				CavityInfo cavity = Game.Instance.roomProber != null ? Game.Instance.roomProber.GetCavityForCell(cell) : null;
				if (cavity == null || cavity.cells == null || cavity.NumCells == 0 || cavity.NumCells > maxRoom
					|| visited.Contains(cavity.cells[0]) || !roomsSeen.Add(cavity.cells[0]))
				{
					continue;
				}
				Room(cavity.cells, cavity.room != null && cavity.room.roomType != null
					? (string)cavity.room.roomType.Name : (string)Text.MOD3.NOTICES.ROOM);
			}
			state.OxygenCycles = state.CrewKgPerSecond > 0f
				? state.OxygenKg / (state.CrewKgPerSecond * Constants.SECONDS_PER_CYCLE) : float.MaxValue;
			state.ChlorineZeroSeconds = state.ChlorineKg > 0f ? 0f : state.ChlorineZeroSeconds + seconds;
			UpdateLeak(seconds);
		}

		/// <summary>W-HULL-1's leak window (<see cref="LeakWindowSeconds"/>): the cabin's non-CO2 gas lost beyond the crew's
		/// breathing, kg/s, set on <see cref="MarsState.CabinLeakKgPerSecond"/> each time a window closes.</summary>
		private static void UpdateLeak(float seconds)
		{
			if (leakSeconds < 0f || state.CabinCells != leakCells)
			{
				StartLeakWindow();
				return;
			}
			leakSeconds += seconds;
			leakBreathKg += state.CabinBreathKgPerSecond * seconds;
			if (leakSeconds >= LeakWindowSeconds)
			{
				state.CabinLeakKgPerSecond = (leakStartKg - state.CabinNonCo2Kg - leakBreathKg) / leakSeconds;
				StartLeakWindow();
			}
		}

		private static void StartLeakWindow()
		{
			leakSeconds = 0f;
			leakBreathKg = 0f;
			leakStartKg = state.CabinNonCo2Kg;
			leakCells = state.CabinCells;
		}

		/// <summary>The water rows' state. Mars and the lander are counted apart, without includeRelatedWorlds, so a
		/// pickupable is never counted twice.</summary>
		private static void ReadWater(WorldContainer mars, float seconds)
		{
			Tag water = SimHashes.Water.CreateTag();
			state.WaterKg = 0f;
			if (state.Interior.worldInventory != null)
			{
				state.WaterKg += state.Interior.worldInventory.GetTotalAmount(water, false);
			}
			if (mars != null && mars.worldInventory != null)
			{
				state.WaterKg += mars.worldInventory.GetTotalAmount(water, false);
			}
			DuplicantNeed hydration = DuplicantNeeds.Get(HydrationNeed);
			float perCycle = hydration != null && DuplicantNeeds.IsActive(hydration) ? hydration.LossPerCycle * state.Crew : 0f;
			state.WaterCycles = perCycle > 0f ? state.WaterKg / perCycle : float.MaxValue;

			sinceIceScan += seconds;
			if (!state.IceFound && mars != null && state.Cycle >= IceCycle && sinceIceScan >= IceScanSeconds)
			{
				sinceIceScan = 0f;
				state.IceFound = IceRevealed(mars);
				if (state.IceFound)
				{
					Debug.Log(Log + "first revealed ice found, cycle " + state.Cycle);
				}
			}
		}

		/// <summary>The food rows' state. Each world is counted on its own inventory, so nothing is counted twice.</summary>
		private static void ReadFood(WorldContainer mars)
		{
			float calories = 0f;
			RationTracker rations = RationTracker.Get();
			if (rations != null)
			{
				if (state.Interior.worldInventory != null)
				{
					calories += rations.CountAmount(null, state.Interior.worldInventory);
				}
				if (mars != null && mars.worldInventory != null)
				{
					calories += rations.CountAmount(null, mars.worldInventory);
				}
			}
			float burn = 0f;
			Amount caloriesAmount = Db.Get().Amounts.Calories;
			foreach (MinionIdentity minion in Components.LiveMinionIdentities.Items)
			{
				if (minion == null)
				{
					continue;
				}
				int world = minion.GetMyWorldId();
				if (world != state.Interior.id && (mars == null || world != mars.id))
				{
					continue;
				}
				AmountInstance amount = caloriesAmount.Lookup(minion);
				if (amount != null)
				{
					burn += Mathf.Max(0f, -amount.GetDelta());
				}
			}
			state.FoodCycles = burn > 0f ? calories / (burn * Constants.SECONDS_PER_CYCLE) : float.MaxValue;

			state.Farming = Planted(state.Interior.id) || (mars != null && Planted(mars.id));
		}

		private static bool Planted(int worldId)
		{
			foreach (PlantablePlot plot in Components.PlantablePlots.CreateOrGetCmps(worldId).Items)
			{
				GameObject plant = plot != null ? plot.Occupant : null;
				if (plant != null && plant.GetComponent<Crop>() != null)
				{
					return true;
				}
			}
			return false;
		}

		/// <summary>The cryo rows' state, from every Cryo Tank on Mars.</summary>
		private static void ReadCryo(WorldContainer mars)
		{
			state.CryoWaiting = false;
			state.CryoUnsafe = false;
			if (mars == null)
			{
				return;
			}
			foreach (CryoTank tank in cryoTanks)
			{
				if (tank == null || tank.smi == null || tank.GetMyWorldId() != mars.id
					|| !tank.smi.IsInsideState(tank.smi.sm.closed))
				{
					continue;
				}
				int cell = Grid.PosToCell(tank);
				if (tank.HasDefrostedFriend())
				{
					if (Grid.IsValidCell(cell) && Grid.Revealed[cell])
					{
						state.CryoWaiting = true;
					}
					continue;
				}
				int drop = Grid.OffsetCell(cell, tank.dropOffset);
				float o2Pa;
				bool breathable = Grid.IsValidCell(drop) && o2Idx >= 0
					&& AtmosphereFacade.TryGetPartialPressurePa(drop, (ushort)o2Idx, out o2Pa)
					&& o2Pa >= AtmosphereFacade.BreathableOxygenPartialPressurePa;
				if (!breathable)
				{
					state.CryoUnsafe = true;
				}
			}
		}

		/// <summary>Whether any revealed cell of <paramref name="mars"/> is Ice or Snow.</summary>
		private static bool IceRevealed(WorldContainer mars)
		{
			Vector2 min = mars.minimumBounds;
			Vector2 max = mars.maximumBounds;
			for (int y = (int)min.y; y <= (int)max.y; y++)
			{
				for (int x = (int)min.x; x <= (int)max.x; x++)
				{
					int cell = Grid.XYToCell(x, y);
					if (!Grid.IsValidCell(cell) || !Grid.Revealed[cell])
					{
						continue;
					}
					Element element = Grid.Element[cell];
					if (element != null && (element.id == SimHashes.Ice || element.id == SimHashes.Snow))
					{
						return true;
					}
				}
			}
			return false;
		}

		/// <summary>One room's chlorine (the most in one cell) and methane-with-oxygen, kept if it is the worst so far.</summary>
		private static void Room(List<int> cells, string name)
		{
			Gas room = default(Gas);
			float cl2Cell = 0f;
			float sumK = 0f;
			int gasCells = 0;
			foreach (int cell in cells)
			{
				if (!Grid.Solid[cell])
				{
					cl2Cell = Mathf.Max(cl2Cell, AddCell(cell, ref room));
					// A true vacuum reads 0 K (AtmosphereFacade.Assess); it has no air to be cold.
					float k = Grid.Temperature[cell];
					if (k > 1f)
					{
						sumK += k;
						gasCells++;
					}
				}
			}
			if (gasCells > 0 && sumK / gasCells < state.ColdestK)
			{
				state.ColdestK = sumK / gasCells;
				state.ColdRoom = name;
			}
			if (cl2Cell > state.ChlorineKg)
			{
				state.ChlorineKg = cl2Cell;
				state.ChlorineRoom = name;
			}
			if (room.Kg > 0f && room.O2 / room.Kg > MethaneOxygen && room.Ch4 / room.Kg > state.MethaneShare)
			{
				state.MethaneShare = room.Ch4 / room.Kg;
				state.MethaneRoom = name;
			}
		}

		private static void Add(GameObject go, ref float joules, ref float capacity)
		{
			Battery battery = go.GetComponent<Battery>();
			if (battery != null)
			{
				joules += battery.JoulesAvailable;
				capacity += battery.Capacity;
			}
		}

		private static bool AnyOff(List<GameObject> parts)
		{
			foreach (GameObject part in parts)
			{
				BuildingEnabledButton button = part != null ? part.GetComponent<BuildingEnabledButton>() : null;
				if (button != null && !button.IsEnabled)
				{
					return true;
				}
			}
			return false;
		}

		private static bool Gone(List<GameObject> parts)
		{
			foreach (GameObject part in parts)
			{
				if (part == null)
				{
					return true;
				}
			}
			return false;
		}

		private static WorldContainer MarsWorld()
		{
			foreach (WorldContainer world in ClusterManager.Instance.WorldContainers)
			{
				if (world != null && world.worldName == Mars.WorldName)
				{
					return world;
				}
			}
			return null;
		}

		private static void Show(MarsNotice row, bool atWorse)
		{
			GameObject host = row.Focus != null ? row.Focus(state) : null;
			if (host == null)
			{
				host = state.CabinBattery;
			}
			Notifier notifier = host.AddOrGet<Notifier>();
			NotificationType severity = atWorse ? row.WorseSeverity : row.Severity;
			var notification = new Notification(row.Title, severity, (list, data) => Body(row), expires: false);
			notifier.Add(notification);
			raised[row.Id] = notification;
			if (atWorse)
			{
				worse.Add(row.Id);
			}
			Debug.Log(Log + "RAISE " + row.Id + " " + severity + " \"" + Body(row) + "\" battery="
				+ state.BatteryFraction.ToString("F3") + " draw=" + state.DrawWatts.ToString("F1") + "W shed=" + state.Shed1
				+ "/" + state.Shed2 + " sunUp=" + (state.HasSun && state.Sun.IsUp) + " cabin=" + (state.CabinPa / 1000f).ToString("F1")
				+ "kPa sensorCO2=" + state.SensorCo2Share.ToString("F4") + " O2=" + state.OxygenKg.ToString("F1") + "kg/"
				+ state.Crew + " crew splitter=" + state.SplitterRunning
				// Measure colony-wide status while retaining the cabin reference.
				+ " colonyO2=" + state.ColonyOxygenKg.ToString("F1") + "kg");
		}

		/// <summary>The tooltip from the latest pass, so a hover shows the present charge, not the one at the raise.</summary>
		private static string Body(MarsNotice row)
		{
			string text = row.Body;
			if (row.Fields == null)
			{
				return text;
			}
			fields.Clear();
			row.Fields(state, fields);
			foreach (KeyValuePair<string, string> f in fields)
			{
				text = text.Replace("{" + f.Key + "}", f.Value);
			}
			return text;
		}

		private static void Hide(string id)
		{
			Notification notification;
			if (raised.TryGetValue(id, out notification))
			{
				if (notification.Notifier != null)
				{
					notification.Notifier.Remove(notification);
				}
				else if (NotificationManager.Instance != null)
				{
					NotificationManager.Instance.RemoveNotification(notification);
				}
				raised.Remove(id);
				worse.Remove(id);
				Debug.Log(Log + "CLEAR " + id + " battery=" + state.BatteryFraction.ToString("F3"));
			}
		}

		private static void ClearAll()
		{
			if (raised.Count == 0)
			{
				return;
			}
			foreach (string id in new List<string>(raised.Keys))
			{
				Hide(id);
			}
		}
	}

	/// <summary>Keeps <see cref="MarsNotices"/>' list of Cryo Tanks (W-CRYO-1/2).</summary>
	[HarmonyLib.HarmonyPatch(typeof(CryoTank), "OnSpawn")]
	internal static class CryoTank_OnSpawn
	{
		private static void Postfix(CryoTank __instance)
		{
			MarsNotices.AddCryoTank(__instance);
		}
	}
}
