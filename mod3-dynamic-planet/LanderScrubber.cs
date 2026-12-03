using System.Collections.Generic;
using HarmonyLib;
using OniFramework;
using UnityEngine;

namespace Mod3DynamicPlanet
{
	/// <summary>
	/// Programs and wires the cabin's scrubber chip once the cabin has been stamped.
	///
	/// The template places the parts (templates/interiors/marsLanderInterior.yaml: the housing, its gas sensor,
	/// Mod 1's Air Intake, Carbon Scrubber and an outward Active Vent for the clean air, the data cable, and the gas hull port the
	/// carbon dioxide leaves by), but it cannot carry the program text or the socket links, which are
	/// instance ids minted at the stamp (TemplateLoader). So this runs from
	/// <see cref="LandedRocketSpec.InteriorReady"/> beside <see cref="LanderAirlock.Wire"/> and sets
	/// them through <see cref="BuildingSettings"/>, which Mod 5 answers for its housing. Mod 3 references no other mod's
	/// assembly; without Mod 5 or Mod 1 the parts never stamp and the log line says so.
	///
	/// The program is programs/lander-scrubber.ic10, embedded in this assembly: on above 1 % CO2,
	/// off under 0.5 %, and only while the battery holds 25 % for the airlock. Below that reserve it
	/// also sheds the lights and the docks' filter, and below 10 % of it the He filter (<see cref="Reprogram"/>).
	/// </summary>
	internal static class LanderScrubber
	{
		// Coordinates shared with templates/interiors/marsLanderInterior.yaml. The housing and scrubber stand in Mod 6's nose since EDIT-3, outside the cabin template: their cells
		// here are the old cabin's, where Find's template check fails and its deck scan finds them.
		internal static readonly Vector2I Housing = new Vector2I(-6, 2);
		// One row above the floor since: on the floor row a duplicant's mess covered the cell, a liquid cell holds
		// no gas, and the chip read 0 CO2 for good. make-lander-interior.py EDIT5 places it.
		internal static readonly Vector2I Sensor = new Vector2I(4, 1);
		internal static readonly Vector2I Intake = new Vector2I(-4, 1);
		internal static readonly Vector2I Scrubber = new Vector2I(-3, 2);
		internal static readonly Vector2I Diffuser = new Vector2I(-6, 2);
		/// <summary>The Battery: in Mod 6's nose since -EDIT-5 (world (275,43) against the cabin's (267,36)), in template
		/// coordinates past the cabin's roof. The chip is wired at the nose's stamp (NoseDeckStamped), when it stands.</summary>
		internal static readonly Vector2I Battery = new Vector2I(8, 7);
		/// <summary>The hull ports (make-lander-interior.py HULL_PORTS).</summary>
		internal static readonly Vector2I GasPort = new Vector2I(9, 5);
		internal static readonly Vector2I LiquidPort = new Vector2I(9, 4);
		/// <summary>The cabin's three Glass Ceiling Lights (marsLanderInterior.yaml), shed at stage 1.</summary>
		internal static readonly Vector2I[] Lights = { new Vector2I(-5, 2), new Vector2I(6, -2), new Vector2I(6, 5) };
		/// <summary>The suit docks' oxygen filter, shed at stage 1, in nose coordinates as OwnerDeckLayout.NoseFurnish
		/// (X from the hatch column, Y from the room's bottom row). The He filter, shed at stage 2, is
		/// <see cref="LanderHeFilter.FilterAt"/> in the same coordinates.</summary>
		internal static readonly Vector2I DocksFilter = new Vector2I(0, 4);
		private const string LightId = "GlassCeilingLight";
		private const string FilterId = "GasFilter";
		/// <summary>The airlock's supply vent (Mod3 0.5.61), Mod 1's Active Vent (ActiveVentConfig.Id) in the cabin above the
		/// Dining Table, piped down into the airlock vent's column; the program holds it Inward under a pipe ceiling.</summary>
		internal static readonly Vector2I AirlockSupply = new Vector2I(-6, 1);
		private const string VentId = "ActiveVent";
		/// <summary>
		/// The supply-line analyser is a Gas Pipe Thermo Sensor on the isolated STORE pipe in the airlock
		/// chamber. Mod 5 exposes it as a pipe analyser so the program switches the vent only at the
		/// control-band boundaries.
		/// </summary>
		internal static readonly Vector2I SupplyPipeSensor = new Vector2I(-5, -4);
		private const string PipeSensorId = "GasConduitTemperatureSensor";

