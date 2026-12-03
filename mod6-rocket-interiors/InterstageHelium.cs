using System.Collections.Generic;
using KSerialization;
using OniFramework;
using UnityEngine;

namespace Mod6RocketInteriors
{
	/// <summary>
	/// On a craft: which of its decks have had the stamp's Helium fill, keyed Side * 1000 + Index. Serialized with
	/// the craft, so a restamp (load, rebuild) never fills a deck twice; a deck that is new to the craft fills once.
	/// </summary>
	[SerializationConfig(MemberSerialization.OptIn)]
	public sealed class InterstageHeliumFill : KMonoBehaviour
	{
		[Serialize]
		public List<int> Filled = new List<int>();
	}

	/// <summary>
	/// Mod: every space on
	/// the rocket except the habitat and the liquid in its tanks is Helium, filled when the deck stamps. A
	/// RocketInteriors.OnDeckStamped handler; OnDeckStamped fires per DECK only (DeckInfo), and the habitat is a
	/// registered habitat, not a deck (RocketInteriors.RegisterHabitat), so it is never filled.
	///
	/// Each cell of the deck's box that is open and holds no other element (Vacuum, or Helium already) gets the mass
	/// that reads <see cref="TargetKPa"/> by the gas law the framework's pressure uses (P = n R T / V,
	/// Bubbles.GasContents, V = <see cref="PipeNetworkFacade.CellVolumeM3"/>), through SimMessages.AddRemoveSubstance as
	/// RoomTank lays its liquid (RoomTank). Liquid cells are skipped (the fuel tank's contents); the liquid
	/// RoomTank pours later displaces its Helium upward, so the tank's headspace is pressed as it fills. A cell
	/// that reads open now but becomes a tile later is displaced by SimCellOccupier (ReplaceAndDisplaceElement), so
	/// the Helium moves rather than vanishes. Cells holding another gas are left alone and counted in the log line.
	///
	/// Without Mod 2's Helium this logs once and fills nothing: Mod 6 takes no dependency on Mod 2.
	/// </summary>
	internal static class InterstageHelium
	{
		/// <summary>Interstage Helium at 225 kPa. The habitat's actual mean
		/// pressure determines this target: if it differs from the assumed 203 kPa, revise the
		/// habitat, Helium and cap pressures together and update this constant.</summary>
		internal const float TargetKPa = 225f;

		/// <summary>The fill's temperature, K (proposal v2 section 2).</summary>
		internal const float FillTemperatureK = 295f;

		/// <summary>
		/// Mod: the
		/// fuel deck's room, where its RoomTank pours the fuel (RoomTank.Bind: the room rows, two or more columns off the
		/// shaft), is filled at the engine fuel's liquid midpoint rather than <see cref="FillTemperatureK"/>. At 295 K its 24
		/// Helium cells held about 410 kJ above the fuel and gave 17.7 MJ of it to a 400 kg fill of 18 K liquid hydrogen in
		/// 20 s (18.26-18.99 K, leading edge 21.633 K), enough to boil a small first load (Liquid Hydrogen boils at 21.00 K).
		/// The shaft, every other deck and the nose stay at <see cref="FillTemperatureK"/>. Pressure stays
		/// <see cref="TargetKPa"/>: the gas law below gives the colder cells more mass.
		///
		/// Mod: the liquid oxidiser deck is a room tank too, and its room
		/// follows the oxidiser's own liquid (its Storage filter, OxidizerTankLiquidClusterConfig: Liquid Oxygen, midpoint 72.3 K),
		/// never the engine fuel's: Liquid Hydrogen's 17.5 K would freeze Liquid Oxygen (54.36 K).
		/// </summary>
		internal static float FuelRoomKelvin(DeckInfo deck, Element helium)
		{
			if (deck.Module.GetComponent<RoomTank>() == null)
			{
				return -1f;
			}
			OxidizerTank oxidizer = deck.Module.GetComponent<OxidizerTank>();
			Tag fuelTag;
			if (oxidizer != null)
			{
				List<Tag> filters = oxidizer.storage.storageFilters;
				fuelTag = filters != null && filters.Count > 0 ? filters[0] : Tag.Invalid;
			}
			else
			{
				RocketEngineCluster engine = deck.Module.CraftInterface.GetEngine();
				fuelTag = engine != null ? engine.fuelTag : deck.Module.GetComponent<FuelTank>().FuelType;
			}
			Element fuel = fuelTag.IsValid ? ElementLoader.GetElement(fuelTag) : null;
			if (fuel == null || !fuel.IsLiquid)
			{
				return FillTemperatureK;
			}
			// Never at or below the Helium's own condensation.
			return Mathf.Max((fuel.lowTemp + fuel.highTemp) / 2f, helium.lowTemp + 1f);
		}

