using System.Collections.Generic;
using OniFramework;
using TemplateClasses;
using UnityEngine;

namespace Mod3DynamicPlanet
{
	/// <summary>
	/// The habitat's Helium filter. Helium reaches the cabin only after it has left a below-habitat deck, and the scrubber loop
	/// then carries it round with the clean air for good. This puts a Gas Filter set to Helium on the scrubber's clean
	/// line in the nose, its Helium leg ending in an outward Active Vent into the nose room at a 300 kPa ceiling. The nose
	/// is the Helium store: its Inward vent sends the gas back down the pipe at 225 kPa (Mod 6
	/// InterstageHelium.cs), and since it holds at most what was stamped (225 kPa) the leg's vent always takes the gas.
	///
	/// Why the vent must always take it: ElementFilter.OnConduitTick (ElementFilter) moves a packet to ONE
	/// destination, and only when that destination takes it; otherwise the input waits, and every packet behind it. Mod 1
	/// merges only a same-element packet below MaxMass. A Helium leg that fills would stall the whole clean line
	/// and the cabin would stop being scrubbed.
	///
	/// The nose is Mod 6's deck, which has no free 3x1 cell inline
	/// on the clean line. Its only clear 3x1 is (-5..-3, 3), on top of the Gas Bottler (3x2 at (-4,1),
	/// GasBottlerConfig). So, in nose coordinates:
	/// - the clean line, which ran west along the ceiling row 5 to (-5,5) and stepped down the fairing to (-7,3), now turns
	/// down at (-3,5) into the filter's in (-3,3);
	/// - the filter stands at (-4,3): in (1,0) -> (-3,3), out (-1,0) -> (-5,3), the filtered port and power at (0,0)
	/// (GasFilterConfig);
	/// - its out runs (-5,3) -> (-6,3) -> (-7,3), the old line's next cell, and on down x=-7 to the cabin's Diffuser;
	/// - its Helium leg runs up from (-4,3) to the vent at (-4,4) (port and power its own cell, Mod 1 ActiveVent);
	/// - the four cells the old line used and the filter does not ((-4,5), (-5,5), (-5,4), (-6,4)) come out;
	/// - power comes up from the battery row at (-4,1) through (-4,2) and (-4,3) to (-4,4).
	///
	/// It runs on Mod 6's nose stamp (RocketInteriors.OnDeckStamped, raised in the deck stamp's completion callback), as
	/// LanderScrubber wires the chip there: the nose stamps after LandedRocketSpec.InteriorReady. A loaded deck is kept,
	/// not restamped, so this runs once per craft and the save carries what it lays. Every cell is checked against the
	/// layout it expects before anything moves; on any difference nothing changes and the log line names the cell.
	/// </summary>
	internal static class LanderHeFilter
	{
		private const int L = 1, R = 2, U = 4, D = 8;

		internal static readonly Vector2I FilterAt = new Vector2I(-4, 3);
		internal static readonly Vector2I VentAt = new Vector2I(-4, 4);
		/// <summary>The filter's input cell, its other (non-Helium) output and its Helium leg, for the rigs.</summary>
		internal static readonly Vector2I InPort = new Vector2I(-3, 3);
		internal static readonly Vector2I OutPort = new Vector2I(-5, 3);
		internal static readonly Vector2I[] HeliumLeg = { new Vector2I(-4, 3), new Vector2I(-4, 4) };
		/// <summary>The non-Helium side from the filter to the fairing's down run, for the rigs.</summary>
		internal static readonly Vector2I[] CleanSide = { new Vector2I(-5, 3), new Vector2I(-6, 3), new Vector2I(-7, 3) };

		/// <summary>The vent's ceiling, kPa. The nose holds at most 225 kPa of Helium.</summary>
		internal const double VentCeilingKPa = 300.0;

		/// <summary>The clean line's conduits as the nose stamps them (x, y, connections), from the ceiling row's
		/// (-2,5) to the fairing's (-7,3).</summary>
		private static readonly int[][] ExpectedGas =
		{
			new[] { -2, 5, L | R }, new[] { -3, 5, L | R }, new[] { -4, 5, L | R }, new[] { -5, 5, R | D },
			new[] { -5, 4, L | U }, new[] { -6, 4, R | D }, new[] { -6, 3, L | U }, new[] { -7, 3, R | D },
			// The Gas Bottler's input, the reservoir output line's top cell, as the nose stamps it (DockBridgeAt).
			new[] { -4, 1, D },
		};
		/// <summary>The battery row's wire under the Gas Bottler.</summary>
		private static readonly int[] ExpectedWire = { -4, 1, L | R };