		/// <summary>The last program's shed parts, stage 1 and stage 2, for the rigs (MarsLanderRig R-SHED).</summary>
		internal static readonly List<GameObject> LastShed1 = new List<GameObject>();
		internal static readonly List<GameObject> LastShed2 = new List<GameObject>();

		private const string ProgramKey = "program";
		internal const string ProgramResource = "LanderScrubber.ic10";

		/// <summary>How many settings the stamp needs: the program, five sockets, and the clean vent's room target.</summary>
		internal const int SettingCount = 7;

		/// <summary>The prefab the nose deck's battery is and the housing's prefab, named as strings: Mod 3 references neither mod's assembly.</summary>
		private const string NoseBatteryId = "BatteryMedium";
		internal const string HousingId = "Ic10Housing";
		private const string ScrubberId = "CarbonScrubber";

		/// <summary>Interiors whose cabin chip has every setting, so a nose deck only moves d4.</summary>
		private static readonly HashSet<int> WiredWorlds = new HashSet<int>();

		/// <summary>The world whose chip last had d4 moved to a nose deck's battery, for the rigs; -1 before any.</summary>
		internal static int NoseLinkedWorld = -1;

		/// <summary>The nose deck battery the chip's d4 was last moved to, for the rigs; null before any.</summary>
		internal static GameObject NoseBattery;

		// The local scrub loop: the draw is a second
		// Active Vent (Intake) two cells from the clean vent (Diffuser), and the program writes both vents' room
		// setpoints through its pins d5 and d1. No setpoint is set
		// from here any more: the 250 kPa target, the 120 kPa intake floor and the two reflection writes are gone.
		// <summary>The last wiring's world and count, for the LANDER rig; -1 before any.</summary>
		internal static int LastWorld = -1;
		internal static int LastWired = -1;

		internal static void Wire(WorldContainer interior)
		{
			int origin = LanderAirlock.Origin(interior);
			LastWorld = interior == null ? -1 : interior.id;
			LastWired = 0;
			if (origin < 0)
			{
				Debug.Log("[Mod3DynamicPlanet] LANDER-SCRUBBER wired=0/" + SettingCount + " no hull door in world "
					+ (interior == null ? -1 : interior.id));
				return;
			}
			GameObject housing = Find(interior, origin, Housing, HousingId);
			var missing = new List<string>();
			int wired = 0;
			if (Reprogram(interior, origin, housing))
			{
				wired++;
			}
			else
			{
				missing.Add(Program() == null ? "program:resource" : "program");
			}
			// Device aliases are d0 sensor, d1 intake, d2 scrubber, d3 cabin battery and d4 nose battery.
			// Initially d4 also points to the cabin battery because the nose deck stamps later, and a lander
			// without Mod 6 has no nose deck. A housing allows multiple pins to share one instance. With d3
			// and d4 on the same battery, combined charge divided by combined capacity equals that battery's
			// charge fraction, so the program needs no special branch. NoseDeckStamped redirects d4 when the
			// deck appears.
			wired += Link(housing, "d0", At(origin, Sensor), missing);
			wired += Link(housing, "d1", At(origin, Intake), missing);
			wired += Link(housing, "d2", Find(interior, origin, Scrubber, ScrubberId), missing);
			// Mod3: both batteries stand in the left bay under the cabin (Mod 6
			// NosePower.MoveBatteriesToBay), part of the first deck below, so d4 is the Large Battery wherever a deck
			// holds it and falls back to the small one (the ratio is then the small one's own, as before).
			GameObject small = Find(interior, origin, Battery, "Battery");
			GameObject large = LargeBatteryIn(interior);
			wired += Link(housing, "d3", small, missing);
			int d4 = Link(housing, "d4", large ?? small, missing);
			wired += d4;
			if (d4 == 1 && large != null)
			{
				NoseLinkedWorld = interior.id;
				NoseBattery = large;
			}
			// d5 returns the clean loop at LOOPKPA; the chip controls splitter and reserve separately.
			wired += Link(housing, "d5", At(origin, Diffuser), missing);
			LastWired = wired;
			if (wired == SettingCount)
			{
				WiredWorlds.Add(interior.id);
			}
			Debug.Log("[Mod3DynamicPlanet] LANDER-SCRUBBER wired=" + wired + "/" + SettingCount + " world=" + interior.id
				+ (missing.Count > 0 ? " missing=" + string.Join(",", missing.ToArray()) : ""));
		}