		/// <summary>The last fill, for the rigs; -1 before any.</summary>
		internal static int LastWorld = -1;
		internal static int LastCells = -1;
		internal static float LastKg = -1f;

		private static bool warnedNoHelium;

		/// <summary>Mod 1's Active Vent (ActiveVentConfig.Id) and its modes (ActiveVentMode.Outward / Inward), named
		/// here: Mod 6 references no other mod's assembly.</summary>
		private const string VentId = "ActiveVent";
		private const double Outward = 0, Inward = 1;

		/// <summary>
		/// The Helium loop's vents: on the
		/// nose, an Inward vent that draws the nose's Helium into the pipe down the left side while the nose
		/// stands above <see cref="TargetKPa"/>; on a deck below the habitat, an Outward vent
		/// that gives it back until that deck reads <see cref="TargetKPa"/>. Each is set through the framework's
		/// data-device registry, the path a program's `s d Mode` / `s d PressureExternal` takes (mod1 ActiveVent.cs
		/// Describe), Mode first: a mode change resets both setpoints (ActiveVentMode.SetMode). Set once, with the fill,
		/// so a player's or a chip's later settings survive a restamp.
		/// </summary>
		internal static void SetVents(DeckInfo deck)
		{
			double mode = deck.Side > 0 ? Inward : Outward;
			int set = 0, failed = 0;
			var seen = new HashSet<GameObject>();
			for (int y = deck.Cells.yMin; y < deck.Cells.yMax; y++)
			{
				for (int x = deck.Cells.xMin; x < deck.Cells.xMax; x++)
				{
					int cell = Grid.XYToCell(x, y);
					GameObject go = Grid.IsValidCell(cell) ? Grid.Objects[cell, (int)ObjectLayer.Building] : null;
					if (go == null || !seen.Add(go) || !NoseFurnish.IsOrCopies(go.PrefabID().Name, VentId))
					{
						continue;
					}
					if (Write(go, "Mode", mode) && Write(go, "PressureExternal", TargetKPa))
					{
						set++;
					}
					else
					{
						failed++;
					}
				}
			}
			if (set + failed > 0)
			{
				Debug.Log("[Mod6RocketInteriors] HE-VENT world=" + deck.WorldId + " deck=" + deck.Kind + " "
					+ (mode == Inward ? "inward" : "outward") + " at " + TargetKPa.ToString("F0") + " kPa: set " + set
					+ ", failed " + failed + (failed > 0 ? " (no Mod 1 data device)" : ""));
			}
		}

		/// <summary>
		/// The habitat's hatch on this deck's side becomes a suit checkpoint: past it is Helium, so a duplicant leaving the habitat that way takes an Atmo Suit
		/// from a cabin dock and hands it in on the way back (<see cref="SuitCheckpointDoor"/>). Its checkbox is off by
		/// default (RocketHatch) and nothing else ticked it outside the deck rig (DeckRig), so the
		/// crew walked into the Helium unsuited. Set with the fill, once per deck, so a player's untick survives a
		/// restamp. The hatches between decks stay plain: a duplicant past the habitat is already suited.
		/// </summary>
		internal static void SetSuitCheckpoint(DeckInfo deck)
		{
			RocketDeckLayout layout = deck.Module.CraftInterface.GetComponent<RocketDeckLayout>();
			if (layout == null || !layout.Initialised)
			{
				Debug.Log("[Mod6RocketInteriors] HE-SUIT world=" + deck.WorldId + " deck=" + deck.Kind + " no deck layout");
				return;
			}
			int row = deck.Side > 0 ? layout.HabitatTop : layout.HabitatBottom;
			if (deck.Side < 0 && RocketInteriors.AirlockBaysBelow)
			{
				// Mod6: the bays under the habitat are cabin, so the floor hatch
				// stands open and unticked (a Door bounds a room open or shut, Door Grid.HasDoor, so the cabin
				// stays its own room), and the suit checkpoint moves down to the first deck's near hatch, the row under
				// the bays. SuitCheckpointDoor.TryResolve reads any row at or under HabitatBottom as suited below.
				SuitCheckpointDoor floor = HatchAt(deck.HatchX, layout.HabitatBottom);
				if (floor != null)
				{
					if (floor.IsCheckpoint)
					{
						floor.SetCheckboxValue(false);
					}
					Door door = floor.GetComponent<Door>();
					if (door != null)
					{
						door.QueueStateChange(Door.ControlState.Opened);
					}
				}
				Debug.Log("[Mod6RocketInteriors] HE-SUIT world=" + deck.WorldId + " deck=" + deck.Kind + " habitat floor hatch at "
					+ deck.HatchX + "," + layout.HabitatBottom + (floor == null ? ": none" : ": opened, checkpoint " + floor.IsCheckpoint));
				row = layout.HabitatBottom - 1 - RocketInteriors.AirlockRowCount;
			}
			SuitCheckpointDoor checkpoint = HatchAt(deck.HatchX, row);
			if (checkpoint == null)
			{
				Debug.Log("[Mod6RocketInteriors] HE-SUIT world=" + deck.WorldId + " deck=" + deck.Kind
					+ " no suit-checkpoint hatch at " + deck.HatchX + "," + row);
				return;
			}
			if (!checkpoint.IsCheckpoint)
			{
				checkpoint.SetCheckboxValue(true);
			}
			Debug.Log("[Mod6RocketInteriors] HE-SUIT world=" + deck.WorldId + " deck=" + deck.Kind + " "
				+ (deck.Side > 0 ? "habitat roof" : RocketInteriors.AirlockBaysBelow ? "bay floor" : "habitat floor")
				+ " hatch at " + deck.HatchX + "," + row + ": checkpoint " + checkpoint.IsCheckpoint + ", marker cell " + checkpoint.MarkerCell);
		}