		/// <summary>Taken out: the old line's cells, and the two whose connections change.</summary>
		private static readonly Vector2I[] RemoveGas =
		{
			new Vector2I(-3, 5), new Vector2I(-4, 5), new Vector2I(-5, 5), new Vector2I(-5, 4), new Vector2I(-6, 4),
			new Vector2I(-6, 3), new Vector2I(-4, 1),
		};

		/// <summary>Laid: (x, y, connections).</summary>
		private static readonly int[][] LayGas =
		{
			new[] { -3, 5, R | D }, new[] { -3, 4, U | D }, new[] { -3, 3, U }, new[] { -4, 3, U }, new[] { -4, 4, D },
			new[] { -5, 3, L }, new[] { -6, 3, L | R },
			// The dock bridge's input leg (DockBridgeAt): the Bottler's cell turns right into (-3,1).
			new[] { -4, 1, D | R }, new[] { -3, 1, L },
		};
		private static readonly int[][] LayWire =
		{
			new[] { -4, 1, L | R | U }, new[] { -4, 2, U | D }, new[] { -4, 3, U | D }, new[] { -4, 4, D },
		};

		/// <summary>Cells that must be empty on a layer before the filter and the vent go in.</summary>
		private static readonly Vector2I[] FreeBuilding =
			{ new Vector2I(-5, 3), new Vector2I(-4, 3), new Vector2I(-3, 3), new Vector2I(-4, 4) };
		private static readonly Vector2I[] FreeGas =
			{ new Vector2I(-3, 4), new Vector2I(-3, 3), new Vector2I(-4, 3), new Vector2I(-4, 4), new Vector2I(-5, 3),
			  new Vector2I(-3, 1) };
		private static readonly Vector2I[] FreeWire = { new Vector2I(-4, 2), new Vector2I(-4, 3), new Vector2I(-4, 4) };
		/// <summary>The dock bridge's two port cells, which must hold no port on the GasConduitConnection layer.</summary>
		private static readonly Vector2I[] FreePorts = { new Vector2I(-3, 1), new Vector2I(-1, 1) };

		private const string GasId = LanderGating.Prefix + "GasConduit";
		private const string WireId = LanderGating.Prefix + "WireRefined";
		private const string FilterId = LanderGating.Prefix + "GasFilter";
		private const string VentId = LanderGating.Prefix + "ActiveVent";
		private const string BridgeId = LanderGating.Prefix + "GasConduitBridge";

		/// <summary>
		/// Connect the Gas Reservoir output to the cabin vent through a gas bridge with input (-5,0) and
		/// output (-7,0), crossing the nose vent's downpipe. It carries gas from right to left. The
		/// reservoir output also feeds the Canister Filler. The cabin Active Vent stops at its
		/// room-pressure target, supplying oxygen as crew consume it.
		/// </summary>
		internal static readonly Vector2I ReserveBridgeAt = new Vector2I(-6, 0);

		/// <summary>
		/// Mod: the reserve bridge's output setting. The tank
		/// holds 590 kg O2 in 1 m3 (Mod 6 NoseFurnish.ReserveOxygenKg, Mod 1 Compressor TankVolumeM3), about 45 MPa, and
		/// a bridge that only levels one way would hold the cabin vent's run at that pressure, where the scrubber's clean
		/// line can never enter it. 300 kPa is over the cabin vent's room
		/// target, so the vent always has air to give, and under the
		/// scrubber's clean side, so the clean line still flows in. The He leg's ceiling is the same 300 kPa.
		/// Mod: this is only the setting the bridge is laid with.
		/// Once the chip runs it writes the Setting each pass from the cabin's pressure, so the clean vent can return the whole loop.
		/// </summary>
		internal const double ReserveSettingKPa = 300.0;

		/// <summary>
		/// Connect reservoir output to the suit docks with a neutral-orientation, one-way bridge. Its
		/// input at (-3,1) receives gas from the Bottler cell (-4,1), crosses the reservoir input column
		/// at (-2,1) and joins the filter's oxygen line at (-1,1). That line runs down x = 1 and through
		/// the habitat bridge at (2,5) to the docks.
		///
		/// Mod 1's GasBridgeOneWayPatch prevents backflow into either reservoir connection. The Canister
		/// Drainers can still supply oxygen through the filter, while the Canister Filler and cabin vent
		/// retain their existing line. This gives the docks a supply even while the drainers are off.
		/// </summary>
		internal static readonly Vector2I DockBridgeAt = new Vector2I(-2, 1);

		/// <summary>For the rigs: the world it laid the filter in (-1 before any), the nose's root cell, the filter and
		/// the vent, and whether the filter is set to Helium and the vent to outward at the ceiling.</summary>
		internal static int LastWorld = -1;
		internal static int Root = Grid.InvalidCell;
		internal static GameObject Filter;
		internal static GameObject Vent;
		internal static bool Configured;

