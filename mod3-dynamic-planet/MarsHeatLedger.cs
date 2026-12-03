using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using OniFramework;
using UnityEngine;

namespace Mod3DynamicPlanet
{
	/// <summary>
	/// HEAT LEDGER, of the heat-management scope. Read-only: it changes no heat, mass or behaviour.
	///
	/// The question: in run the lander cabin froze to 232-268 K and the crew died of frigid air
	/// (AirPhysiology). Which path took the heat? The ledger books the cabin world's energy once per notices
	/// pass (MarsNotices.Tick, 1 s of game time) and splits the change into the paths it can see:
	///
	/// E every cell of the interior world (gas per species through GasMixtureFacade, else the vanilla cell),
	/// every building's PrimaryElement, every Pickupable (stored items too) and every Mod 1 gas tank's
	/// contents, all as kg x shc x T in kJ (ONI's shc is kJ/kg/K, so the product is kJ).
	/// DOOR ExteriorDoorAir.KJIn - KJOut: the gas each hatch opening traded, at the temperature it left with.
	/// POWER sum of draw x PowerHeat.RatioFor(prefab) + BiasFor(prefab) over the world's EnergyConsumers. The
	/// probe re-enumerates the buildings itself, so this is the probe's view, not the rule's
	/// (PowerHeat.LastSweepKilowatts is global and is reported beside it for comparison).
	/// CARRY Pickupables (stored items and duplicants too) that crossed the world edge since the last pass, per
	/// instance: one seen here last pass and now alive in another world takes its last kJ out, one seen in
	/// another world last pass and now here brings its kJ in. An instance destroyed in between (eaten, merged into a stack, built into something) is not carry.
	/// REST dE - DOOR - POWER - CARRY: body heat, conduction through the world edge, rounding. If REST is large and
	/// negative the cabin loses heat by a path this ledger does not see, and that is the answer too.
	///
	/// Inside the world it also books the airlock: the chamber's six gas cells (LanderAirlock.Chamber) and the Mod 1
	/// tanks, so a chamber refill from a cold nose tank shows as the tank's kJ falling while the chamber's
	/// rises at the tank's temperature.
	///
	/// Live reads (LiveChannel): <c>Mod3DynamicPlanet.MarsHeatLedger.Report</c> (totals + the last row),
	/// <c>Rows</c> (one row per 15 s of game time, the last 40), <c>Map</c> (cabin temperature map, taken every
	/// quarter cycle, the last 8).
	/// </summary>
	public static class MarsHeatLedger
	{
		private const float RowSeconds = 15f;
		private const int MaxRows = 40;
		private const int MaxMaps = 8;