		private static SuitCheckpointDoor HatchAt(int x, int row)
		{
			int cell = Grid.XYToCell(x, row);
			GameObject go = Grid.IsValidCell(cell) ? Grid.Objects[cell, (int)ObjectLayer.Building] : null;
			return go == null ? null : go.GetComponent<SuitCheckpointDoor>();
		}

		/// <summary>The rows of the bays under the habitat when this is the first deck below
		/// it, lo..hi inclusive; false for every other deck.</summary>
		internal static bool BayRows(DeckInfo deck, out int lo, out int hi)
		{
			lo = hi = 0;
			RocketDeckLayout layout = deck.Module.CraftInterface.GetComponent<RocketDeckLayout>();
			if (!RocketInteriors.AirlockBaysBelow || deck.Side >= 0 || deck.Index != 0 || layout == null || !layout.Initialised)
			{
				return false;
			}
			hi = layout.HabitatBottom - 1;
			lo = layout.HabitatBottom - RocketInteriors.AirlockRowCount;
			return true;
		}

		/// <summary>
		/// Mod6: every open cell of the bay rows, the shaft's included, gets the cabin's own air, copied from
		/// the first gas cell of the habitat's lowest room row (element, mass and temperature as that cell holds them
		/// now). The habitat is stamped before any deck (RocketDeckLayout stamps decks the frame after a sync), so the
		/// cell reads the template's air. Returns the cells filled, or -1 with no cabin gas to copy (the bays are then
		/// left to the open floor hatch).
		/// </summary>
		internal static int FillBays(DeckInfo deck, int lo, int hi, out float kg, out string what)
		{
			kg = 0f;
			what = "none";
			RocketDeckLayout layout = deck.Module.CraftInterface.GetComponent<RocketDeckLayout>();
			int sample = -1;
			for (int x = deck.Cells.xMin + 1; x < deck.Cells.xMax - 1 && sample < 0; x++)
			{
				int c = Grid.XYToCell(x, layout.HabitatBottom + 1);
				if (Grid.IsValidCell(c) && Grid.IsGas(c) && Grid.Mass[c] > 0f)
				{
					sample = c;
				}
			}
			if (sample < 0)
			{
				return -1;
			}
			SimHashes element = Grid.Element[sample].id;
			float mass = Grid.Mass[sample];
			float kelvin = Grid.Temperature[sample];
			what = element + " " + mass.ToString("F2") + " kg at " + kelvin.ToString("F1") + " K";
			int cells = 0;
			for (int y = lo; y <= hi; y++)
			{
				for (int x = deck.Cells.xMin; x < deck.Cells.xMax; x++)
				{
					int cell = Grid.XYToCell(x, y);
					if (!Open(cell) || Grid.IsLiquid(cell) || Grid.Element[cell].id != SimHashes.Vacuum)
					{
						continue;
					}
					SimMessages.AddRemoveSubstance(cell, element, CellEventLogger.Instance.ElementEmitted, mass, kelvin, byte.MaxValue, 0);
					kg += mass;
					cells++;
				}
			}
			return cells;
		}