		/// <summary>
		/// RocketInteriors.OnDeckStamped: a nose deck's battery joins the chip's reserve. Moves the cabin chip's d4 from the cabin battery to the first BatteryMedium in the deck's
		/// cells. A craft that is not the lander has no housing at the template cell, and is left alone.
		/// The pin is serialized with the housing, and a loaded deck is kept, not restamped, so this runs
		/// once per deck.
		/// </summary>
		internal static void NoseDeckStamped(DeckInfo deck)
		{
			// Mod3 0.5.45: every deck, not only the nose: the chip stands in the nose, its batteries in the bays of the first
			// deck below, and the two stamp in either order, so whichever comes second completes the wiring.
			if (deck == null)
			{
				return;
			}
			WorldContainer world = ClusterManager.Instance.GetWorld(deck.WorldId);
			int origin = LanderAirlock.Origin(world);
			GameObject housing = origin < 0 ? null : Find(world, origin, Housing, HousingId);
			if (housing == null)
			{
				return;
			}
			// The lander keeps its chip and scrubber in the nose, stamped after the cabin was
			// wired (Wire found neither): wire the whole chip now that they stand.
			if (!WiredWorlds.Contains(deck.WorldId))
			{
				Wire(world);
				return;
			}
			GameObject battery = NoseBatteryIn(deck);
			if (battery == null)
			{
				return;
			}
			bool linked = battery != null && BuildingSettings.Link(housing, "d4", battery);
			if (linked)
			{
				NoseLinkedWorld = deck.WorldId;
				NoseBattery = battery;
			}
			Debug.Log("[Mod3DynamicPlanet] LANDER-SCRUBBER nose battery " + (linked ? "linked d4" : battery == null ? "missing, d4 stays on the cabin battery" : "link refused")
				+ " world=" + deck.WorldId + " module=" + deck.PrefabId);
		}

		/// <summary>
		/// Search the craft's decks for a Large Battery, returning the first found or null. Each deck is
		/// scanned from its bottom row. MarsNotices uses this to read available battery power.
		/// </summary>
		internal static GameObject LargeBatteryIn(WorldContainer interior)
		{
			Clustercraft craft = interior == null ? null : interior.GetComponent<Clustercraft>();
			foreach (DeckInfo deck in RocketInteriors.GetDecks(craft))
			{
				GameObject go = NoseBatteryIn(deck);
				if (go != null)
				{
					return go;
				}
			}
			return null;
		}

		/// <summary>
		/// Find the first BatteryMedium within a deck, scanning from the bottom row, or return null.
		/// NoseDeckStamped links it to the chip's d4, and MarsNotices reads it for power status.
		/// </summary>
		internal static GameObject NoseBatteryIn(DeckInfo deck)
		{
			if (deck == null)
			{
				return null;
			}
			for (int y = deck.Cells.yMin; y < deck.Cells.yMax; y++)
			{
				for (int x = deck.Cells.xMin; x < deck.Cells.xMax; x++)
				{
					int cell = Grid.XYToCell(x, y);
					GameObject go = Grid.IsValidCell(cell) ? Grid.Objects[cell, (int)ObjectLayer.Building] : null;
					if (Is(go, NoseBatteryId))
					{
						return go;
					}
				}
			}
			return null;
		}