		/// <summary>The world cell of a nose cell, from the root the filter was laid at.</summary>
		internal static int Cell(Vector2I c)
		{
			return Root == Grid.InvalidCell ? Grid.InvalidCell : Grid.OffsetCell(Root, c.x, c.y);
		}

		internal static void NoseDeckStamped(DeckInfo deck)
		{
			if (deck == null || deck.Kind != DeckKind.Nose)
			{
				return;
			}
			WorldContainer world = ClusterManager.Instance.GetWorld(deck.WorldId);
			if (LanderAirlock.Origin(world) < 0)
			{
				return;
			}
			int root = Grid.XYToCell(deck.HatchX, deck.RoomBottom);
			LanderDockFeed.Settling(root, false);
			// A frame after the stamp's callback, so the conduits' connections stand as stamped.
			GameScheduler.Instance.ScheduleNextFrame("Mod3 He filter check", _ => Repipe(deck, root));
		}

		private static void Repipe(DeckInfo deck, int root)
		{
			string wrong = Check(root);
			if (wrong != null)
			{
				Debug.Log("[Mod3DynamicPlanet] HE-FILTER world=" + deck.WorldId + " not laid: " + wrong);
				return;
			}
			foreach (Vector2I c in RemoveGas)
			{
				Util.KDestroyGameObject(Grid.Objects[Grid.OffsetCell(root, c.x, c.y), (int)ObjectLayer.GasConduit]);
			}
			Util.KDestroyGameObject(Grid.Objects[Grid.OffsetCell(root, ExpectedWire[0], ExpectedWire[1]),
				(int)ObjectLayer.Wire]);
			// A frame later, once the old pieces have left the grid and their networks (BuildingDef.UnmarkArea).
			GameScheduler.Instance.ScheduleNextFrame("Mod3 He filter lay", _ => Lay(deck, root));
		}

		private static void Lay(DeckInfo deck, int root)
		{
			SimHashes alloy = LanderGating.Alloy;
			var buildings = new List<Prefab>
			{
				new Prefab(FilterId, Prefab.Type.Building, FilterAt.x, FilterAt.y, alloy, 295f, _rotation: Orientation.R180),
				new Prefab(VentId, Prefab.Type.Building, VentAt.x, VentAt.y, alloy, 295f),
				new Prefab(BridgeId, Prefab.Type.Building, ReserveBridgeAt.x, ReserveBridgeAt.y, alloy, 295f, _rotation: Orientation.R180),
				new Prefab(BridgeId, Prefab.Type.Building, DockBridgeAt.x, DockBridgeAt.y, alloy, 295f),
			};
			foreach (int[] g in LayGas)
			{
				buildings.Add(new Prefab(GasId, Prefab.Type.Building, g[0], g[1], alloy, 295f, _connections: g[2]));
			}
			foreach (int[] w in LayWire)
			{
				buildings.Add(new Prefab(WireId, Prefab.Type.Building, w[0], w[1], alloy, 295f, _connections: w[2]));
			}
			var t = new TemplateContainer();
			t.Init(new List<Cell>(), buildings, new List<Prefab>(), new List<Prefab>(), new List<Prefab>());
			t.name = "mod3::he-filter";
			t.info = new Info
			{
				size = new Vector2f(1, 1),
				min = new Vector2f(0, 0),
				area = 1,
				tags = new Tag[0],
				discover_tags = new Tag[0],
			};
			Vector2I at = Grid.CellToXY(root);
			TemplateLoader.Stamp(t, new Vector2(at.x, at.y), () => Configure(deck, root, buildings.Count));
		}