		private static Game lastGame;
		private static int worldId = -1;
		private static bool primed;
		private static double lastE;
		private static double lastDoorKJ;
		private static double passCarry;
		private static double sumCarry;
		private static double rowCarry;
		/// <summary>Door mass jumps this pass and this row (kJ): see PartsKJ. Each door's last held state, by instance id.</summary>
		private static double passJump;
		private static double rowJump;
		private static Dictionary<int, bool> doorHeld = new Dictionary<int, bool>();
		// Door heat probe. For ProbePasses one-second passes after a door changes state, log the body, door
		// cells, adjacent cells and simulation energy-ledger deltas. This resolves transfers that the normal
		// 15-second ledger interval can hide.
		private const int ProbePasses = 20;
		private static int probeLeft;
		private static BuildingComplete probeDoor;
		private static bool probeHaveSnap;
		private static OniFramework.EnergyLedgerFacade.Snapshot probeSnap;
		/// <summary>Each Pickupable's world and, when in the cabin world, its kJ, by instance id, as of the last pass.</summary>
		private static Dictionary<int, KeyValuePair<int, double>> seen = new Dictionary<int, KeyValuePair<int, double>>();
		private static Dictionary<int, KeyValuePair<int, double>> seenNext = new Dictionary<int, KeyValuePair<int, double>>();
		private static double sumDE;
		private static double sumDoor;
		private static double sumPower;
		private static double rowDE;
		private static double rowDoor;
		private static double rowPower;
		// Global (all worlds) radiation outflows from the SimDLL energy ledger, per row: diagnostic only, not in rest
		// .
		private static double rowRadB, rowRadC, lastRadB = double.NaN, lastRadC = double.NaN;
		// Split cell-energy changes by phase and list the prefab groups whose energy changed most since the
		// previous row. Buildings use prefab names; loose objects use the item prefix. This separates room-air
		// warming from heat transferred into other solids.
		private static readonly Dictionary<string, double> passPrefabKJ = new Dictionary<string, double>();
		private static Dictionary<string, double> rowStartPrefabKJ = new Dictionary<string, double>();
		private static double passSolidKJ, passLiquidKJ, passGasKJ;
		private static double rowStartSolidKJ, rowStartLiquidKJ, rowStartGasKJ;
		private const int TopPrefabs = 6;
		// Book energy as mass times specific heat times temperature. Consumed or removed mass takes energy out of
		// the world's accounting even without a temperature change. Report mass changes for solid, liquid and gas
		// cells, building parts and tanks, plus the TopCells energy changes, to distinguish mass loss from
		// cooling.
		private static double passSolidKg, passLiquidKg, passGasKg, passPartsKg, passTanksKg;
		private static double rowStartSolidKg, rowStartLiquidKg, rowStartGasKg, rowStartPartsKg, rowStartTanksKg;
		private struct CellRec
		{
			public double KJ;
			public float Kg;
			public float K;
			public char Phase;
			public string Element;
		}
		private static Dictionary<int, CellRec> passCells = new Dictionary<int, CellRec>();
		private static Dictionary<int, CellRec> rowStartCells = new Dictionary<int, CellRec>();
		private const int TopCells = 3;
		// Avoid counting a solid occupier's mass both as a grid cell and as a building body. Closed doors place
		// their element into cells and restore Vacuum when opened. Tile occupiers similarly place their mass into
		// the grid. Also report TopBuckets global simulation energy changes, TopElements solid changes and the
		// out-of-world border ring: conduction can cross world bounds, so the neighbouring cells can exchange
		// heat with this world.
		private static readonly HashSet<int> ringCells = new HashSet<int>();
		private static double passRingKJ, rowStartRingKJ;
		private static float passRingK;
		private static string passRingElements = "-";
		// Per door: PrimaryElement kg and K, then per placement cell the element, raw Grid.Mass, the gas-mixture kg and
		// room ownership (Mod3 0.5.76: run 10's closed insulated-door cells read 2.4 kg against a 401 kg/cell PE).
		private static readonly System.Text.StringBuilder passDoors = new System.Text.StringBuilder();
		private static object passSnap, rowStartSnap;
		private const int TopBuckets = 6;
		private const int TopElements = 3;
		private static float rowAge;
		private static float seconds;
		private static int lastQuarter = -1;
		private static string lastRow = "none";
		private static readonly List<string> rows = new List<string>();
		private static readonly List<string> maps = new List<string>();
		private static readonly List<int> chamber = new List<int>();