		private static bool Write(GameObject building, string logicType, double value)
		{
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

		internal static void DeckStamped(DeckInfo deck)
		{
			if (deck == null || deck.Module == null || deck.Module.CraftInterface == null)
			{
				return;
			}
			Element helium = ElementLoader.FindElementByName("Helium");
			if (helium == null)
			{
				if (!warnedNoHelium)
				{
					warnedNoHelium = true;
					Debug.Log("[Mod6RocketInteriors] HE-FILL no Helium element (Mod 2 0.10.0 not loaded): decks stay as stamped");
				}
				return;
			}
			InterstageHeliumFill fill = deck.Module.CraftInterface.GetComponent<InterstageHeliumFill>();
			int key = deck.Side * 1000 + deck.Index;
			if (fill == null)
			{
				Debug.Log("[Mod6RocketInteriors] HE-FILL world=" + deck.WorldId + " deck=" + deck.Kind
					+ " no InterstageHeliumFill on the craft");
				return;
			}
			if (fill.Filled.Contains(key))
			{
				Debug.Log("[Mod6RocketInteriors] HE-FILL world=" + deck.WorldId + " deck=" + deck.Kind
					+ " restamped, not refilled (the stamp's Helium was given once)");
				return;
			}

			SetVents(deck);
			SetSuitCheckpoint(deck);

			// The same molar mass and R the framework's pressure reads (Bubbles.MolesK, AtmosphereFacade.MolarMassGPerMol).
			int heliumIdx = ElementLoader.GetElementIndex(helium.id);
			float r = SimTunables.GetFloat(SimTunable.GasConstantR, 8.314f);
			float kgPerKelvin = TargetKPa * 1000f * PipeNetworkFacade.CellVolumeM3
				* (AtmosphereFacade.MolarMassGPerMol((ushort)heliumIdx) / 1000f) / r;
			float kgPerCell = kgPerKelvin / FillTemperatureK;
			float roomK = FuelRoomKelvin(deck, helium);
			float roomKgPerCell = roomK > 0f ? kgPerKelvin / roomK : kgPerCell;
			int roomTop = deck.RoomBottom + deck.RoomRows - 1;

			// The bays under the habitat hold the cabin's air, never the Helium (Mod6 0.4.86).
			bool bays = BayRows(deck, out int bayLo, out int bayHi);
			string bayLine = "";
			if (bays)
			{
				int bayCells = FillBays(deck, bayLo, bayHi, out float bayKg, out string bayAir);
				bayLine = "; bays rows " + bayLo + "-" + bayHi + ": " + (bayCells < 0 ? "no cabin gas to copy" : bayCells
					+ " cells of cabin air (" + bayAir + "), " + bayKg.ToString("F2") + " kg");
			}

			int cells = 0;
			int roomCells = 0;
			float kg = 0f;
			int liquid = 0;
			int otherGas = 0;
			int outside = 0;
			for (int y = deck.Cells.yMin; y < deck.Cells.yMax; y++)
			{
				if (bays && y >= bayLo && y <= bayHi)
				{
					continue;
				}
				// The nose and the engine step in: their box's cells beyond a row's two outermost tiles are outside the
				// hull, space beside the ship (HullLook.TrimZone). playtest "still showing helium outside":
				// Mod6 and before filled them, and the Helium drifted down the outside past the cabin. A stepped deck's
				// row with no tile at both ends has no hull to fill.
				bool stepped = deck.Kind == DeckKind.Nose || deck.Kind == DeckKind.Engine;
				int hullL = deck.Cells.xMin, hullR = deck.Cells.xMax - 1;
				if (stepped && !HullLook.SteppedRow(deck, y, out hullL, out hullR))
				{
					outside += deck.Cells.width;
					continue;
				}
				for (int x = deck.Cells.xMin; x < deck.Cells.xMax; x++)
				{
					if (x < hullL || x > hullR)
					{
						outside++;
						continue;
					}
					int cell = Grid.XYToCell(x, y);
					if (!Open(cell))
					{
						continue;
					}
					if (Grid.IsLiquid(cell))
					{
						liquid++;
						continue;
					}
					SimHashes here = Grid.Element[cell].id;
					if (here != SimHashes.Vacuum && here != helium.id)
					{
						otherGas++;
						continue;
					}
					bool room = roomK > 0f && y >= deck.RoomBottom && y <= roomTop && Mathf.Abs(x - deck.HatchX) >= 2;
					SimMessages.AddRemoveSubstance(cell, helium.id, CellEventLogger.Instance.ElementEmitted,
						room ? roomKgPerCell : kgPerCell, room ? roomK : FillTemperatureK, byte.MaxValue, 0);
					kg += room ? roomKgPerCell : kgPerCell;
					cells++;
					if (room)
					{
						roomCells++;
					}
				}
			}
			fill.Filled.Add(key);
			LastWorld = deck.WorldId;
			LastCells = cells;
			LastKg = kg;
			Debug.Log("[Mod6RocketInteriors] HE-FILL world=" + deck.WorldId + " deck=" + deck.Kind + " cells " + cells
				+ " kg " + LastKg.ToString("F2") + " (" + kgPerCell.ToString("F3") + " kg/cell = " + TargetKPa.ToString("F0")
				+ " kPa at " + FillTemperatureK.ToString("F0") + " K, R " + r.ToString("F3") + ")"
				+ (roomK > 0f ? "; fuel room " + roomCells + " cells at " + roomK.ToString("F2") + " K ("
					+ roomKgPerCell.ToString("F3") + " kg/cell)" : "") + "; skipped liquid " + liquid + ", other gas " + otherGas + ", outside the hull " + outside + bayLine);
		}

		/// <summary>
		/// A cell the fill may write: valid, not solid, and no tile standing in it. The fill runs in the deck stamp's own
		/// callback, before a new tile's SimCellOccupier has made its cell solid in the sim; gas written there is pushed to
		/// a neighbour when the tile completes (ReplaceAndDisplaceElement), and for the hull's outer wall that neighbour is
		/// outside the ship. Self-check run : 51 kg of Helium outside the hull,
		/// about the 147 cells more than the run before (0.367 kg each) that read open only because their tiles were not
		/// solid yet.
		/// </summary>
		private static bool Open(int cell)
		{
			return Grid.IsValidCell(cell) && !Grid.Solid[cell] && Grid.Objects[cell, (int)ObjectLayer.FoundationTile] == null;
		}

		/// <summary>Self-check probe (live <c>call</c>): the gas in the active world's cells outside the hull (zone Space,
		/// RocketInteriors InteriorZone / HullLook.TrimZone), by element, and the heaviest cell.</summary>
		public static string OutsideGas()
		{
			WorldContainer world = ClusterManager.Instance == null ? null : ClusterManager.Instance.activeWorld;
			if (world == null || World.Instance == null || World.Instance.zoneRenderData == null)
			{
				return "OUTSIDE-GAS no active world";
			}
			var zones = World.Instance.zoneRenderData.worldZoneTypes;
			var byElement = new SortedDictionary<string, float>();
			int cells = 0, worst = -1;
			float worstKg = 0f;
			for (int y = world.WorldOffset.y; y < world.WorldOffset.y + world.Height; y++)
			{
				for (int x = world.WorldOffset.x; x < world.WorldOffset.x + world.Width; x++)
				{
					int cell = Grid.XYToCell(x, y);
					if (!Grid.IsValidCell(cell) || zones[cell] != ProcGen.SubWorld.ZoneType.Space || !Grid.IsGas(cell))
					{
						continue;
					}
					float m = Grid.Mass[cell];
					string name = Grid.Element[cell].id.ToString();
					byElement.TryGetValue(name, out float had);
					byElement[name] = had + m;
					cells++;
					if (m > worstKg)
					{
						worstKg = m;
						worst = cell;
					}
				}
			}
			var parts = new List<string>();
			foreach (KeyValuePair<string, float> kv in byElement)
			{
				parts.Add(kv.Key + " " + (kv.Value * 1000f).ToString("F1") + " g");
			}
			int wx = worst < 0 ? -1 : Grid.CellToXY(worst).x, wy = worst < 0 ? -1 : Grid.CellToXY(worst).y;
			return "OUTSIDE-GAS world " + world.id + ": " + cells + " gas cells outside the hull"
				+ (parts.Count == 0 ? "" : ": " + string.Join(", ", parts.ToArray()) + "; heaviest " + (worstKg * 1000f).ToString("F1")
					+ " g at " + wx + "," + wy);
		}
	}

	// Handles RocketInteriors.ClustercraftPrefabCreated, was a
	// ClustercraftConfig.CreatePrefab postfix.
	internal static class ClustercraftConfig_CreatePrefab_InterstageHelium
	{
		internal static void Hook() => RocketInteriors.ClustercraftPrefabCreated += Run;

		private static void Run(GameObject __result)
		{
			if (__result != null)
			{
				__result.AddOrGet<InterstageHeliumFill>();
			}
		}
	}
}