		/// <summary>
		/// The parts the chip sheds, as <see cref="Reprogram"/> writes them: stage 1 the cabin lights and each nose
		/// deck's docks filter, stage 2 each nose deck's He filter. Only a part that stands is listed. Also read by
		/// <see cref="MarsNotices"/>, which needs them after a load, when <see cref="LastShed1"/> is empty.
		/// </summary>
		internal static void ShedParts(WorldContainer interior, int origin, List<GameObject> first, List<GameObject> second)
		{
			foreach (Vector2I light in Lights)
			{
				AddId(first, At(origin, light), LightId);
			}
			Clustercraft craft = interior == null ? null : interior.GetComponent<Clustercraft>();
			foreach (DeckInfo deck in RocketInteriors.GetDecks(craft))
			{
				if (deck.Kind != DeckKind.Nose)
				{
					continue;
				}
				int root = Grid.XYToCell(deck.HatchX, deck.RoomBottom);
				AddId(first, AtNose(root, DocksFilter), FilterId);
				AddId(second, AtNose(root, LanderHeFilter.FilterAt), FilterId);
			}
		}

		/// <summary>
		/// Puts the program in the housing with the ids of the parts it sheds in front. The nose housing stands on no data cable, so a batch write
		/// would have no list and each part is written by its instance id,
		/// which finds any building while the housing has no cable. The ids are minted
		/// at the stamp, so they are pushed onto the chip's stack, which the housing saves: stage 1 (the lights and
		/// the docks' filter) first, then stage 2 (the He filter), with SHED1 and SHED2 their counts. Only a part
		/// that stands is pushed, as `sd` on an id that names nothing halts the chip. Runs from Wire and again from
		/// <see cref="LanderHeFilter"/> once the He filter is laid, a frame or two after the nose stamp.
		/// </summary>
		internal static bool Reprogram(WorldContainer interior, int origin, GameObject housing)
		{
			string program = Program();
			if (housing == null || program == null || origin < 0)
			{
				return false;
			}
			var first = new List<GameObject>();
			var second = new List<GameObject>();
			ShedParts(interior, origin, first, second);
			var text = new System.Text.StringBuilder();
			// Latch splitter operation from oxygen partial pressure independently of supply control, and cap
			// it by total pressure. Omit the unused header and RETURNKPA so the program fits 128 physical
			// lines with all five load-shedding devices. On recalculates the latch after loading.
			text.Append("define SHED1 ").Append(first.Count).Append('\n');
			text.Append("define SHED2 ").Append(second.Count).Append('\n');
			// Mod3 0.5.61: the airlock's supply vent (make-lander-interior.py THE SUPPLY IS CABIN AIR, CAPPED), written by
			// id as the shed parts are; 0 when it does not stand, which the program skips.
			GameObject supply = At(origin, AirlockSupply);
			KPrefabID supplyId = Is(supply, VentId) ? supply.GetComponent<KPrefabID>() : null;
			text.Append("define SUPPLY ").Append(supplyId == null ? 0 : supplyId.InstanceID).Append('\n');
			// Mod3 0.5.66: the supply pipe's analyser, by id; 0 when it does not stand, and the vent then stays Off.
			GameObject pipeSensor = At(origin, SupplyPipeSensor);
			KPrefabID pipeId = Is(pipeSensor, PipeSensorId) ? pipeSensor.GetComponent<KPrefabID>() : null;
			text.Append("define PIPE ").Append(pipeId == null ? 0 : pipeId.InstanceID).Append('\n');
			// Mod3: the nose's reserve
			// bridge, by id, whose Setting the program writes from the cabin's pressure; 0 before the He filter's stamp
			// laid it (LanderHeFilter.Configure then calls HeFilterLaid, which programs the chip again). A bridge stands on
			// the GasConduitConnection layer at its input cell, x + 1 laid (LanderHeFilter.Configure).
			int noseRoot = LanderDockFeed.RootFor(interior);
			int reserveCell = noseRoot == Grid.InvalidCell ? Grid.InvalidCell : Grid.OffsetCell(noseRoot,
				LanderHeFilter.ReserveBridgeAt.x + 1, LanderHeFilter.ReserveBridgeAt.y);
			GameObject reserve = Grid.IsValidCell(reserveCell)
				? Grid.Objects[reserveCell, (int)ObjectLayer.GasConduitConnection] : null;
			KPrefabID reserveId = reserve != null ? reserve.GetComponent<KPrefabID>() : null;
			text.Append("define RESERVE ").Append(reserveId == null ? 0 : reserveId.InstanceID).Append('\n');
			// The chip owns pressure switching; zero means absent and is skipped.
			GameObject splitter = At(origin, new Vector2I(6, 3));
			KPrefabID splitterId = Is(splitter, CO2SplitterConfig.Id) ? splitter.GetComponent<KPrefabID>() : null;
			text.Append("define SPLITTER ").Append(splitterId == null ? 0 : splitterId.InstanceID).Append('\n');
			text.Append("define DOCKFEED ").Append(LanderDockFeed.ValveId(interior)).Append('\n');
			foreach (GameObject part in first)
			{
				text.Append("push ").Append(part.GetComponent<KPrefabID>().InstanceID).Append('\n');
			}
			foreach (GameObject part in second)
			{
				text.Append("push ").Append(part.GetComponent<KPrefabID>().InstanceID).Append('\n');
			}
			text.Append(program);
			if (!BuildingSettings.Apply(housing, ProgramKey, text.ToString()))
			{
				return false;
			}
			LastShed1.Clear();
			LastShed1.AddRange(first);
			LastShed2.Clear();
			LastShed2.AddRange(second);
			Debug.Log("[Mod3DynamicPlanet] LANDER-SCRUBBER shed stage1=" + first.Count + " stage2=" + second.Count
				+ " supply=" + (supplyId == null ? "none" : "ActiveVent") + " pipe=" + (pipeId == null ? "none" : PipeSensorId)
				+ " reserve=" + (reserveId == null ? "none" : reserveId.PrefabID().Name) + " world=" + (interior == null ? -1 : interior.id));
			return true;
		}