		/// <summary>Called by <see cref="MarsNotices"/> each pass with the cabin world and its flooded air cells.</summary>
		internal static void Pass(WorldContainer interior, List<int> cabinCells, float dt)
		{
			if (Game.Instance != lastGame || interior == null || interior.id != worldId)
			{
				lastGame = Game.Instance;
				worldId = interior == null ? -1 : interior.id;
				primed = false;
				sumDE = sumDoor = sumPower = sumCarry = 0;
				rowDE = rowDoor = rowPower = rowCarry = rowRadB = rowRadC = rowJump = 0;
				lastRadB = lastRadC = double.NaN;
				seen.Clear();
				doorHeld.Clear();
				probeLeft = 0;
				probeDoor = null;
				probeHaveSnap = false;
				rowAge = seconds = 0f;
				lastQuarter = -1;
				rows.Clear();
				maps.Clear();
				chamber.Clear();
				if (interior == null)
				{
					return;
				}
				int origin = LanderAirlock.Origin(interior);
				if (origin >= 0)
				{
					foreach (Vector2I o in LanderAirlock.Chamber)
					{
						int cell = Grid.OffsetCell(origin, o.x, o.y);
						if (Grid.IsValidCell(cell))
						{
							chamber.Add(cell);
						}
					}
				}
			}
			double cellsKJ = CellsKJ(interior);
			double tanksKJ;
			float tankK;
			double partsKJ = PartsKJ(interior, out tanksKJ, out tankK);
			double powerKW = PowerKW(interior);
			double e = cellsKJ + partsKJ + tanksKJ;
			double door = ExteriorDoorAir.KJIn - ExteriorDoorAir.KJOut;
			if (!primed)
			{
				primed = true;
				lastE = e;
				lastDoorKJ = door;
				SnapshotRowStart();
				return;
			}
			double dE = e - lastE;
			double dDoor = door - lastDoorKJ;
			double dPower = powerKW * dt;
			lastE = e;
			lastDoorKJ = door;
			seconds += dt;
			sumDE += dE;
			sumDoor += dDoor;
			sumPower += dPower;
			sumCarry += passCarry;
			rowCarry += passCarry;
			rowJump += passJump;
			rowDE += dE;
			rowDoor += dDoor;
			rowPower += dPower;
			rowAge += dt;
			if (OniFramework.EnergyLedgerFacade.TryRead(out OniFramework.EnergyLedgerFacade.Snapshot snap))
			{
				if (!double.IsNaN(lastRadB))
				{
					rowRadB += snap.RadiatedKJ - lastRadB;
					rowRadC += snap.CellRadiatedKJ - lastRadC;
				}
				lastRadB = snap.RadiatedKJ;
				lastRadC = snap.CellRadiatedKJ;
				passSnap = snap;
			}
			Probe(dE, cellsKJ, partsKJ);
			if (rowAge >= RowSeconds)
			{
				float airK, chamberK;
				double airKJ = AirKJ(cabinCells, out airK);
				double chamberKJ = AirKJ(chamber, out chamberK);
				lastRow = string.Format(System.Globalization.CultureInfo.InvariantCulture,
					"t={0:F2}cy dt={1:F0}s dE={2:F1} door={3:F1} power={4:F1} carry={18:F1} jump={21:F1} rest={5:F1} kJ | E={6:F0} cells={7:F0} parts={8:F0} "
					+ "tanks={9:F0} kJ tankK={10:F1} | air {11:F0} kJ {12:F1} K, chamber {13:F0} kJ {14:F1} K | draw {15:F3} kW "
					+ "(rule global {16:F3} kW) dupes={17} | global radB={19:F1} radC={20:F1} kJ",
					GameClock.Instance.GetTimeInCycles(), rowAge, rowDE, rowDoor, rowPower, rowDE - rowDoor - rowPower - rowCarry - rowJump, e, cellsKJ,
					partsKJ, tanksKJ, tankK, airKJ, airK, chamberKJ, chamberK, powerKW, PowerHeat.LastSweepKilowatts,
					Dupes(interior), rowCarry, rowRadB, rowRadC, rowJump) + Split();
				SnapshotRowStart();
				rows.Add(lastRow);
				if (rows.Count > MaxRows)
				{
					rows.RemoveAt(0);
				}
				rowDE = rowDoor = rowPower = rowCarry = rowRadB = rowRadC = rowJump = 0;
				rowAge = 0f;
			}
			int quarter = Mathf.FloorToInt(GameClock.Instance.GetTimeInCycles() * 4f);
			if (quarter != lastQuarter)
			{
				lastQuarter = quarter;
				maps.Add(TemperatureMap(cabinCells));
				if (maps.Count > MaxMaps)
				{
					maps.RemoveAt(0);
				}
			}
		}