		private static void Configure(DeckInfo deck, int root, int laid)
		{
			GameObject filter = Grid.Objects[Grid.OffsetCell(root, FilterAt.x, FilterAt.y), (int)ObjectLayer.Building];
			GameObject vent = Grid.Objects[Grid.OffsetCell(root, VentAt.x, VentAt.y), (int)ObjectLayer.Building];
			Filterable filterable = filter != null ? filter.GetComponent<Filterable>() : null;
			Tag helium = SimHashes.Helium.CreateTag();
			if (filterable != null)
			{
				filterable.SelectedTag = helium;
			}
			// Mode first: a mode change resets both setpoints (Mod 1 ActiveVentMode.SetMode; Mod 6 InterstageHelium).
			bool ventSet = LanderScrubber.SetDataValue(vent, "Mode", 0)
				&& LanderScrubber.SetDataValue(vent, "PressureExternal", VentCeilingKPa);
			// The reserve bridge fills the cabin vent's run only up to ReserveSettingKPa. A bridge stands on the
			// GasConduitConnection layer (GasConduitBridgeConfig), not Building, and only at its two port cells: a
			// BuildLocationRule.Conduit building (GasConduitBridgeConfig) skips its footprint in MarkArea
			// (BuildingDef) and marks only its input and output cells (BuildingDef). Laid, the input
			// (-1,0) stands at x + 1; the origin cell holds nothing.
			GameObject reserve = Grid.Objects[Grid.OffsetCell(root, ReserveBridgeAt.x + 1, ReserveBridgeAt.y),
				(int)ObjectLayer.GasConduitConnection];
			bool reserveSet = LanderScrubber.SetDataValue(reserve, "Setting", ReserveSettingKPa);
			LastWorld = deck.WorldId;
			Root = root;
			Filter = filter;
			Vent = vent;
			Configured = filterable != null && filterable.SelectedTag == helium && ventSet;
			// The cabin chip sheds this filter last below its reserve; the chip was programmed at the nose stamp, before
			// the filter stood, so it is programmed again with the filter's id (LanderScrubber.Reprogram).
			if (filter != null)
			{
				LanderDockFeed.Settling(root, true);
				LanderScrubber.HeFilterLaid(ClusterManager.Instance.GetWorld(deck.WorldId));
			}
			Debug.Log("[Mod3DynamicPlanet] HE-FILTER world=" + deck.WorldId + " laid " + laid + " piece(s): filter "
				+ (filterable != null ? "set to " + filterable.SelectedTag.Name : "MISSING") + ", vent "
				+ (vent == null ? "MISSING" : ventSet ? "outward at " + VentCeilingKPa.ToString("F0") + " kPa" : "NOT SET")
				+ ", reserve bridge " + (Grid.Objects[Grid.OffsetCell(root, ReserveBridgeAt.x + 1, ReserveBridgeAt.y),
					(int)ObjectLayer.GasConduitConnection] != null ? "laid" : "MISSING")
				+ (reserveSet ? " at " + ReserveSettingKPa.ToString("F0") + " kPa" : " SETTING NOT SET")
				+ ", dock bridge " + (Grid.Objects[Grid.OffsetCell(root, DockBridgeAt.x - 1, DockBridgeAt.y),
					(int)ObjectLayer.GasConduitConnection] != null ? "laid" : "MISSING")
				+ " (nose root " + Grid.CellToXY(root) + ")");
		}

		/// <summary>Null when the nose stands as this expects, else the first cell that does not.</summary>
		private static string Check(int root)
		{
			foreach (int[] g in ExpectedGas)
			{
				string bad = Piece(root, g, ObjectLayer.GasConduit, GasId, Game.Instance.gasConduitSystem);
				if (bad != null) return bad;
			}
			string wire = Piece(root, ExpectedWire, ObjectLayer.Wire, WireId, Game.Instance.electricalConduitSystem);
			if (wire != null) return wire;
			string busy = Busy(root, FreeBuilding, ObjectLayer.Building) ?? Busy(root, FreeBuilding, ObjectLayer.FoundationTile)
				?? Busy(root, FreeGas, ObjectLayer.GasConduit) ?? Busy(root, FreeWire, ObjectLayer.Wire)
				?? Busy(root, FreePorts, ObjectLayer.GasConduitConnection);
			return busy;
		}

		private static string Piece(int root, int[] p, ObjectLayer layer, string id, IUtilityNetworkMgr system)
		{
			int cell = Grid.OffsetCell(root, p[0], p[1]);
			GameObject go = Grid.IsValidCell(cell) ? Grid.Objects[cell, (int)layer] : null;
			KPrefabID pid = go != null ? go.GetComponent<KPrefabID>() : null;
			if (pid == null || pid.PrefabID().Name != id)
			{
				return layer + " (" + p[0] + "," + p[1] + ") holds " + (pid == null ? "nothing" : pid.PrefabID().Name)
					+ ", expected " + id;
			}
			int got = (int)system.GetConnections(cell, true);
			return got == p[2] ? null
				: layer + " (" + p[0] + "," + p[1] + ") connections " + got + ", expected " + p[2];
		}

		private static string Busy(int root, Vector2I[] cells, ObjectLayer layer)
		{
			foreach (Vector2I c in cells)
			{
				int cell = Grid.OffsetCell(root, c.x, c.y);
				if (!Grid.IsValidCell(cell))
				{
					return layer + " (" + c.x + "," + c.y + ") outside the grid";
				}
				GameObject go = Grid.Objects[cell, (int)layer];
				if (go != null)
				{
					KPrefabID pid = go.GetComponent<KPrefabID>();
					return layer + " (" + c.x + "," + c.y + ") holds " + (pid != null ? pid.PrefabID().Name : go.name)
						+ ", expected empty";
				}
			}
			return null;
		}
	}
}