		/// <summary>From <see cref="LanderHeFilter"/>: the He filter now stands, so the chip is given its id.</summary>
		internal static void HeFilterLaid(WorldContainer interior)
		{
			int origin = LanderAirlock.Origin(interior);
			if (origin >= 0)
			{
				Reprogram(interior, origin, Find(interior, origin, Housing, HousingId));
			}
		}

		private static GameObject AtNose(int root, Vector2I offset)
		{
			int cell = Grid.OffsetCell(root, offset.x, offset.y);
			return Grid.IsValidCell(cell) ? Grid.Objects[cell, (int)ObjectLayer.Building] : null;
		}

		private static void AddId(List<GameObject> into, GameObject go, string id)
		{
			if (Is(go, id) && go.GetComponent<KPrefabID>() != null && !into.Contains(go))
			{
				into.Add(go);
			}
		}

		internal static string Program()
		{
			using (System.IO.Stream stream = typeof(LanderScrubber).Assembly.GetManifestResourceStream(ProgramResource))
			{
				if (stream == null)
				{
					return null;
				}
				using (System.IO.StreamReader reader = new System.IO.StreamReader(stream))
				{
					return reader.ReadToEnd().Replace("\r", "");
				}
			}
		}

		/// <summary>The building on the Building layer at a template cell. A 3-wide building fills its
		/// three cells there, so its middle (template) cell finds it.</summary>
		internal static GameObject At(int origin, Vector2I offset)
		{
			return LanderAirlock.At(origin, offset);
		}