		/// <summary>This row's cell change by phase and the <see cref="TopPrefabs"/> prefabs whose kJ moved most.</summary>
		private static string Split()
		{
			var moved = new List<KeyValuePair<string, double>>();
			foreach (KeyValuePair<string, double> now in passPrefabKJ)
			{
				rowStartPrefabKJ.TryGetValue(now.Key, out double was);
				moved.Add(new KeyValuePair<string, double>(now.Key, now.Value - was));
			}
			foreach (KeyValuePair<string, double> was in rowStartPrefabKJ)
			{
				if (!passPrefabKJ.ContainsKey(was.Key))
				{
					moved.Add(new KeyValuePair<string, double>(was.Key, -was.Value));
				}
			}
			moved.Sort((a, b) => Math.Abs(b.Value).CompareTo(Math.Abs(a.Value)));
			var sb = new StringBuilder();
			sb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture,
				" | dCells solid={0:F1} liquid={1:F1} gas={2:F1} kJ | dParts",
				passSolidKJ - rowStartSolidKJ, passLiquidKJ - rowStartLiquidKJ, passGasKJ - rowStartGasKJ);
			for (int i = 0; i < moved.Count && i < TopPrefabs; i++)
			{
				sb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, " {0}={1:F1}", moved[i].Key, moved[i].Value);
			}
			sb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture,
				" | dKg solid={0:F2} liquid={1:F2} gas={2:F2} parts={3:F2} tanks={4:F2}",
				passSolidKg - rowStartSolidKg, passLiquidKg - rowStartLiquidKg, passGasKg - rowStartGasKg,
				passPartsKg - rowStartPartsKg, passTanksKg - rowStartTanksKg);
			var cells = new List<KeyValuePair<int, double>>();
			foreach (KeyValuePair<int, CellRec> now in passCells)
			{
				rowStartCells.TryGetValue(now.Key, out CellRec was);
				cells.Add(new KeyValuePair<int, double>(now.Key, now.Value.KJ - was.KJ));
			}
			cells.Sort((a, b) => Math.Abs(b.Value).CompareTo(Math.Abs(a.Value)));
			sb.Append(" | dCell");
			for (int i = 0; i < cells.Count && i < TopCells; i++)
			{
				int cell = cells[i].Key;
				Grid.CellToXY(cell, out int x, out int y);
				CellRec now = passCells[cell];
				bool had = rowStartCells.TryGetValue(cell, out CellRec was);
				sb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture,
					" {0},{1}={2:F1} [{3}{4} {5:F1}kg {6:F1}K -> {7}{8} {9:F1}kg {10:F1}K]",
					x, y, cells[i].Value,
					had ? was.Phase : '?', had ? was.Element : "-", had ? was.Kg : 0f, had ? was.K : 0f,
					now.Phase, now.Element, now.Kg, now.K);
			}
			var byElement = new Dictionary<string, double>();
			foreach (KeyValuePair<int, CellRec> now in passCells)
			{
				if (now.Value.Phase == 's')
				{
					byElement.TryGetValue(now.Value.Element, out double sum);
					byElement[now.Value.Element] = sum + now.Value.KJ;
				}
			}
			foreach (KeyValuePair<int, CellRec> was in rowStartCells)
			{
				if (was.Value.Phase == 's')
				{
					byElement.TryGetValue(was.Value.Element, out double sum);
					byElement[was.Value.Element] = sum - was.Value.KJ;
				}
			}
			var elements = new List<KeyValuePair<string, double>>(byElement);
			elements.Sort((a, b) => Math.Abs(b.Value).CompareTo(Math.Abs(a.Value)));
			sb.Append(" | dSolidElem");
			for (int i = 0; i < elements.Count && i < TopElements; i++)
			{
				sb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, " {0}={1:F1}", elements[i].Key, elements[i].Value);
			}
			sb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, " | ring n={0} dkJ={1:F1} K={2:F1} elem={3}",
				ringCells.Count, passRingKJ - rowStartRingKJ, passRingK, passRingElements);
			sb.Append(" | doors").Append(passDoors.Length == 0 ? " -" : passDoors.ToString());
			sb.Append(" | dSim");
			if (passSnap != null && rowStartSnap != null)
			{
				var buckets = new List<KeyValuePair<string, double>>();
				foreach (FieldInfo f in passSnap.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
				{
					if (f.FieldType == typeof(double) && f.Name.EndsWith("KJ", StringComparison.Ordinal))
					{
						buckets.Add(new KeyValuePair<string, double>(f.Name, (double)f.GetValue(passSnap) - (double)f.GetValue(rowStartSnap)));
					}
				}
				buckets.Sort((a, b) => Math.Abs(b.Value).CompareTo(Math.Abs(a.Value)));
				for (int i = 0; i < buckets.Count && i < TopBuckets; i++)
				{
					sb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, " {0}={1:F1}", buckets[i].Key, buckets[i].Value);
				}
			}
			else
			{
				sb.Append(" none");
			}
			return sb.ToString();
		}

		private static void SnapshotRowStart()
		{
			rowStartSolidKJ = passSolidKJ;
			rowStartLiquidKJ = passLiquidKJ;
			rowStartGasKJ = passGasKJ;
			rowStartPrefabKJ = new Dictionary<string, double>(passPrefabKJ);
			rowStartSolidKg = passSolidKg;
			rowStartLiquidKg = passLiquidKg;
			rowStartGasKg = passGasKg;
			rowStartPartsKg = passPartsKg;
			rowStartTanksKg = passTanksKg;
			rowStartCells = new Dictionary<int, CellRec>(passCells);
			rowStartSnap = passSnap;
			rowStartRingKJ = passRingKJ;
		}

		private static void AddPrefab(string key, double kj)
		{
			passPrefabKJ.TryGetValue(key, out double sum);
			passPrefabKJ[key] = sum + kj;
		}

		/// <summary>Totals since the ledger primed, then the last 15 s row.</summary>
		public static string Report()
		{
			return string.Format(System.Globalization.CultureInfo.InvariantCulture,
				"world={0} over {1:F0}s: dE={2:F1} door={3:F1} power={4:F1} carry={10:F1} rest={5:F1} kJ = {11:F3} kW (doorKg in {6:F2} out {7:F2}, "
				+ "openings {8}) | last: {9}",
				worldId, seconds, sumDE, sumDoor, sumPower, sumDE - sumDoor - sumPower - sumCarry, ExteriorDoorAir.KgIn,
				ExteriorDoorAir.KgOut, ExteriorDoorAir.Openings, lastRow, sumCarry,
				seconds > 0 ? (sumDE - sumDoor - sumPower - sumCarry) / seconds : 0.0);
		}

		/// <summary>The last <see cref="MaxRows"/> rows, newest last, joined by " || ".</summary>
		public static string Rows()
		{
			return rows.Count == 0 ? "none" : string.Join(" || ", rows.ToArray());
		}

		/// <summary>The last <see cref="MaxMaps"/> quarter-cycle cabin temperature maps, joined by " || ".</summary>
		public static string Map()
		{
			return maps.Count == 0 ? "none" : string.Join(" || ", maps.ToArray());
		}

		private static string TemperatureMap(List<int> cells)
		{
			var sb = new StringBuilder("t=" + GameClock.Instance.GetTimeInCycles().ToString("F2") + "cy");
			foreach (int cell in cells)
			{
				int x, y;
				Grid.CellToXY(cell, out x, out y);
				sb.Append(' ').Append(x).Append(',').Append(y).Append(':').Append(Grid.Temperature[cell].ToString("F0"));
			}
			return sb.ToString();
		}

		/// <summary>Every cell of the world, solids included (a Tile is a cell's mass), as kg x shc x T.</summary>
		private static double CellsKJ(WorldContainer world)
		{
			double kj = 0;
			passSolidKJ = passLiquidKJ = passGasKJ = 0;
			passSolidKg = passLiquidKg = passGasKg = 0;
			passCells.Clear();
			ringCells.Clear();
			int x0 = (int)world.minimumBounds.x, y0 = (int)world.minimumBounds.y;
			int x1 = (int)world.maximumBounds.x, y1 = (int)world.maximumBounds.y;
			for (int y = y0; y <= y1; y++)
			{
				for (int x = x0; x <= x1; x++)
				{
					int cell = Grid.XYToCell(x, y);
					if (Grid.IsValidCell(cell) && Grid.WorldIdx[cell] == world.id)
					{
						double c = CellKJ(cell, out float kg);
						kj += c;
						Element el = Grid.Element[cell];
						char phase;
						if (GasMixtureFacade.IsRoomOwned(cell) || el == null || el.IsGas || el.IsVacuum)
						{
							passGasKJ += c;
							passGasKg += kg;
							phase = 'g';
						}
						else if (el.IsLiquid)
						{
							passLiquidKJ += c;
							passLiquidKg += kg;
							phase = 'l';
						}
						else
						{
							passSolidKJ += c;
							passSolidKg += kg;
							phase = 's';
						}
						passCells[cell] = new CellRec
						{
							KJ = c, Kg = kg, K = Grid.Temperature[cell], Phase = phase,
							Element = el == null ? "null" : el.id.ToString(),
						};
						AddRing(Grid.CellLeft(cell), world.id);
						AddRing(Grid.CellRight(cell), world.id);
						AddRing(Grid.CellAbove(cell), world.id);
						AddRing(Grid.CellBelow(cell), world.id);
					}
				}
			}
			passRingKJ = 0;
			double ringK = 0;
			var names = new SortedDictionary<string, int>();
			foreach (int r in ringCells)
			{
				passRingKJ += CellKJ(r);
				ringK += Grid.Temperature[r];
				Element el = Grid.Element[r];
				string name = el == null ? "null" : el.id.ToString();
				names.TryGetValue(name, out int n);
				names[name] = n + 1;
			}
			passRingK = ringCells.Count == 0 ? 0f : (float)(ringK / ringCells.Count);
			var sbNames = new StringBuilder();
			foreach (KeyValuePair<string, int> e in names)
			{
				sbNames.Append(sbNames.Length == 0 ? "" : ",").Append(e.Key).Append('x').Append(e.Value);
			}
			passRingElements = sbNames.Length == 0 ? "-" : sbNames.ToString();
			return kj;
		}

		/// <summary>Adds a cell outside the world that touches it to the border ring.</summary>
		private static void AddRing(int cell, int worldId)
		{
			if (Grid.IsValidCell(cell) && Grid.WorldIdx[cell] != worldId)
			{
				ringCells.Add(cell);
			}
		}

		private static double CellKJ(int cell)
		{
			return CellKJ(cell, out float _);
		}

		/// <summary>A cell's kJ and kg. A promoted cell's Grid.Temperature is the mixture's shared temperature: the cell is
		/// one Vacuum phase whose temperature field the mixture keeps (SimDLL gas_rooms.h:709), and the projection
		/// publishes a single phase's own temperature (projection.h:231).</summary>
		private static double CellKJ(int cell, out float kg)
		{
			float t = Grid.Temperature[cell];
			double kj = 0;
			kg = 0f;
			bool mixture = false;
			// A solid cell is booked from the grid, never from a mixture composition (Mod3 0.5.77): run 11's door probe
			// showed closed door and hatch cells holding 401 kg / 200 kg solid in Grid.Mass while TryGetComposition still
			// returned 0.6-2.2 kg of gas for them (owned=0), so CellKJ booked the gas and lost the door's 114-222 MJ.
			Element solidEl = Grid.Element[cell];
			if (solidEl != null && solidEl.IsSolid)
			{
				kg = Grid.Mass[cell];
				return (double)Grid.Mass[cell] * solidEl.specificHeatCapacity * t;
			}
			foreach (GasMixtureFacade.GasComponent g in GasMixtureFacade.TryGetComposition(cell))
			{
				mixture = true;
				kg += g.MassKg;
				kj += (double)g.MassKg * ElementLoader.elements[g.ElementIdx].specificHeatCapacity * t;
			}
			if (!mixture)
			{
				Element el = Grid.Element[cell];
				kg = el == null ? 0f : Grid.Mass[cell];
				kj = el == null ? 0 : (double)Grid.Mass[cell] * el.specificHeatCapacity * t;
			}
			return kj;
		}

		/// <summary>Gas cells of a set (the cabin air or the chamber): kJ, and the mass-weighted temperature.</summary>
		private static double AirKJ(List<int> cells, out float meanK)
		{
			double kj = 0, kgK = 0, kg = 0;
			foreach (int cell in cells)
			{
				if (Grid.Solid[cell])
				{
					continue;
				}
				kj += CellKJ(cell);
				float m = Grid.Mass[cell];
				kg += m;
				kgK += m * Grid.Temperature[cell];
			}
			meanK = kg > 0 ? (float)(kgK / kg) : 0f;
			return kj;
		}

		/// <summary>
		/// Books buildings and Pickupables in the world, including Mod 1 gas-tank contents read through
		/// reflection. Closed door cells carry the door's thermal state; its PrimaryElement temperature can remain
		/// stale until the door opens. Count those cells while closed and count the door body only while none of
		/// its cells holds the door element. This avoids duplicate mass and energy.
		/// </summary>
		private static void Probe(double dE, double cellsKJ, double partsKJ)
		{
			bool have = OniFramework.EnergyLedgerFacade.TryRead(out OniFramework.EnergyLedgerFacade.Snapshot snap);
			if (probeLeft > 0 && probeDoor != null)
			{
				probeLeft--;
				System.Globalization.CultureInfo ic = System.Globalization.CultureInfo.InvariantCulture;
				PrimaryElement ppe = probeDoor.GetComponent<PrimaryElement>();
				System.Text.StringBuilder sb = new System.Text.StringBuilder();
				sb.AppendFormat(ic, "[MarsLedgerProbe] t={0:F1}s {1} left={2} dE={3:F1} cells={4:F0} parts={5:F0} jump={6:F1} pe={7:F1}kg/{8:F2}K |",
					GameClock.Instance.GetTime(), probeDoor.PrefabID().Name, probeLeft, dE, cellsKJ, partsKJ, passJump,
					ppe == null ? 0f : ppe.Mass, ppe == null ? 0f : ppe.Temperature);
				foreach (int cell in probeDoor.PlacementCells)
				{
					for (int dx = -1; dx <= 1; dx++)
					{
						int c = Grid.OffsetCell(cell, dx, 0);
						if (!Grid.IsValidCell(c))
						{
							continue;
						}
						float mixKg = 0f;
						foreach (GasMixtureFacade.GasComponent g in GasMixtureFacade.TryGetComposition(c))
						{
							mixKg += g.MassKg;
						}
						Grid.CellToXY(c, out int cx, out int cy);
						sb.AppendFormat(ic, " [{0},{1} {2} {3:F2}kg/{4:F2}K mix={5:F2} own={6} kJ={7:F1}]", cx, cy,
							Grid.Element[c] == null ? "-" : Grid.Element[c].id.ToString(), Grid.Mass[c], Grid.Temperature[c], mixKg,
							GasMixtureFacade.IsRoomOwned(c) ? 1 : 0, CellKJ(c));
					}
				}
				if (have && probeHaveSnap)
				{
					sb.AppendFormat(ic, " | sim dBX={0:F1} dBMsg={1:F1} dCMsg={2:F1} dCMod={3:F1} dClr={4:F1} dDisp={5:F1} dClamp={6:F1} dCons={7:F1} dEmit={8:F1} dPhase={9:F1} dGrid={10:F1} dBld={11:F1}",
						snap.BuildingExchangeKJ - probeSnap.BuildingExchangeKJ, snap.BuildingEnergyMsgKJ - probeSnap.BuildingEnergyMsgKJ,
						snap.CellEnergyMsgKJ - probeSnap.CellEnergyMsgKJ, snap.CellModifiedKJ - probeSnap.CellModifiedKJ,
						snap.ClearedKJ - probeSnap.ClearedKJ, snap.DisplacedKJ - probeSnap.DisplacedKJ,
						snap.ConductionClampKJ - probeSnap.ConductionClampKJ, snap.ConsumedEnergyKJ - probeSnap.ConsumedEnergyKJ,
						snap.EmittedEnergyKJ - probeSnap.EmittedEnergyKJ, snap.PhaseChangeKJ - probeSnap.PhaseChangeKJ,
						snap.GridKJ - probeSnap.GridKJ, snap.BuildingsKJ - probeSnap.BuildingsKJ);
				}
				Debug.Log(sb.ToString());
			}
			if (have)
			{
				probeSnap = snap;
				probeHaveSnap = true;
			}
		}

		private static bool DoorHeldInCells(BuildingComplete b, PrimaryElement pe, out bool isDoor)
		{
			isDoor = pe != null && b.GetComponent<Door>() != null;
			if (!isDoor)
			{
				return false;
			}
			passDoors.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, " {0} pe={1:F1}kg/{2:F1}K", b.PrefabID().Name, pe.Mass, pe.Temperature);
			foreach (int cell in b.PlacementCells)
			{
				if (!Grid.IsValidCell(cell))
				{
					continue;
				}
				float mixKg = 0f;
				foreach (GasMixtureFacade.GasComponent g in GasMixtureFacade.TryGetComposition(cell))
				{
					mixKg += g.MassKg;
				}
				Grid.CellToXY(cell, out int cx, out int cy);
				passDoors.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, " [{0},{1} {2} grid={3:F1}kg/{4:F1}K mix={5:F1}kg owned={6}]",
					cx, cy, Grid.Element[cell] == null ? "-" : Grid.Element[cell].id.ToString(), Grid.Mass[cell], Grid.Temperature[cell], mixKg,
					GasMixtureFacade.IsRoomOwned(cell) ? 1 : 0);
			}
			foreach (int cell in b.PlacementCells)
			{
				if (Grid.IsValidCell(cell) && Grid.Element[cell] != null && Grid.Element[cell].id == pe.ElementID)
				{
					return true;
				}
			}
			return false;
		}

		private static double PartsKJ(WorldContainer world, out double tanksKJ, out float coldestTankK)
		{
			double kj = 0;
			tanksKJ = 0;
			coldestTankK = 0f;
			passPrefabKJ.Clear();
			passDoors.Length = 0;
			passPartsKg = passTanksKg = 0;
			passJump = 0;
			foreach (BuildingComplete b in Components.BuildingCompletes.Items)
			{
				if (b == null || b.GetMyWorldId() != world.id)
				{
					continue;
				}
				PrimaryElement pe = b.GetComponent<PrimaryElement>();
				SimCellOccupier occupier = b.GetComponent<SimCellOccupier>();
				// Building-body heat exchange uses Def.MassForTemperatureModification rather than PrimaryElement.Mass.
				// BuildingTemplates normally scales construction mass by 0.2 for thermal behavior. Use the thermal mass
				// for energy accounting to match simulation exchange; use the full PrimaryElement mass for the reported
				// mass delta.
				bool held = DoorHeldInCells(b, pe, out bool isDoor);
				double bodyKg = b.Def != null ? b.Def.MassForTemperatureModification : (pe != null ? pe.Mass : 0f);
				if (isDoor && pe.Element != null)
				{
					// A door's mass jump: closing writes pe.Mass of solid into its cells at PE temperature (Door)
					// while the body held bodyKg; opening digs pe.Mass out and hands the body bodyKg at the cells' mean
					// (Door). Each flip moves (pe.Mass - bodyKg) x c x T in or out of the world with no sim
					// exchange behind it: vanilla's own door, booked here as jump= rather than left in rest.
					int id = b.GetInstanceID();
					if (doorHeld.TryGetValue(id, out bool wasHeld) && wasHeld != held)
					{
						double j = ((double)pe.Mass - bodyKg) * pe.Element.specificHeatCapacity * pe.Temperature;
						passJump += held ? j : -j;
						probeDoor = b;
						probeLeft = ProbePasses;
					}
					doorHeld[id] = held;
				}
				if (pe != null && pe.Element != null && (occupier == null || !occupier.doReplaceElement) && !held)
				{
					double bk = bodyKg * pe.Element.specificHeatCapacity * pe.Temperature;
					kj += bk;
					passPartsKg += pe.Mass;
					AddPrefab(b.PrefabID().Name, bk);
				}
				foreach (KMonoBehaviour c in b.GetComponents<KMonoBehaviour>())
				{
					if (c.GetType().FullName != "Mod1ThermoFluid.GasMixtureTankComponent")
					{
						continue;
					}
					float k = (float)c.GetType().GetProperty("TemperatureK").GetValue(c, null);
					foreach (KeyValuePair<int, float> e in (KeyValuePair<int, float>[])c.GetType().GetMethod("Composition").Invoke(c, null))
					{
						tanksKJ += (double)e.Value * ElementLoader.elements[e.Key].specificHeatCapacity * k;
						passTanksKg += e.Value;
					}
					if (coldestTankK == 0f || k < coldestTankK)
					{
						coldestTankK = k;
					}
				}
			}
			passCarry = 0;
			seenNext.Clear();
			foreach (Pickupable p in Components.Pickupables.Items)
			{
				if (p == null)
				{
					continue;
				}
				int w = p.GetMyWorldId();
				double pk = 0;
				if (w == world.id)
				{
					PrimaryElement pe = p.GetComponent<PrimaryElement>();
					if (pe != null && pe.Element != null)
					{
						pk = (double)pe.Mass * pe.Element.specificHeatCapacity * pe.Temperature;
						passPartsKg += pe.Mass;
					}
					kj += pk;
					AddPrefab("item:" + p.PrefabID().Name, pk);
				}
				int id = p.GetInstanceID();
				if (seen.TryGetValue(id, out KeyValuePair<int, double> was))
				{
					if (was.Key == world.id && w != world.id)
					{
						passCarry -= was.Value;
					}
					else if (was.Key != world.id && w == world.id)
					{
						passCarry += pk;
					}
				}
				seenNext[id] = new KeyValuePair<int, double>(w, pk);
			}
			Dictionary<int, KeyValuePair<int, double>> swap = seen;
			seen = seenNext;
			seenNext = swap;
			return kj;
		}

		/// <summary>The heat PowerHeat adds in this world, in kW, by the rule's own ratio and bias per prefab.</summary>
		private static double PowerKW(WorldContainer world)
		{
			double kw = 0;
			foreach (BuildingComplete b in Components.BuildingCompletes.Items)
			{
				if (b == null || b.GetMyWorldId() != world.id)
				{
					continue;
				}
				// As the rule does (PowerHeat): the bias counts with or without a consumer.
				string id = b.PrefabID().Name;
				kw += PowerHeat.BiasFor(id);
				EnergyConsumer ec = b.GetComponent<EnergyConsumer>();
				if (ec != null)
				{
					kw += ec.WattsUsed / 1000.0 * PowerHeat.RatioFor(id);
				}
			}
			return kw;
		}

		private static int Dupes(WorldContainer world)
		{
			int n = 0;
			foreach (MinionIdentity m in Components.LiveMinionIdentities.Items)
			{
				if (m != null && m.GetMyWorldId() == world.id)
				{
					n++;
				}
			}
			return n;
		}
	}
}