		/// <summary>
		/// A cabin building by id: at its template cell if it stands there, else the first in the interior's decks, bottom
		/// row first.
		/// Lander Gating's Lander Alloy copies count as their base id (PrefabAliases).
		/// </summary>
		internal static GameObject Find(WorldContainer interior, int origin, Vector2I offset, string id)
		{
			GameObject at = At(origin, offset);
			if (Is(at, id))
			{
				return at;
			}
			Clustercraft craft = interior == null ? null : interior.GetComponent<Clustercraft>();
			foreach (DeckInfo deck in RocketInteriors.GetDecks(craft))
			{
				for (int y = deck.Cells.yMin; y < deck.Cells.yMax; y++)
				{
					for (int x = deck.Cells.xMin; x < deck.Cells.xMax; x++)
					{
						int cell = Grid.XYToCell(x, y);
						GameObject go = Grid.IsValidCell(cell) ? Grid.Objects[cell, (int)ObjectLayer.Building] : null;
						if (Is(go, id))
						{
							return go;
						}
					}
				}
			}
			return null;
		}

		private static bool Is(GameObject go, string id)
		{
			KPrefabID pid = go == null ? null : go.GetComponent<KPrefabID>();
			string name = pid == null ? null : pid.PrefabID().Name;
			return name != null && (name == id || (PrefabAliases.TryGetBase(name, out string baseId) && baseId == id));
		}

		/// <summary>READ ONLY, for live.sh `call`: the reserve line in one string, also
		/// logged. Per tank: kg by species. Per vent (Mod 1 AirVentComponent): direction, both targets, port pressure,
		/// kg/s, kg released, its own cell's pressure, and what its pipe tile holds. Then the filler's store and the gas
		/// in every conduit of the world by element.</summary>
		public static string ReserveLine()
		{
			var sb = new System.Text.StringBuilder("RESERVE-LINE t=" + GameClock.Instance.GetTime().ToString("F0") + "s");
			ConduitFlow flow = Game.Instance.gasConduitFlow;
			foreach (BuildingComplete b in Components.BuildingCompletes.Items)
			{
				if (b == null || b.GetMyWorldId() != LastWorld) continue;
				Grid.CellToXY(Grid.PosToCell(b), out int x, out int y);
				string name = b.PrefabID().Name;
				foreach (Component c in b.GetComponents<Component>())
				{
					if (c == null) continue;
					string type = c.GetType().FullName;
					if (type.EndsWith(".Ic10HousingBuilding"))
					{
						// The chip's own error, "line 4: DeviceNotSet" when a socket reads null (off the data network).
						sb.AppendFormat(" | CHIP {0} ({1},{2}) err[{3}]", name, x, y, c.GetType().GetMethod("ErrorText").Invoke(c, null) ?? "none");
					}
					if (type == "Mod1ThermoFluid.GasMixtureTankComponent")
					{
						sb.AppendFormat(" | TANK {0} ({1},{2}) {3:F1} K:", name, x, y, (float)c.GetType().GetProperty("TemperatureK").GetValue(c, null));
						foreach (KeyValuePair<int, float> e in (KeyValuePair<int, float>[])c.GetType().GetMethod("Composition").Invoke(c, null))
						{
							sb.AppendFormat(" {0} {1:F2}kg", ElementLoader.elements[e.Key].id, e.Value);
						}
						Building tb = b.GetComponent<Building>();
						sb.Append(" out[").Append(Pipe(flow, tb.GetUtilityOutputCell())).Append("] in[").Append(Pipe(flow, tb.GetUtilityInputCell())).Append("]");
					}
					else if (type == "Mod1ThermoFluid.AirVentComponent")
					{
						Traverse tr = Traverse.Create(c);
						int cell = Grid.PosToCell(b);
						GasMixtureFacade.TryGetPressure(cell, out float cellPa);
						float cellKg = 0f, cellCo2 = 0f;
						foreach (GasMixtureFacade.GasComponent g in GasMixtureFacade.TryGetComposition(cell))
						{
							cellKg += g.MassKg;
							if (ElementLoader.elements[g.ElementIdx].id == SimHashes.CarbonDioxide) cellCo2 += g.MassKg;
						}
						Building vb = b.GetComponent<Building>();
						string dir = Member(tr, "Direction");
						int pipeCell = dir == "Outward" ? vb.GetUtilityInputCell() : vb.GetUtilityOutputCell();
						sb.AppendFormat(" | VENT {0} ({1},{2}) {3} ext {4} int {5} port {6} kg/s {7} released {8} cellPa {9:F0} co2 {11:F4} pipe[{10}]",
							name, x, y, dir, Member(tr, "externalPressurePa"), Member(tr, "internalPressurePa"),
							Member(tr, "portPressurePa"), Member(tr, "MeasuredKgPerSecond"), Member(tr, "ReleasedKg"), cellPa,
							Pipe(flow, pipeCell), cellKg > 0f ? cellCo2 / cellKg : 0f);
						// Capture probe: what the vent drew, by species.
						sb.Append(" drawn ").Append(Member(tr, "DrawnKg")).Append(" ledger[");
						int[] ledgerIdx = tr.Field("ledgerElementIdx").GetValue() as int[];
						float[] ledgerKg = tr.Field("ledgerKg").GetValue() as float[];
						for (int i = 0; ledgerIdx != null && ledgerKg != null && i < ledgerIdx.Length && i < ledgerKg.Length; i++)
						{
							if (ledgerIdx[i] < 0 || ledgerIdx[i] >= ElementLoader.elements.Count) continue;
							sb.AppendFormat(" {0} {1:F3}kg", ElementLoader.elements[ledgerIdx[i]].id, ledgerKg[i]);
						}
						sb.Append("] refused[");
						if (tr.Field("refusedTicksBySpecies").GetValue() is System.Collections.IDictionary refusedTicks)
						{
							foreach (System.Collections.DictionaryEntry e in refusedTicks)
							{
								sb.AppendFormat(" {0} {1}", ElementLoader.elements[(ushort)e.Key].id, e.Value);
							}
						}
						sb.Append("] turns[");
						if (tr.Field("turnStatsBySpecies").GetValue() is System.Collections.IDictionary turnStats)
						{
							foreach (System.Collections.DictionaryEntry e in turnStats)
							{
								float[] v = (float[])e.Value;
								sb.AppendFormat(" {0} n {1:F0} frac {2:F5} kg {3:F3} portPa {4:F0}", ElementLoader.elements[(ushort)e.Key].id,
									v[0], v[0] > 0f ? v[1] / v[0] : 0f, v[2], v[0] > 0f ? v[3] / v[0] : 0f);
							}
						}
						sb.Append("] zeroTicks ").Append(Member(tr, "zeroTransferTicks"));
					}
					else if (type == "Mod1ThermoFluid.CarbonScrubberComponent")
					{
						Traverse tr = Traverse.Create(c);
						sb.AppendFormat(" | SCRUBBER {0} ({1},{2}) scrubbed {3}kg passed {4}kg stops {5}",
							name, x, y, ((float)tr.Property("ScrubbedKg").GetValue()).ToString("F3"),
							((float)tr.Property("PassedKg").GetValue()).ToString("F1"), Member(tr, "StopCount"));
					}
				}
				if (name.Contains("GasBottler"))
				{
					Storage s = b.GetComponent<Storage>();
					sb.AppendFormat(" | FILLER ({0},{1}) {2:F1}kg", x, y, s != null ? s.MassStored() : -1f);
				}
			}
			WorldContainer world = ClusterManager.Instance.GetWorld(LastWorld);
			if (world != null)
			{
				var byElement = new Dictionary<SimHashes, float>();
				int tiles = 0;
				for (int y = world.WorldOffset.y; y < world.WorldOffset.y + world.WorldSize.y; y++)
				{
					for (int x = world.WorldOffset.x; x < world.WorldOffset.x + world.WorldSize.x; x++)
					{
						int cell = Grid.XYToCell(x, y);
						if (!flow.HasConduit(cell)) continue;
						tiles++;
						ConduitFlow.ConduitContents cc = flow.GetContents(cell);
						if (cc.mass <= 0f) continue;
						byElement.TryGetValue(cc.element, out float kg);
						byElement[cc.element] = kg + cc.mass;
					}
				}
				sb.Append(" | PIPES ").Append(tiles).Append(" tiles:");
				foreach (KeyValuePair<SimHashes, float> e in byElement)
				{
					sb.AppendFormat(" {0} {1:F1}kg", e.Key, e.Value);
				}
			}
			string line = sb.ToString();
			Debug.Log("[Mod3DynamicPlanet] " + line);
			return line;
		}

		/// <summary>Read-only probe (refactor plan step): for each of the cabin's 15 columns (template x -6..8, rows 0..2)
		/// the mean pressure, the mean gas mass and the mean CO2 mass a cell.</summary>
		public static string CabinColumns()
		{
			var sb = new System.Text.StringBuilder("CABIN-COLUMNS t=" + GameClock.Instance.GetTime().ToString("F0") + "s");
			WorldContainer world = ClusterManager.Instance.GetWorld(LastWorld);
			int origin = world == null ? -1 : LanderAirlock.Origin(world);
			if (origin < 0) return sb.Append(" no cabin").ToString();
			Grid.CellToXY(origin, out int ox, out int oy);
			for (int dx = -6; dx <= 8; dx++)
			{
				float pa = 0f, co2 = 0f, kg = 0f;
				int n = 0;
				for (int dy = 0; dy <= 2; dy++)
				{
					int cell = Grid.XYToCell(ox + dx, oy + dy);
					if (!GasMixtureFacade.TryGetPressure(cell, out float cellPa)) continue;
					n++;
					pa += cellPa;
					foreach (GasMixtureFacade.GasComponent g in GasMixtureFacade.TryGetComposition(cell))
					{
						kg += g.MassKg;
						if (ElementLoader.elements[g.ElementIdx].id == SimHashes.CarbonDioxide) co2 += g.MassKg;
					}
				}
				if (n == 0) { sb.AppendFormat(" | x{0} none", ox + dx); continue; }
				sb.AppendFormat(" | x{0} n{1} {2:F1}kPa kg {3:F4} co2kg {4:F5}", ox + dx, n, pa / n / 1000f, kg / n, co2 / n);
			}
			string line = sb.ToString();
			Debug.Log("[Mod3DynamicPlanet] " + line);
			return line;
		}

		private static string Pipe(ConduitFlow flow, int cell)
		{
			if (!Grid.IsValidCell(cell) || !flow.HasConduit(cell)) return "no pipe";
			ConduitFlow.ConduitContents c = flow.GetContents(cell);
			Grid.CellToXY(cell, out int x, out int y);
			return "(" + x + "," + y + ") " + c.element + " " + c.mass.ToString("F2") + "kg";
		}

		private static string Member(Traverse tr, string name)
		{
			Traverse m = tr.Field(name).FieldExists() ? tr.Field(name) : tr.Property(name);
			object v = m.GetValue();
			return v is float f ? f.ToString("F1") : v == null ? "?" : v.ToString();
		}

		internal static bool SetDataValue(GameObject building, string logicType, double value)
		{
			if (building == null)
			{
				return false;
			}
			var map = new DataDeviceMap();
			DataDevices.Describe(building, map);
			DataDeviceValue last = null;
			foreach (DataDeviceValue v in map.Values)
			{
				if (v.LogicType == logicType && v.Write != null)
				{
					last = v;
				}
			}
			if (last == null)
			{
				return false;
			}
			last.Write(value);
			return true;
		}

		private static int Link(GameObject housing, string socket, GameObject target, List<string> missing)
		{
			if (housing != null && target != null && BuildingSettings.Link(housing, socket, target))
			{
				return 1;
			}
			missing.Add(socket);
			return 0;
		}
	}
}
