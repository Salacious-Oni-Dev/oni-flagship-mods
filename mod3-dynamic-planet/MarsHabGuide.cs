using System;
using System.Collections.Generic;
using System.Globalization;
using OniFramework;
using UnityEngine;

namespace Mod3DynamicPlanet
{
	/// <summary>
	/// Guides the player through building a habitat with cell outlines and progress cards T-20 through T-27.
	/// The player places every order; the guide shows positions and checks completed construction.
	/// The site is chosen beside the lander's exterior door to minimize digging and tile work. Its
	/// Mod3Hab.x.y.dir tag is saved on the asteroid so the outline survives loading.
	/// Coordinates use u along the site direction from the outer door and v above its floor. The outer
	/// door is at u0, the chamber at u1, the inner door at u2 and the room at u3 through u20, v0 through v3.
	/// The far wall is at u21, the floor at v-1 and the roof at v4. The shell must be built; natural rock
	/// does not count. HabPanelConfig supplies the low-conductivity panels used by the guide.
	/// Door ghosts use the game's BuildingPreview; tile, dig, leak and air targets use tinted sprites.
	/// Ghosts never write Grid.Objects, have no colliders and are not saved. They disappear when a
	/// matching order or building occupies the cell.
	/// The construction sequence covers the room, inner door, chamber, outer door, seal and air supply.
	/// Breathing safety requires at least 16 kPa oxygen at every standing location for 30 s with both
	/// doors shut. The Checkpoint and three Suit Docks are built before that check; doors stay on Auto
	/// and docks are set to No suit until the crew has shed its suits. Progress is latched after passing.
	/// Power requires both doors on one circuit with two Solar Panels and a Battery. WirePaths provides
	/// 21 Wire segments using 525 kg Copper; the Battery uses another 200 kg from the 825 kg site kit.
	/// The living area has three Cots at u8-9, u10-11 and u12-13, a Checkpoint at u3 and Suit Docks at
	/// u4 through u6. A Gas Pump at u14-15, v2-3 supplies their pipe inputs from the room's oxygen layer.
	/// A second Battery stands at u16, v0-1. A Space Heater under the pump at u14-15, v0-1 uses
	/// HeaterTargetK. Wire follows the upper wall to the pump and drops to each dock and the heater.
	/// The Cots, pump, heater, Wire and Battery use the habitat's Titanium Alloy kit. The docks and
	/// Checkpoint use Copper from the lander. The crew receives its Cots only once all room gas cells
	/// reach AtmosphereFacade.FrigidAirK. Completion also requires every living Duplicant to own a
	/// habitat Cot; Ownable.Assign releases the previous bed assignment.
	/// </summary>
	internal static class MarsHabGuide
	{
		private const string Log = "[Mod3DynamicPlanet] MarsHabGuide: ";
		private const string SiteTagPrefix = "Mod3Hab.";

		/// <summary>The last step; reaching past it ends the guide.</summary>
		internal const int LastStep = 10;

		/// <summary>stage ten: the crew moves in (Cots, Suit Docks, Checkpoint, the docks' Gas Pump, a second Battery).</summary>
		internal const int LivingStep = 10;

		/// <summary>
		/// The Checkpoint and three Suit Docks are built before the breathing check locks the doors. A suited
		/// Duplicant draws from its tank rather than the room, so the crew must leave its suits in the docks
		/// before room-air safety can be tested.
		/// </summary>
		internal const int SuitStep = 8;

		/// <summary>The step the breathe test passes to: the hab holds air (T-27) and gets its power (T-28).</summary>
		internal const int PowerStep = 9;

		/// <summary>Panel A's and Panel B's origin (bottom centre of the 7x3, SolarPanelConfig) and the Battery's
		/// (bottom of the 1x2, BatteryConfig), (u, v) on the roof v4: Battery u2, panels u3..u9 and u10..u16. The
		/// Battery sits on the roof, not in the room, which the sized to its furniture.</summary>
		private static readonly int[] SolarUV = { 6, 5, 13, 5 };

		private static readonly int[] BatteryUV = { 2, 5 };

		/// <summary>The living area's second Battery, in the room beside the pump's column (u16 v0, 1x2, BatteryConfig, OnFloor
		/// BaseBatteryConfig; its port is the bottom cell).</summary>
		private static readonly int[] Battery2UV = { 16, 0 };

		/// <summary>stage ten's Space Heater, the left u of its two columns on the floor under the pump (2x2 at v0-1): its
		/// origin column is the pump's (<see cref="OriginU"/>), so both ports share one Wire column.</summary>
		private const int HeaterU = PumpU;

		/// <summary>The heater's target in place of
		/// vanilla's 343.15 K (SpaceHeaterConfig); SpaceHeater.targetTemperature is not serialized
		/// (SpaceHeater), so the guide sets it on every tick it finds the heater.</summary>
		internal const float HeaterTargetK = 295f;

		/// <summary>stage ten: the Checkpoint's u and the three Suit Docks' (all on the floor, v0).</summary>
		private const int MarkerU = 3;

		private static readonly int[] LockerU = { 4, 5, 6 };

		/// <summary>stage ten: the left u of each Cot's two cells (2x2 on the floor).</summary>
		private static readonly int[] CotU = { 8, 10, 12 };

		/// <summary>stage ten: the left u of the Gas Pump's two cells, and its bottom row (2x2 at v2-3).</summary>
		private const int PumpU = 14;

		private const int PumpV = 2;

		/// <summary>A ladder route provides roof access for building the solar panels. Seven rungs, (u, v)
		/// pairs: up the outside of the outer door (u-1, v0..v3), step onto the chamber ceiling (Tiles (u0|u1, v2),
		/// TileUV), up u1 v3..v5 beside the inner wall, then right onto the roof at u2 v5 (roof Tiles start at u2, TileUV).
		/// Built of the hab alloy (BuildableRaw, LadderConfig), 100 kg each, at the power step.</summary>
		private static readonly int[] LadderUV = { -1, 0, -1, 1, -1, 2, -1, 3, 1, 3, 1, 4, 1, 5 };

		/// <summary>
		/// The hab's wire as the runs a player would drag, (u, v) pairs: outer door's power cell (PressureDoor input at its
		/// origin, BuildingDef.PowerInputOffset default), the chamber floor, the inner door, up the inner wall Tiles to the
		/// roof and the Battery's port; the roof row to Panel B's port; Panel A's port down to the roof row. Every cell is a
		/// door, the chamber, a built Tile or a port, so no order needs a dig (Constructable.PlaceDiggables digs only
		/// natural rock, Constructable).
		/// </summary>
		private static readonly int[][] WirePaths =
		{
			new[] { 0, 0, 1, 0, 2, 0, 2, 1, 2, 2, 2, 3, 2, 4, 2, 5 },
			new[] { 2, 4, 3, 4, 4, 4, 5, 4, 6, 4, 7, 4, 8, 4, 9, 4, 10, 4, 11, 4, 12, 4, 13, 4, 13, 5 },
			new[] { 6, 4, 6, 5 },
		};

		/// <summary>Breathe test: every standing cell of the room breathes Safe air this long, both doors shut, game seconds.</summary>
		private const float BreathableHoldSeconds = 30f;

		/// <summary>stage seven is done once any room cell holds this much oxygen, kg (Mars' own air holds none).</summary>
		private const float AirArrivedKg = 0.05f;

		/// <summary>How often ghosts and steps are refreshed, game seconds.</summary>
		private const float TickSeconds = 1f;

		/// <summary>Furthest gap between the door's outside cell and the outer door the site search tries.</summary>
		private const int MaxGap = 12;

		/// <summary>Floor rows tried above and below the door's outside cell.</summary>
		private const int MaxRise = 3;

		/// <summary>The seal flood stops here: anything bigger has escaped the hab.</summary>
		private const int MaxFloodCells = 128;

		/// <summary>Room inside, cells.</summary>
		private const int RoomW = 18;

		/// <summary>: "the roof needs to b raised one tile higher": 4 open rows over the floor, so 3-high
		/// furniture has headroom. The roof (v4) is reached through <see cref="DupeReach"/>'s fourth row.</summary>
		private const int RoomH = 4;

		/// <summary>The far wall's u: the room runs u3..u(2 + RoomW).</summary>
		private const int FarU = 3 + RoomW;

		internal static readonly Color TileTint = new Color(0.55f, 0.85f, 1f, 0.45f);
		internal static readonly Color DoorTint = new Color(0.55f, 0.85f, 1f, 0.55f);
		private static readonly Color DigTint = new Color(1f, 0.75f, 0.3f, 0.8f);
		private static readonly Color LeakTint = new Color(1f, 0.2f, 0.2f, 0.6f);
		internal static readonly Color AirTint = new Color(0.6f, 1f, 0.6f, 0.8f);
		internal static readonly Color PowerTint = new Color(1f, 0.9f, 0.45f, 0.55f);

		private enum Kind
		{
			Dig,
			Tile,
			Door,
			Solar,
			Battery,
			Wire,
			Ladder,
			Cot,
			Marker,
			Locker,
			Pump,
			Pipe,
			Heater,
		}

		private struct Part
		{
			internal Kind Kind;
			internal int Step;
			internal int Cell;
		}

		private static readonly List<Part> parts = new List<Part>();
		private static readonly HashSet<int> roomCells = new HashSet<int>();
		private static readonly HashSet<int> footprint = new HashSet<int>();
		private static readonly HashSet<int> roofCells = new HashSet<int>();
		private static readonly Dictionary<int, GameObject> ghosts = new Dictionary<int, GameObject>();
		private static readonly List<GameObject> marks = new List<GameObject>();
		private static readonly HashSet<int> visited = new HashSet<int>();
		private static readonly Queue<int> frontier = new Queue<int>();
		private static readonly List<int> leaks = new List<int>();

		/// <summary>stage ten's runs as (u, v) pairs, laid with the site: Wire and Gas Pipe.</summary>
		private static readonly List<int[]> livingWire = new List<int[]>();

		private static readonly List<int[]> livingPipe = new List<int[]>();

		/// <summary>stage ten's Cot origin cells.</summary>
		private static readonly List<int> cotCells = new List<int>();

		private static Game game;
		private static bool hasSite;
		private static int originX;
		private static int originY;
		private static int dir;
		private static int reached;
		private static float sinceTick = TickSeconds;
		private static float breathable;
		private static int innerDoorCell = -1;
		private static int outerDoorCell = -1;
		private static int airCell = -1;
		private static string lastLine = "HABGUIDE not started";
		private static string lastPower = "-";

		/// <summary>The step the player is on (1..10), 11 once the crew lives in the hab, 0 before the guide starts.</summary>
		internal static int Step => hasSite ? reached : 0;

		/// <summary>For <see cref="MarsStageGuide"/>: the site is known (loaded from the asteroid's tag or picked).</summary>
		internal static bool HasSite => hasSite;

		/// <summary>For <see cref="MarsStageGuide"/>: +1 when u runs to the right in the world, -1 when mirrored.</summary>
		internal static int SiteDir => dir;

		/// <summary>For <see cref="MarsStageGuide"/>: the far wall's u (the room runs u3..FarWallU - 1).</summary>
		internal const int FarWallU = FarU;

		/// <summary>For <see cref="MarsStageGuide"/>: the world cell at (u, v) of the site, or -1 off the grid.</summary>
		internal static int SiteCell(int u, int v)
		{
			return hasSite ? CellAt(originX, originY, dir, u, v) : -1;
		}

		/// <summary>For <see cref="MarsStageGuide"/>: the inner door's cell, -1 before the site.</summary>
		internal static int InnerDoorCell => innerDoorCell;

		/// <summary>For <see cref="MarsStageGuide"/>: oxygen over every room cell, kg.</summary>
		internal static float RoomO2Kg()
		{
			return RoomOxygenKg();
		}

		/// <summary>A focus object for the cards of a step: a canister for step, the inner door at the end, else the lander door.</summary>
		internal static GameObject Focus;

		/// <summary>From <see cref="MarsTutorials"/>' pass. <paramref name="started"/>: T-20 has been shown.</summary>
		internal static void Tick(WorldContainer mars, float seconds, bool started, bool finished)
		{
			if (Game.Instance != game)
			{
				game = Game.Instance;
				Reset();
				LoadSite(mars);
			}
			if (finished)
			{
				if (ghosts.Count > 0 || marks.Count > 0)
				{
					ClearGhosts();
				}
				return;
			}
			sinceTick += seconds;
			if (sinceTick < TickSeconds)
			{
				return;
			}
			float dt = sinceTick;
			sinceTick = 0f;
			if (!hasSite)
			{
				if (!started || !PickSite(mars))
				{
					return;
				}
			}
			Advance(dt);
			WatchCrew(dt);
			ShowGhosts();
		}

		private static void Reset()
		{
			suitO2Cycle = -1;
			sweepBinPrioLogged = false;
			// "Cots before warm": diagnostic cache never gates assignment after load.
			cotResults.Clear();
			swapCell = -1;
			swapDoneT = -1f;
			parts.Clear();
			deadLogged.Clear();
			crewSince = 0f;
			roomCells.Clear();
			footprint.Clear();
			roofCells.Clear();
			ghosts.Clear();
			marks.Clear();
			leaks.Clear();
			hasSite = false;
			reached = 1;
			breathable = 0f;
			innerDoorCell = outerDoorCell = airCell = -1;
			innerOpenS = outerOpenS = bothOpenS = 0f;
			innerOpens = outerOpens = 0;
			innerWasOpen = outerWasOpen = false;
			Focus = null;
			lastLine = "HABGUIDE not started";
			lastPower = "-";
		}

		private static void LoadSite(WorldContainer mars)
		{
			KPrefabID id = mars != null ? mars.GetComponent<KPrefabID>() : null;
			if (id == null)
			{
				return;
			}
			foreach (Tag tag in id.Tags)
			{
				string name = tag.Name;
				if (name == null || !name.StartsWith(SiteTagPrefix, StringComparison.Ordinal))
				{
					continue;
				}
				string[] f = name.Substring(SiteTagPrefix.Length).Split('.');
				int x, y, d;
				if (f.Length == 3 && int.TryParse(f[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out x)
					&& int.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out y)
					&& int.TryParse(f[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out d) && (d == 1 || d == -1))
				{
					SetSite(x, y, d);
					Debug.Log(Log + "site loaded (" + x + "," + y + ") dir " + d);
					return;
				}
			}
		}

		private static int Cell(int u, int v)
		{
			return Grid.XYToCell(originX + dir * u, originY + v);
		}

		private static int CellAt(int x, int y, int d, int u, int v)
		{
			int cx = x + d * u;
			int cy = y + v;
			return cx >= 0 && cy >= 0 && cx < Grid.WidthInCells && cy < Grid.HeightInCells ? Grid.XYToCell(cx, cy) : -1;
		}

		/// <summary>The cells that must be open: both door columns, the chamber and the room.</summary>
		private static IEnumerable<KeyValuePair<int, int>> OpenUV()
		{
			for (int v = 0; v < 2; v++)
			{
				yield return new KeyValuePair<int, int>(0, v);
				yield return new KeyValuePair<int, int>(1, v);
				yield return new KeyValuePair<int, int>(2, v);
			}
			for (int u = 3; u < FarU; u++)
			{
				for (int v = 0; v < RoomH; v++)
				{
					yield return new KeyValuePair<int, int>(u, v);
				}
			}
		}

		/// <summary>Tiles with the step that builds them: the room shell (2) and the chamber (4).</summary>
		private static IEnumerable<KeyValuePair<int, KeyValuePair<int, int>>> TileUV()
		{
			for (int u = 2; u <= FarU; u++)
			{
				yield return Uv(2, u, -1);
				yield return Uv(2, u, RoomH);
			}
			for (int v = 2; v < RoomH; v++)
			{
				yield return Uv(2, 2, v);
			}
			for (int v = 0; v < RoomH; v++)
			{
				yield return Uv(2, FarU, v);
			}
			yield return Uv(4, 0, -1);
			yield return Uv(4, 1, -1);
			yield return Uv(4, 0, 2);
			yield return Uv(4, 1, 2);
		}

		private static KeyValuePair<int, KeyValuePair<int, int>> Uv(int step, int u, int v)
		{
			return new KeyValuePair<int, KeyValuePair<int, int>>(step, new KeyValuePair<int, int>(u, v));
		}

		private static ClustercraftExteriorDoor LanderDoor()
		{
			foreach (WorldContainer w in ClusterManager.Instance.WorldContainers)
			{
				ClustercraftExteriorDoor door = w.IsModuleInterior ? ExteriorDoorAir.DoorIntoWorld(w.id) : null;
				if (door != null)
				{
					return door;
				}
			}
			return null;
		}

		/// <summary>
		/// Search both sides of the door's exterior cell, gaps from one through MaxGap and floor rows
		/// within one row of the door. Every footprint cell must be on Mars and free of buildings. Score
		/// candidates as ten times the required digs, plus open tile cells still to build, plus gap
		/// length; choose the lowest score. Count digs in interior rock and every planned tile cell,
		/// including the floor, because each creates debris to sweep.
		/// </summary>
		private static bool PickSite(WorldContainer mars)
		{
			ClustercraftExteriorDoor door = LanderDoor();
			if (door == null || mars == null)
			{
				return false;
			}
			int outside = door.GetComponent<NavTeleporter>().GetCell();
			int ox, oy;
			Grid.CellToXY(outside, out ox, out oy);
			int bestCost = int.MaxValue, bestX = 0, bestY = 0, bestDir = 0;
			foreach (int d in new[] { 1, -1 })
			{
				for (int gap = 1; gap <= MaxGap; gap++)
				{
					for (int dy = -MaxRise; dy <= MaxRise; dy++)
					{
						int x = ox + d * gap, y = oy + dy;
						int cost = SiteCost(mars, x, y, d, outside);
						if (cost >= 0 && cost + gap < bestCost)
						{
							bestCost = cost + gap;
							bestX = x;
							bestY = y;
							bestDir = d;
						}
					}
				}
			}
			if (bestDir == 0)
			{
				lastLine = "HABGUIDE no site beside the door at " + Grid.CellToXY(outside);
				Debug.Log(Log + lastLine);
				return false;
			}
			KPrefabID id = mars.GetComponent<KPrefabID>();
			if (id != null)
			{
				id.AddTag(new Tag(SiteTagPrefix + bestX.ToString(CultureInfo.InvariantCulture) + "." + bestY.ToString(CultureInfo.InvariantCulture)
					+ "." + bestDir.ToString(CultureInfo.InvariantCulture)), serialize: true);
			}
			SetSite(bestX, bestY, bestDir);
			Debug.Log(Log + "site picked (" + bestX + "," + bestY + ") dir " + bestDir + " cost " + bestCost + ", door outside "
				+ Grid.CellToXY(outside) + ", parts " + parts.Count);
			return true;
		}

		private static int SiteCost(WorldContainer mars, int x, int y, int d, int outside)
		{
			// The habitat needs a solid floor and a walkable path from the lander door to the outer-door approach
			// cell. Test the approach with both doors excluded from the route so the player can reach construction
			// without crossing an unfinished airlock.
			for (int u = 0; u <= FarU; u++)
			{
				int f = CellAt(x, y, d, u, -1);
				if (f < 0 || Grid.Objects[f, (int)ObjectLayer.Building] != null
					|| Grid.Objects[f, (int)ObjectLayer.FoundationTile] != null)
				{
					return -1;
				}
				if (Grid.Solid[f])
				{
					continue;
				}
				int g = CellAt(x, y, d, u, -2);
				if (g < 0 || !Grid.Solid[g] || Grid.Objects[g, (int)ObjectLayer.Building] != null
					|| Grid.Objects[g, (int)ObjectLayer.FoundationTile] != null)
				{
					return -1;
				}
			}
			// The cell before the outer door at floor height, or one lower where the floor is laid on the ground (above):
			// a Duplicant steps up one cell onto the chamber floor.
			int approach = CellAt(x, y, d, -1, 0), approachLow = CellAt(x, y, d, -1, -1);
			if ((approach < 0 || !Reachable(approach)) && (approachLow < 0 || !Reachable(approachLow)))
			{
				return -1;
			}
			int cost = 0;
			var cells = new List<int>();
			foreach (KeyValuePair<int, int> uv in OpenUV())
			{
				int c = CellAt(x, y, d, uv.Key, uv.Value);
				if (!FreeCell(mars, c, outside))
				{
					return -1;
				}
				if (Grid.Solid[c] && uv.Key != 0 && uv.Key != 2)
				{
					cost += 10;
				}
				cells.Add(c);
			}
			foreach (KeyValuePair<int, KeyValuePair<int, int>> t in TileUV())
			{
				int c = CellAt(x, y, d, t.Value.Key, t.Value.Value);
				if (!FreeCell(mars, c, outside))
				{
					return -1;
				}
				// "Site + sweep order": a Tile ordered over rock queues its own dig (SetSite) and
				// leaves half the cell's mass to sweep, so a rock Tile cell costs a dig (x10, as an inside dig); an open one
				// costs 1, the Tile still to build.
				cost += Grid.Solid[c] ? 10 : 1;
			}
			return cost;
		}

		/// <summary>True when any living Duplicant's navigator can reach the cell (PathProber over the lander door's
		/// NavTeleporter); with no Duplicant to ask, true.</summary>
		private static bool Reachable(int cell)
		{
			bool asked = false;
			foreach (MinionIdentity m in Components.LiveMinionIdentities.Items)
			{
				Navigator nav = m != null ? m.GetComponent<Navigator>() : null;
				if (nav == null)
				{
					continue;
				}
				asked = true;
				if (nav.CanReach(cell))
				{
					return true;
				}
			}
			return !asked;
		}

		/// <summary>On Mars, not the door's own cells, nothing built or ordered there, no liquid, not unbreakable.</summary>
		private static bool FreeCell(WorldContainer mars, int c, int outside)
		{
			if (c < 0 || !Grid.IsValidBuildingCell(c) || Grid.WorldIdx[c] != mars.id || c == outside || c == Grid.CellAbove(outside))
			{
				return false;
			}
			if (Grid.Objects[c, (int)ObjectLayer.Building] != null || Grid.Objects[c, (int)ObjectLayer.FoundationTile] != null
				|| Grid.Objects[c, (int)ObjectLayer.Backwall] != null)
			{
				return false;
			}
			return !Grid.IsLiquid(c) && !(Grid.Solid[c] && Grid.Element[c] != null && (Grid.Element[c].state & Element.State.Unbreakable) != 0);
		}

		private static void SetSite(int x, int y, int d)
		{
			parts.Clear();
			roomCells.Clear();
			footprint.Clear();
			roofCells.Clear();
			livingWire.Clear();
			livingPipe.Clear();
			cotCells.Clear();
			originX = x;
			originY = y;
			dir = d;
			hasSite = true;
			reached = 1;
			foreach (KeyValuePair<int, int> uv in OpenUV())
			{
				int c = Cell(uv.Key, uv.Value);
				footprint.Add(c);
				if (uv.Key >= 3)
				{
					roomCells.Add(c);
				}
				// Tiles and doors ordered over rock queue their own digs. Add explicit dig marks only to
				// interior cells that no planned building covers; door columns u0 and u2 are excluded. Show
				// these marks with the wall orders.
				if (uv.Key != 0 && uv.Key != 2)
				{
					parts.Add(new Part { Kind = Kind.Dig, Step = 2, Cell = c });
				}
			}
			foreach (KeyValuePair<int, KeyValuePair<int, int>> t in TileUV())
			{
				parts.Add(new Part { Kind = Kind.Tile, Step = t.Key, Cell = Cell(t.Value.Key, t.Value.Value) });
				if (t.Value.Value == RoomH)
				{
					roofCells.Add(Cell(t.Value.Key, t.Value.Value));
				}
			}
			innerDoorCell = Cell(2, 0);
			outerDoorCell = Cell(0, 0);
			airCell = Cell(5, 0);
			parts.Add(new Part { Kind = Kind.Door, Step = 3, Cell = innerDoorCell });
			parts.Add(new Part { Kind = Kind.Door, Step = 5, Cell = outerDoorCell });
			var wired = new HashSet<int>();
			foreach (int[] path in WirePaths)
			{
				for (int i = 0; i < path.Length; i += 2)
				{
					int c = Cell(path[i], path[i + 1]);
					if (wired.Add(c))
					{
						parts.Add(new Part { Kind = Kind.Wire, Step = PowerStep, Cell = c });
					}
				}
			}
			for (int i = 0; i < SolarUV.Length; i += 2)
			{
				parts.Add(new Part { Kind = Kind.Solar, Step = PowerStep, Cell = Cell(SolarUV[i], SolarUV[i + 1]) });
			}
			parts.Add(new Part { Kind = Kind.Battery, Step = PowerStep, Cell = Cell(BatteryUV[0], BatteryUV[1]) });
			for (int i = 0; i < LadderUV.Length; i += 2)
			{
				parts.Add(new Part { Kind = Kind.Ladder, Step = PowerStep, Cell = Cell(LadderUV[i], LadderUV[i + 1]) });
			}
			LayLiving();
		}

		/// <summary>A 2-wide building's origin u for the cells {a, a + 1}: the left one in the world (BuildingDef width 2
		/// covers origin and origin + 1 in x), so on a mirrored site it is a + 1.</summary>
		private static int OriginU(int a)
		{
			return dir > 0 ? a : a + 1;
		}

		/// <summary>Step's parts (see the class summary). The pump's power port is its origin's column one up and its
		/// output the other column one up (GasPumpConfig, offsets (0,1) and (1,1) in the world).</summary>
		private static void LayLiving()
		{
			int pumpO = OriginU(PumpU);
			int pumpOut = dir > 0 ? PumpU + 1 : PumpU;
			int top = PumpV + 1;
			var row = new List<int>();
			for (int u = 2; u <= pumpO; u++)
			{
				row.Add(u);
				row.Add(top);
			}
			livingWire.Add(row.ToArray());
			foreach (int u in LockerU)
			{
				livingWire.Add(new[] { u, top, u, 2, u, 1, u, 0 });
			}
			livingWire.Add(new[] { PumpU, top, PumpU + 1, top, Battery2UV[0], top, Battery2UV[0], 2, Battery2UV[0], 1,
				Battery2UV[0], Battery2UV[1] });
			int heaterO = OriginU(HeaterU);
			livingWire.Add(new[] { heaterO, top, heaterO, 2, heaterO, 1, heaterO, 0 });
			var pipe = new List<int> { pumpOut, top, pumpOut, 2, pumpOut, 1, pumpOut, 0 };
			for (int u = pumpOut - 1; u >= LockerU[0]; u--)
			{
				pipe.Add(u);
				pipe.Add(0);
			}
			livingPipe.Add(pipe.ToArray());

			var seen = new HashSet<int>();
			foreach (int[] path in livingWire)
			{
				for (int i = 0; i < path.Length; i += 2)
				{
					int c = Cell(path[i], path[i + 1]);
					if (seen.Add(c))
					{
						parts.Add(new Part { Kind = Kind.Wire, Step = LivingStep, Cell = c });
					}
				}
			}
			seen.Clear();
			foreach (int[] path in livingPipe)
			{
				for (int i = 0; i < path.Length; i += 2)
				{
					int c = Cell(path[i], path[i + 1]);
					if (seen.Add(c))
					{
						parts.Add(new Part { Kind = Kind.Pipe, Step = LivingStep, Cell = c });
					}
				}
			}
			parts.Add(new Part { Kind = Kind.Marker, Step = SuitStep, Cell = Cell(MarkerU, 0) });
			foreach (int u in LockerU)
			{
				parts.Add(new Part { Kind = Kind.Locker, Step = SuitStep, Cell = Cell(u, 0) });
			}
			foreach (int u in CotU)
			{
				int c = Cell(OriginU(u), 0);
				cotCells.Add(c);
				parts.Add(new Part { Kind = Kind.Cot, Step = LivingStep, Cell = c });
			}
			parts.Add(new Part { Kind = Kind.Pump, Step = LivingStep, Cell = Cell(pumpO, PumpV) });
			parts.Add(new Part { Kind = Kind.Battery, Step = LivingStep, Cell = Cell(Battery2UV[0], Battery2UV[1]) });
			parts.Add(new Part { Kind = Kind.Heater, Step = LivingStep, Cell = Cell(heaterO, 0) });
		}

		/// <summary>Step's Wire and Battery are the Copper crate's; step's are the hab kit's Titanium Alloy, which Wire and Battery take (ALL_METALS, tag Metal).</summary>
		private static Tag PowerMetal(Part p)
		{
			return p.Step == LivingStep ? new Tag(HabAlloy.Id) : SimHashes.Copper.CreateTag();
		}

		/// <summary>The Checkpoint's turn: FlipH when its docks (+u) lie to its right in the world.</summary>
		private static Orientation MarkerOrientation => dir > 0 ? Orientation.FlipH : Orientation.Neutral;

		/// <summary>The building on <paramref name="cell"/>'s Building layer, finished, with a <typeparamref name="T"/>.</summary>
		private static bool CompleteWith<T>(int cell) where T : Component
		{
			GameObject go = Grid.Objects[cell, (int)ObjectLayer.Building];
			return Complete(go) && go.GetComponent<T>() != null;
		}

		/// <summary>stage ten's last test: every living Duplicant owns one of the hab's Cots (its Ownables Bed slot).</summary>
		private static bool CrewInHabCots(out string state)
		{
			var cots = new HashSet<GameObject>();
			foreach (int c in cotCells)
			{
				GameObject go = Grid.Objects[c, (int)ObjectLayer.Building];
				if (Complete(go))
				{
					cots.Add(go);
				}
			}
			int crew = 0, housed = 0;
			foreach (MinionIdentity m in Components.LiveMinionIdentities.Items)
			{
				if (m == null)
				{
					continue;
				}
				crew++;
				if (cots.Contains(BedOf(m)))
				{
					housed++;
				}
			}
			state = "crew " + crew + " in hab cots " + housed + "/" + cots.Count;
			return crew > 0 && housed == crew;
		}

		/// <summary>The bed a Duplicant owns (Ownables slot Bed), or null.</summary>
		private static GameObject BedOf(MinionIdentity m)
		{
			MinionAssignablesProxy proxy = m.assignableProxy != null ? m.assignableProxy.Get() : null;
			Ownables own = proxy != null ? proxy.GetComponent<Ownables>() : null;
			AssignableSlotInstance slot = own != null ? own.GetSlot(Db.Get().AssignableSlots.Bed) : null;
			return slot != null && slot.assignable != null ? slot.assignable.gameObject : null;
		}

		private static readonly Dictionary<MinionIdentity, string> cotResults = new Dictionary<MinionIdentity, string>();

		// "Cots before warm": log each Duplicant's result only when it changes.
		private static void LogCotResult(MinionIdentity m, string result)
		{
			if (!cotResults.TryGetValue(m, out string previous) || previous != result)
			{
				cotResults[m] = result;
				Debug.Log(Log + "AssignCots " + m.name + " " + result);
			}
		}

		/// <summary>For the self-check, what a player does in each Cot's side screen: gives each Duplicant without a hab
		/// Cot a free one (Ownable.Assign lets go of the bed it had, Ownable).</summary>
		private static string AssignCots()
		{
			var free = new List<Assignable>();
			var taken = new HashSet<GameObject>();
			foreach (MinionIdentity m in Components.LiveMinionIdentities.Items)
			{
				GameObject bed = m != null ? BedOf(m) : null;
				if (bed != null)
				{
					taken.Add(bed);
				}
			}
			foreach (int c in cotCells)
			{
				GameObject go = Grid.Objects[c, (int)ObjectLayer.Building];
				Assignable a = Complete(go) ? go.GetComponent<Assignable>() : null;
				if (a != null && !taken.Contains(go))
				{
					free.Add(a);
				}
			}
			var sb = new System.Text.StringBuilder();
			var cots = new HashSet<int>(cotCells);
			foreach (MinionIdentity m in Components.LiveMinionIdentities.Items)
			{
				GameObject bed = m != null ? BedOf(m) : null;
				if (m == null) continue;
				if (bed != null && cots.Contains(Grid.PosToCell(bed)))
				{
					LogCotResult(m, "owns Cot cell " + Grid.PosToCell(bed));
					continue;
				}
				if (free.Count == 0)
				{
					LogCotResult(m, "no free hab Cot");
					sb.Append(" | ").Append(m.name).Append(" no free hab Cot");
					continue;
				}
				Assignable a = free[0];
				free.RemoveAt(0);
				a.Assign(m);
				// "Cots before warm": report the actual ownership after assignment.
				LogCotResult(m, BedOf(m) == a.gameObject ? "owns Cot cell " + Grid.PosToCell(a) : "assignment failed cell " + Grid.PosToCell(a));
				sb.Append(" | ").Append(m.name).Append(" given Cot at ").Append(Grid.CellToXY(Grid.PosToCell(a)));
			}
			return sb.ToString();
		}

		/// <summary>
		/// A part is built when its cell holds a completed building of the required kind; a dig is complete when
		/// its cell is open. Tile parts require finished Hab Panels. Plain Tiles and natural rock cannot insulate
		/// the room sufficiently for the 120 W heater.
		/// </summary>
		private static bool Built(Part p)
		{
			switch (p.Kind)
			{
				case Kind.Dig:
					return !Grid.Solid[p.Cell] || IsDoorAt(p.Cell, true);
				case Kind.Tile:
					GameObject tile = Grid.Objects[p.Cell, (int)ObjectLayer.FoundationTile];
					return tile != null && tile.GetComponent<BuildingComplete>() != null
						&& tile.PrefabID() == (Tag)HabPanelConfig.Id;
				case Kind.Solar:
					return Complete(Grid.Objects[p.Cell, (int)ObjectLayer.Building]) && Grid.Objects[p.Cell, (int)ObjectLayer.Building].GetComponent<global::SolarPanel>() != null;
				case Kind.Battery:
					return Complete(Grid.Objects[p.Cell, (int)ObjectLayer.Building]) && Grid.Objects[p.Cell, (int)ObjectLayer.Building].GetComponent<global::Battery>() != null;
				case Kind.Wire:
					return Complete(Grid.Objects[p.Cell, (int)ObjectLayer.Wire]);
				case Kind.Ladder:
					return Complete(Grid.Objects[p.Cell, (int)ObjectLayer.Building]) && Grid.Objects[p.Cell, (int)ObjectLayer.Building].GetComponent<global::Ladder>() != null;
				case Kind.Cot:
					return CompleteWith<Sleepable>(p.Cell);
				case Kind.Marker:
					return CompleteWith<SuitMarker>(p.Cell);
				case Kind.Locker:
					return CompleteWith<SuitLocker>(p.Cell);
				case Kind.Pump:
					return CompleteWith<Pump>(p.Cell);
				case Kind.Heater:
					return CompleteWith<SpaceHeater>(p.Cell);
				case Kind.Pipe:
					return Complete(Grid.Objects[p.Cell, (int)ObjectLayer.GasConduit]);
				default:
					return IsDoorAt(p.Cell, true);
			}
		}

		internal static bool Complete(GameObject go)
		{
			return go != null && go.GetComponent<BuildingComplete>() != null;
		}

		/// <summary>An order or building on the Building layer whose prefab id starts with <paramref name="id"/> (an
		/// order's is the id + "UnderConstruction"; "Battery" also takes the Medium and Smart Battery).</summary>
		internal static bool BuildingStartsWith(int cell, string id)
		{
			GameObject go = Grid.Objects[cell, (int)ObjectLayer.Building];
			return go != null && go.PrefabID().Name.StartsWith(id, StringComparison.Ordinal);
		}

		/// <summary>Ordered: the player's order (or the building) of the part's kind is on its cell, so its ghost can go.</summary>
		private static bool Ordered(Part p)
		{
			switch (p.Kind)
			{
				case Kind.Dig:
					return Built(p) || Grid.Objects[p.Cell, (int)ObjectLayer.DigPlacer] != null;
				case Kind.Tile:
					return Built(p) || Grid.Objects[p.Cell, (int)ObjectLayer.FoundationTile] != null;
				case Kind.Solar:
					return BuildingStartsWith(p.Cell, SolarPanelConfig.ID);
				case Kind.Battery:
					return BuildingStartsWith(p.Cell, BatteryConfig.ID);
				case Kind.Wire:
					return Grid.Objects[p.Cell, (int)ObjectLayer.Wire] != null;
				case Kind.Ladder:
					return BuildingStartsWith(p.Cell, LadderConfig.ID);
				case Kind.Cot:
					return BuildingStartsWith(p.Cell, BedConfig.ID);
				case Kind.Marker:
					return BuildingStartsWith(p.Cell, SuitMarkerConfig.ID);
				case Kind.Locker:
					return BuildingStartsWith(p.Cell, SuitLockerConfig.ID);
				case Kind.Pump:
					return BuildingStartsWith(p.Cell, GasPumpConfig.ID);
				case Kind.Heater:
					return BuildingStartsWith(p.Cell, SpaceHeaterConfig.ID);
				case Kind.Pipe:
					return Grid.Objects[p.Cell, (int)ObjectLayer.GasConduit] != null;
				default:
					return IsDoorAt(p.Cell, false);
			}
		}

		private static Door DoorAt(int cell)
		{
			GameObject go = Grid.Objects[cell, (int)ObjectLayer.Building];
			return go != null ? go.GetComponent<Door>() : null;
		}

		private static bool IsDoorAt(int cell, bool finished)
		{
			GameObject go = Grid.Objects[cell, (int)ObjectLayer.Building];
			if (go == null)
			{
				return false;
			}
			string id = go.PrefabID().Name;
			if (finished)
			{
				return go.GetComponent<BuildingComplete>() != null && (id == PressureDoorConfig.ID || id == ManualPressureDoorConfig.ID);
			}
			return id.StartsWith(PressureDoorConfig.ID, StringComparison.Ordinal) || id.StartsWith(ManualPressureDoorConfig.ID, StringComparison.Ordinal);
		}

		/// <summary>The building or construction site of <paramref name="step"/>'s first part not yet built, or null.</summary>
		private static GameObject FirstUnbuilt(int step)
		{
			foreach (Part p in parts)
			{
				if (p.Step == step && !Built(p))
				{
					return Grid.Objects[p.Cell, (int)ObjectLayer.Building];
				}
			}
			return null;
		}

		/// <summary>A new SuitLocker waits in empty.notconfigured, and CanDropOffSuit is false until isConfigured
		/// (SuitLocker); only the dock's side screen configures it (SuitLockerSideScreen).
		/// Each built hab dock not yet configured gets ConfigNoSuit (SuitLocker), as a player presses
		/// "No suit", so the crew can drop their suits in it. A dock already configured, by the player too, is left alone.</summary>
		private static void ConfigureDocks()
		{
			foreach (Part p in parts)
			{
				if (p.Kind != Kind.Locker || !Built(p))
				{
					continue;
				}
				SuitLocker l = Grid.Objects[p.Cell, (int)ObjectLayer.Building].GetComponent<SuitLocker>();
				if (l != null && l.smi != null && !l.smi.sm.isConfigured.Get(l.smi))
				{
					l.ConfigNoSuit();
					Debug.Log(Log + "dock at " + p.Cell + " configured: no suit (drop-off)");
				}
			}
		}

		private static bool StepBuilt(int step)
		{
			foreach (Part p in parts)
			{
				if (p.Step == step && !Built(p))
				{
					return false;
				}
			}
			return true;
		}

		// picks "Sweep during step", "Build power during sweep", "Cots before warm": one cycle-stamped line per transition, including steps passed in one tick.
		private static void SetStep(int next)
		{
			Debug.Log(Log + "step " + reached + " -> " + next + " cycle "
				+ (GameClock.Instance.GetTime() / 600f).ToString("F2"));
			reached = next;
		}

		// "Build power during sweep": do not toggle an already queued door order.
		private static void HoldDoor(Door door, Door.ControlState state)
		{
			if (door != null && door.RequestedState != state)
			{
				door.QueueStateChange(state);
			}
		}

		private static void Advance(float dt)
		{
			ClustercraftExteriorDoor landerDoor = LanderDoor();
			Focus = landerDoor != null ? landerDoor.gameObject : null;
			leaks.Clear();
			// "Build power during sweep": a heater built early uses the same safe target.
			if (reached >= 7) SetHeaterTarget();
			while (reached <= 5 && StepBuilt(reached))
			{
				SetStep(reached + 1);
			}
			if (reached == 6 && Sealed())
			{
				SetStep(7);
			}
			if (reached == 7)
			{
				Focus = Canister() ?? Focus;
				if (RoomOxygenKg() >= AirArrivedKg)
				{
					SetStep(8);
				}
			}
			if (reached == 8)
			{
				Door inner = DoorAt(innerDoorCell);
				Door outer = DoorAt(outerDoorCell);
				// "Build power during sweep": lock via normal door chores during the hold;
				// pending construction cannot cross either door. RequestedState survives save/reload.
				// Inner first: its Toggle chore (Door) is reached through the chamber, so an outer door locked
				// first would leave it unreachable from outside and the hold could never start.
				// "Docks at step + probe": the Checkpoint and docks stand before the doors
				// lock, so the crew can leave the suits in the hab and breathe its air (see SuitStep).
				ConfigureDocks();
				bool suitsReady = StepBuilt(SuitStep);
				if (!suitsReady)
				{
					HoldDoor(inner, Door.ControlState.Auto);
					HoldDoor(outer, Door.ControlState.Auto);
					Focus = FirstUnbuilt(SuitStep) ?? Focus;
				}
				else
				{
					HoldDoor(inner, Door.ControlState.Locked);
					if (inner != null && inner.CurrentState == Door.ControlState.Locked)
					{
						HoldDoor(outer, Door.ControlState.Locked);
					}
				}
				bool shut = suitsReady && inner != null && outer != null && !inner.IsOpen() && !outer.IsOpen()
					&& inner.CurrentState == Door.ControlState.Locked && outer.CurrentState == Door.ControlState.Locked;
				breathable = shut && RoomBreathable() ? breathable + dt : 0f;
				if (suitsReady && inner != null)
				{
					Focus = inner.gameObject;
				}
				if (breathable >= BreathableHoldSeconds)
				{
					HoldDoor(inner, Door.ControlState.Auto);
					HoldDoor(outer, Door.ControlState.Auto);
					SetStep(PowerStep);
					Debug.Log(Log + "hab holds air: every standing cell breathes Safe air for " + breathable.ToString("F0") + " s, doors shut");
				}
			}
			if (reached == PowerStep)
			{
				Door inner = DoorAt(innerDoorCell);
				if (inner != null)
				{
					Focus = inner.gameObject;
				}
				if (HabPowered(out lastPower))
				{
					SetStep(LivingStep);
					Debug.Log(Log + "hab has power: both doors on " + lastPower);
				}
			}
			if (reached == LivingStep)
			{
				Door inner = DoorAt(innerDoorCell);
				if (inner != null)
				{
					Focus = inner.gameObject;
				}
				string housed;
				bool built = StepBuilt(LivingStep);
				bool home = CrewInHabCots(out housed);
				lastPower = (built ? "built" : "building") + ", " + housed;
				if (built && home)
				{
					SetStep(LastStep + 1);
					Debug.Log(Log + "the crew lives in the hab: " + housed);
				}
			}
			lastLine = Line();
		}

		/// <summary>
		/// Step: both doors take their power from one circuit (the door's own EnergyConsumer.CircuitID, which the game
		/// sets every 200 ms from CircuitManager.GetCircuitID, EnergyConsumer, and powers the door by), and that
		/// circuit holds at least two Solar Panels and a Battery (CircuitManager.GetGeneratorsOnCircuit and
		/// GetBatteriesOnCircuit, CircuitManager,748). A Manual Pressure Door takes no power, so it never passes.
		/// </summary>
		private static bool HabPowered(out string state)
		{
			EnergyConsumer inner = DoorConsumer(innerDoorCell);
			EnergyConsumer outer = DoorConsumer(outerDoorCell);
			if (inner == null || outer == null)
			{
				state = (inner == null ? "inner" : "outer") + " door has no power input";
				return false;
			}
			ushort id = inner.CircuitID;
			if (id == ushort.MaxValue || outer.CircuitID != id)
			{
				state = "doors on circuits " + CircuitName(inner.CircuitID) + "/" + CircuitName(outer.CircuitID);
				return false;
			}
			int panels = 0, batteries = 0;
			try
			{
				List<global::Generator> generators = Game.Instance.circuitManager.GetGeneratorsOnCircuit(id);
				if (generators != null)
				{
					foreach (global::Generator g in generators)
					{
						if (g != null && g.GetComponent<global::SolarPanel>() != null)
						{
							panels++;
						}
					}
				}
				List<global::Battery> list = Game.Instance.circuitManager.GetBatteriesOnCircuit(id);
				batteries = list != null ? list.Count : 0;
			}
			catch (ArgumentOutOfRangeException)
			{
				// The door's id is from the last 200 ms pass, which also grows the circuit list (CircuitManager):
				// a guard, not a path.
				state = "circuit " + id + " not counted yet";
				return false;
			}
			state = "circuit " + id + " panels " + panels + " batteries " + batteries;
			return panels >= 2 && batteries >= 1;
		}

		private static EnergyConsumer DoorConsumer(int cell)
		{
			Door door = DoorAt(cell);
			return door != null ? door.GetComponent<EnergyConsumer>() : null;
		}

		private static string CircuitName(ushort id)
		{
			return id == ushort.MaxValue ? "none" : id.ToString(CultureInfo.InvariantCulture);
		}

		/// <summary>stage six: a flood over open cells from the room's middle stays inside the footprint. Leak cells are kept for ghosts.</summary>
		private static bool Sealed()
		{
			visited.Clear();
			frontier.Clear();
			int start = Cell(5, 1);
			if (Grid.Solid[start])
			{
				return false;
			}
			visited.Add(start);
			frontier.Enqueue(start);
			int seen = 0;
			while (frontier.Count > 0 && seen < MaxFloodCells)
			{
				int c = frontier.Dequeue();
				seen++;
				if (!footprint.Contains(c))
				{
					leaks.Add(c);
					continue;
				}
				foreach (int n in new[] { Grid.CellAbove(c), Grid.CellBelow(c), Grid.CellLeft(c), Grid.CellRight(c) })
				{
					if (Grid.IsValidCell(n) && !Grid.Solid[n] && visited.Add(n))
					{
						frontier.Enqueue(n);
					}
				}
			}
			return leaks.Count == 0 && frontier.Count == 0;
		}

		private static float RoomOxygenKg()
		{
			float kg = 0f;
			foreach (int c in roomCells)
			{
				kg += MarsNotices.CellOxygenKg(c);
			}
			return kg;
		}

		/// <summary>
		/// Step: every room cell a Duplicant can stand on
		/// (open, solid below) can breathe by the game's own rule: a breather takes the best of its feet and head rows,
		/// one cell either side (GasBreatherFromWorldProvider, DEFAULT_BREATHABLE_OFFSETS). One of those cells
		/// at <see cref="OxygenGrade.Safe"/> is enough, so the room's Mars CO2 pooled on the floor does not fail it.
		/// </summary>
		private static bool RoomBreathable()
		{
			return UnbreathableStands(null) == 0;
		}

		/// <summary>Room cells a Duplicant can stand on but not breathe at; each is added to <paramref name="into"/> when given.</summary>
		private static int UnbreathableStands(List<int> into)
		{
			int bad = 0;
			foreach (int c in roomCells)
			{
				int below = Grid.CellBelow(c);
				if (Grid.Solid[c] || !Grid.IsValidCell(below) || !Grid.Solid[below] || CanBreatheAt(c))
				{
					continue;
				}
				bad++;
				if (into != null)
				{
					into.Add(c);
				}
			}
			return bad;
		}

		private static bool CanBreatheAt(int feet)
		{
			foreach (CellOffset o in GasBreatherFromWorldProvider.DEFAULT_BREATHABLE_OFFSETS)
			{
				int c = Grid.OffsetCell(feet, o);
				if (Grid.IsValidCell(c) && !Grid.Solid[c] && AtmosphereFacade.Assess(c).Oxygen == OxygenGrade.Safe)
				{
					return true;
				}
			}
			return false;
		}

		/// <summary>A loose oxygen canister in a lander world (NoseFurnish lays them as Oxygen chunks on the nose floor).</summary>
		private static GameObject Canister()
		{
			foreach (Pickupable p in Components.Pickupables.Items)
			{
				if (p == null || p.storage != null)
				{
					continue;
				}
				PrimaryElement pe = p.PrimaryElement;
				if (pe == null || pe.ElementID != SimHashes.Oxygen)
				{
					continue;
				}
				WorldContainer w = p.GetMyWorld();
				if (w != null && w.IsModuleInterior)
				{
					return p.gameObject;
				}
			}
			return null;
		}

		private static void ShowGhosts()
		{
			foreach (Part p in parts)
			{
				bool want = p.Step == reached && !Ordered(p) && !DigWaitsForRoof(p);
				GameObject g;
				bool have = ghosts.TryGetValue(Key(p), out g) && g != null;
				if (want && !have)
				{
					g = MakeGhost(p);
					if (g != null)
					{
						ghosts[Key(p)] = g;
					}
				}
				else if (!want && have)
				{
					UnityEngine.Object.Destroy(g);
					ghosts.Remove(Key(p));
				}
			}
			foreach (GameObject m in marks)
			{
				if (m != null)
				{
					UnityEngine.Object.Destroy(m);
				}
			}
			marks.Clear();
			if (reached == 6)
			{
				for (int i = 0; i < leaks.Count && i < 8; i++)
				{
					marks.Add(Square(leaks[i], Assets.GetSprite("cursorIcon"), LeakTint, "leak"));
				}
			}
			if (reached == 7 && airCell >= 0)
			{
				Element o2 = ElementLoader.FindElementByHash(SimHashes.Oxygen);
				global::Tuple<Sprite, Color> icon = o2 != null ? Def.GetUISprite(o2) : null;
				marks.Add(Square(airCell, icon != null ? icon.first : null, AirTint, "air"));
			}
		}

		/// <summary>One ghost per cell and kind: a port cell holds a Wire ghost and a Solar or Battery one, a dock cell a
		/// Wire, a Pipe and a dock.</summary>
		private static int Key(Part p)
		{
			return p.Cell * 16 + (int)p.Kind;
		}

		private static GameObject MakeGhost(Part p)
		{
			switch (p.Kind)
			{
				case Kind.Dig:
					return Square(p.Cell, Assets.GetSprite("icon_action_dig"), DigTint, "dig");
				case Kind.Tile:
					BuildingDef tile = Assets.GetBuildingDef(HabPanelConfig.Id);
					return Square(p.Cell, tile != null ? tile.GetUISprite() : null, TileTint, "tile");
				case Kind.Solar:
					return Preview(SolarPanelConfig.ID, p.Cell, PowerTint, "solar");
				case Kind.Battery:
					return Preview(BatteryConfig.ID, p.Cell, PowerTint, "battery");
				case Kind.Wire:
					BuildingDef wire = Assets.GetBuildingDef(WireConfig.ID);
					return Square(p.Cell, wire != null ? wire.GetUISprite() : null, PowerTint, "wire");
				case Kind.Ladder:
					BuildingDef ladder = Assets.GetBuildingDef(LadderConfig.ID);
					return Square(p.Cell, ladder != null ? ladder.GetUISprite() : null, TileTint, "ladder");
				case Kind.Cot:
					return Preview(BedConfig.ID, p.Cell, TileTint, "cot");
				case Kind.Marker:
					return Preview(SuitMarkerConfig.ID, p.Cell, DoorTint, "checkpoint");
				case Kind.Locker:
					return Preview(SuitLockerConfig.ID, p.Cell, DoorTint, "dock");
				case Kind.Pump:
					return Preview(GasPumpConfig.ID, p.Cell, AirTint, "pump");
				case Kind.Heater:
					return Preview(SpaceHeaterConfig.ID, p.Cell, PowerTint, "heater");
				case Kind.Pipe:
					BuildingDef pipe = Assets.GetBuildingDef(GasConduitConfig.ID);
					return Square(p.Cell, pipe != null ? pipe.GetUISprite() : null, AirTint, "pipe");
				default:
					return Preview(PressureDoorConfig.ID, p.Cell, DoorTint, "door");
			}
		}

		/// <summary>A one-cell tinted sprite, drawn as BackwallSelectionObject.CreateHoverCursor draws its cursor (:52-61).</summary>
		internal static GameObject Square(int cell, Sprite sprite, Color tint, string what)
		{
			if (sprite == null)
			{
				sprite = Assets.GetSprite("cursorIcon");
			}
			var go = new GameObject("Mod3HabGhost_" + what);
			Vector3 pos = Grid.CellToPosCCC(cell, Grid.SceneLayer.FXFront);
			go.transform.SetPosition(pos);
			SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
			sr.sprite = sprite;
			sr.color = tint;
			sr.sortingOrder = 1;
			if (sprite != null)
			{
				Vector2 size = sprite.bounds.size;
				float s = 0.9f / Mathf.Max(0.01f, Mathf.Max(size.x, size.y));
				go.transform.localScale = new Vector3(s, s, 1f);
			}
			return go;
		}

		/// <summary>A building's own build preview at its origin cell, as BuildTool.OnActivateTool makes its cursor ghost (BuildTool).</summary>
		internal static GameObject Preview(string defId, int cell, Color tint, string what)
		{
			BuildingDef def = Assets.GetBuildingDef(defId);
			if (def == null || def.BuildingPreview == null)
			{
				return null;
			}
			Vector3 pos = Grid.CellToPosCBC(cell, def.SceneLayer);
			GameObject go = GameUtil.KInstantiate(def.BuildingPreview, pos, Grid.SceneLayer.Ore, (GameObject)null, "Mod3HabGhost_" + what,
				LayerMask.NameToLayer("Place"));
			KBatchedAnimController anim = go.GetComponent<KBatchedAnimController>();
			if (anim != null)
			{
				anim.visibilityType = KAnimControllerBase.VisibilityType.Always;
				anim.isMovable = true;
				anim.Offset = def.GetVisualizerOffset();
				anim.TintColour = tint;
			}
			go.SetActive(true);
			go.transform.SetPosition(pos);
			if (anim != null)
			{
				anim.SetLayer(LayerMask.NameToLayer("Place"));
			}
			return go;
		}

		private static void ClearGhosts()
		{
			foreach (GameObject g in ghosts.Values)
			{
				if (g != null)
				{
					UnityEngine.Object.Destroy(g);
				}
			}
			ghosts.Clear();
			foreach (GameObject m in marks)
			{
				if (m != null)
				{
					UnityEngine.Object.Destroy(m);
				}
			}
			marks.Clear();
		}

		private static string Line()
		{
			int built = 0, ordered = 0, of = 0;
			foreach (Part p in parts)
			{
				if (p.Step != reached)
				{
					continue;
				}
				of++;
				if (Built(p))
				{
					built++;
				}
				if (Ordered(p))
				{
					ordered++;
				}
			}
			return "HABGUIDE site (" + originX + "," + originY + ") dir " + dir + " step " + reached + " built " + built + "/" + of
				+ " ordered " + ordered + " ghosts " + ghosts.Count + " marks " + marks.Count + " leaks " + leaks.Count
				+ " roomO2 " + RoomOxygenKg().ToString("F2") + "kg breathable " + breathable.ToString("F0") + "s power " + lastPower;
		}

		/// <summary>Self-check probe (live <c>call</c>): the guide's state in one line.</summary>
		/// <summary>
		/// Live probe for the suit deaths: every SuitLocker (world, marker state, stored suit) and every
		/// Duplicant's suit tank. The urgent return chore needs suitMarkerState == HasMarker (SuitLocker, set at
		/// :699-731) and the tank under 25% (SuitTank).
		/// </summary>
		internal static string SuitStatus()
		{
			var sb = new System.Text.StringBuilder("SUITS");
			foreach (SuitLocker l in UnityEngine.Object.FindObjectsByType<SuitLocker>(FindObjectsSortMode.None))
			{
				object state = HarmonyLib.Traverse.Create(l).Field("suitMarkerState").GetValue();
				KPrefabID stored = l.GetStoredOutfit();
				sb.Append(" | locker ").Append(l.name).Append(" w").Append(l.gameObject.GetMyWorldId())
					.Append(" cell ").Append(Grid.PosToCell(l)).Append(" marker ").Append(state)
					.Append(stored != null ? " suit " + stored.GetComponent<SuitTank>()?.PercentFull().ToString("P0", CultureInfo.InvariantCulture) : " empty");
			}
			foreach (MinionIdentity m in Components.LiveMinionIdentities.Items)
			{
				Equipment eq = m.GetEquipment();
				AssignableSlotInstance slot = eq != null ? eq.GetSlot(Db.Get().AssignableSlots.Suit) : null;
				SuitTank tank = slot != null && slot.assignable != null ? slot.assignable.GetComponent<SuitTank>() : null;
				sb.Append(" | ").Append(m.name).Append(" w").Append(m.GetMyWorldId())
					.Append(tank != null ? " tank " + tank.PercentFull().ToString("P0", CultureInfo.InvariantCulture) : " no suit");
			}
			return sb.ToString();
		}

		internal static string Status()
		{
			return hasSite ? Line() : lastLine;
		}

		/// <summary>
		/// Self-check driver (live <c>call</c>): orders every part of the current step as the player would, Tiles and doors
		/// in Titanium Alloy through <see cref="HabAlloy.OrderAt"/> (BuildingDef.TryPlace), the power step's panels in the
		/// site kit's Glass and its Battery and Wire in its Copper, digs through DigTool.PlaceDig (DigTool). Returns
		/// what it ordered.
		/// </summary>
		/// <summary> "Roof first, then dig": an inside dig is shown and ordered only once every roof Tile
		/// is built, so the roof goes up while Duplicants still stand on the rock.</summary>
		private static bool DigWaitsForRoof(Part p)
		{
			if (p.Kind != Kind.Dig)
			{
				return false;
			}
			foreach (Part r in parts)
			{
				if (r.Kind == Kind.Tile && roofCells.Contains(r.Cell) && !Built(r))
				{
					return true;
				}
			}
			return false;
		}

		/// <summary>Live probe: every part not built yet, with its building's main status (why it waits).</summary>
		internal static string Parts()
		{
			var sb = new System.Text.StringBuilder("PARTS step " + reached);
			foreach (Part p in parts)
			{
				if (Built(p))
				{
					continue;
				}
				int x, y;
				Grid.CellToXY(p.Cell, out x, out y);
				sb.Append(" | ").Append(p.Kind).Append(" s").Append(p.Step).Append(" (").Append(x).Append(",").Append(y).Append(")");
				GameObject o = Grid.Objects[p.Cell, (int)(p.Kind == Kind.Tile ? ObjectLayer.FoundationTile : p.Kind == Kind.Dig ? ObjectLayer.DigPlacer
					: p.Kind == Kind.Wire ? ObjectLayer.Wire : p.Kind == Kind.Pipe ? ObjectLayer.GasConduit : ObjectLayer.Building)];
				KSelectable sel = o != null ? o.GetComponent<KSelectable>() : null;
				if (sel == null)
				{
					sb.Append(" none");
					continue;
				}
				StatusItemGroup.Entry main = sel.GetStatusItem(Db.Get().StatusItemCategories.Main);
				sb.Append(" ").Append(main.item != null ? main.item.Id : "-");
				if (sel.HasStatusItem(Db.Get().BuildingStatusItems.ConstructionUnreachable))
				{
					sb.Append(" UNREACHABLE");
				}
			}
			return sb.ToString();
		}

		// "Build power during sweep": vanilla support/access checks; vanilla fetches conserve material.
		private static bool EarlyBuildable(Part p)
		{
			string id = p.Kind == Kind.Wire ? WireConfig.ID : p.Kind == Kind.Battery ? BatteryConfig.ID
				: p.Kind == Kind.Solar ? SolarPanelConfig.ID : p.Kind == Kind.Ladder ? LadderConfig.ID : SpaceHeaterConfig.ID;
			BuildingDef def = Assets.GetBuildingDef(id);
			string why;
			return def != null && Reachable(p.Cell)
				&& def.IsValidBuildLocation(null, p.Cell, Orientation.Neutral, false, out why);
		}

		internal static string OrderStep()
		{
			if (!hasSite)
			{
				return "HABGUIDE no site";
			}
			var sb = new System.Text.StringBuilder("ORDERSTEP " + reached);
			if (reached == 7 || reached == PowerStep)
			{
				ConnectWirePaths();
			}
			if (reached == 7 || reached == LivingStep)
			{
				MarsStageGuide.Connect(livingWire, WireConfig.ID);
				MarsStageGuide.Connect(livingPipe, GasConduitConfig.ID);
			}
			// "Cots before warm": construction is safe to order before occupancy;
			// other living equipment still waits for warmth, while the heater and its wire go first.
			string coldWhy = "";
			bool holdCold = reached == LivingStep && !RoomWarm(out coldWhy);
			if (holdCold)
			{
				sb.Append(" | heater first, others wait: " + coldWhy);
			}
			foreach (Part p in parts)
			{
				// "Build power during sweep": only ordering moves to step.
				bool early = reached == 7 && (p.Step == PowerStep
					|| (p.Step == LivingStep && (p.Kind == Kind.Heater || p.Kind == Kind.Wire)));
				// "Docks at step + probe": step orders its own parts (SuitStep), nothing else.
				if ((!early && p.Step != reached) || Ordered(p) || DigWaitsForRoof(p))
				{
					continue;
				}
				if (holdCold && p.Kind != Kind.Heater && p.Kind != Kind.Wire && p.Kind != Kind.Cot)
				{
					continue;
				}
				// "Build power during sweep": defer unsupported or inaccessible early sites.
				if (early && !EarlyBuildable(p))
				{
					continue;
				}
				int x, y;
				Grid.CellToXY(p.Cell, out x, out y);
				switch (p.Kind)
				{
					case Kind.Dig:
						sb.Append(" | dig (" + x + "," + y + ") " + (DigTool.PlaceDig(p.Cell) != null ? "placed" : "NOT placed"));
						break;
					case Kind.Tile:
						sb.Append(" | " + HabAlloy.OrderAt(HabPanelConfig.Id, x, y));
						break;
					case Kind.Solar:
						sb.Append(" | " + HabAlloy.OrderAt(SolarPanelConfig.ID, x, y, SimHashes.Glass.CreateTag()));
						break;
					case Kind.Battery:
						sb.Append(" | " + HabAlloy.OrderAt(BatteryConfig.ID, x, y, PowerMetal(p)));
						break;
					case Kind.Wire:
						sb.Append(" | " + HabAlloy.OrderAt(WireConfig.ID, x, y, PowerMetal(p)));
						break;
					case Kind.Ladder:
						sb.Append(" | " + HabAlloy.OrderAt(LadderConfig.ID, x, y));
						break;
					case Kind.Cot:
						sb.Append(" | " + HabAlloy.OrderAt(BedConfig.ID, x, y));
						break;
					case Kind.Marker:
						sb.Append(" | " + HabAlloy.OrderAt(SuitMarkerConfig.ID, x, y, SimHashes.Copper.CreateTag(), MarkerOrientation));
						break;
					case Kind.Locker:
						sb.Append(" | " + HabAlloy.OrderAt(SuitLockerConfig.ID, x, y, SimHashes.Copper.CreateTag()));
						break;
					case Kind.Pump:
						sb.Append(" | " + HabAlloy.OrderAt(GasPumpConfig.ID, x, y));
						break;
					case Kind.Heater:
						sb.Append(" | " + HabAlloy.OrderAt(SpaceHeaterConfig.ID, x, y));
						break;
					case Kind.Pipe:
						sb.Append(" | " + HabAlloy.OrderAt(GasConduitConfig.ID, x, y));
						break;
					default:
						sb.Append(" | " + HabAlloy.OrderAt(PressureDoorConfig.ID, x, y));
						break;
				}
				// "Build power during sweep": log actual dispatches once; existing orders skip this loop.
				if (Ordered(p)) Debug.Log(Log + "order " + p.Kind + " step " + p.Step + " during " + reached + " cell " + p.Cell);
				if (reached == 7) sb.Append(YieldToAir(p));
			}
			if (reached == 7) sb.Append(" | ").Append(OrderAir());
			// "Sweep during step": discover new excavation debris without re-marking it.
			if (reached >= 2 && reached <= 5)
			{
				string sweep = SweepRoom();
				if (sweep != null)
				{
					sb.Append(" | ").Append(sweep);
				}
			}
			// "Cots before warm": unrelated living parts do not delay ownership.
			if (reached == LivingStep && parts.TrueForAll(p => p.Kind != Kind.Cot || Built(p)))
			{
				sb.Append(RoomWarm(out string warm) ? " | assign" + AssignCots() : " | assign waits: " + warm);
			}
			return sb.ToString();
		}

		/// <summary>
		/// For the self-check's wire orders, what a player's drag does first (WireBuildTool.ApplyPathToConduitSystem,
		/// WireBuildTool, before BaseUtilityBuildTool.BuildPath places the orders:425-446): each adjacent pair
		/// of a run gets its order-side connection both ways, so the orders join into one run.
		/// </summary>
		/// <summary>Self-check probe and the WIRES log line : each step wire cell, (x,y), the built Wire's circuit (CircuitManager.GetCircuitID) and its
		/// connections, or "order"/"none".</summary>
		internal static string WireStatus()
		{
			if (!hasSite)
			{
				return "WIRES no site";
			}
			var sb = new System.Text.StringBuilder("WIRES");
			var seen = new HashSet<int>();
			foreach (int[] path in WirePaths)
			{
				for (int i = 0; i < path.Length; i += 2)
				{
					int c = Cell(path[i], path[i + 1]);
					if (!seen.Add(c))
					{
						continue;
					}
					GameObject go = Grid.Objects[c, (int)ObjectLayer.Wire];
					sb.Append(" | (").Append(c % Grid.WidthInCells).Append(",").Append(c / Grid.WidthInCells).Append(") ");
					if (go == null)
					{
						sb.Append("none");
					}
					else if (go.GetComponent<BuildingComplete>() == null)
					{
						sb.Append("order");
					}
					else
					{
						IUtilityItem item = go.GetComponent<KAnimGraphTileVisualizer>();
						sb.Append(CircuitName(Game.Instance.circuitManager.GetCircuitID(c))).Append(" ")
							.Append(item != null ? item.Connections.ToString() : "?");
					}
				}
			}
			return sb.ToString();
		}

		/// <summary>
		/// Joins the wire cells described by WirePaths. Visual-grid connections alone do not join the electrical
		/// circuits. Apply the same connection setup used by a built Wire so the doors, panels and batteries share
		/// a working network.
		/// </summary>
		private static void ConnectWirePaths()
		{
			MarsStageGuide.Connect(new List<int[]>(WirePaths), WireConfig.ID);
		}

		/// <summary>
		/// Step for the self-check, what the T-26 card tells the player to do: a canister already lying in the room is
		/// ordered emptied (Dumpable.ToggleDumping, Dumpable; its flag is private, read by Traverse); otherwise a
		/// loose one in the lander is ordered moved to the air cell (Movable.MoveToLocation, Movable, after
		/// CanMoveTo:280).
		/// </summary>
		private static string OrderAir()
		{
			string sweep = SweepRoom();
			if (sweep != null)
			{
				if (lastDebrisKg <= CanisterLeadKg && RoomCanister() == null)
				{
					return sweep + " | canister lead: " + MoveCanister();
				}
				return sweep;
			}
			GameObject here = RoomCanister();
			if (here != null)
			{
				Dumpable d = here.GetComponent<Dumpable>();
				if (d == null)
				{
					return "canister in room, no Dumpable";
				}
				if ((bool)HarmonyLib.Traverse.Create(d).Field("isMarkedForDumping").GetValue())
				{
					return "canister in room, empty already ordered";
				}
				d.ToggleDumping();
				// The supply line can cool oxygen to about 259 K even when the kit starts at 295 K.
				return "canister in room (" + here.GetComponent<PrimaryElement>().Mass.ToString("F1") + " kg "
					+ here.GetComponent<PrimaryElement>().Temperature.ToString("F1") + " K): empty ordered";
			}
			return MoveCanister();
		}

		/// <summary>
		/// Give the guide's construction orders basic priority 8 so the basic-priority-9 move chore can
		/// proceed while other duplicants build. At equal priority, Fetch ranks below Build, BuildFetch
		/// and GeneratePower, allowing construction to delay the move indefinitely. Lowering construction
		/// priority lets the master priority decide in favor of moving. Return an empty diagnostic suffix
		/// once an order has priority 8 or the cell has no order.
		/// </summary>
		private static string YieldToAir(Part p)
		{
			ObjectLayer layer;
			switch (p.Kind)
			{
				case Kind.Dig:
					layer = ObjectLayer.DigPlacer;
					break;
				case Kind.Tile:
					layer = ObjectLayer.FoundationTile;
					break;
				case Kind.Wire:
					layer = ObjectLayer.Wire;
					break;
				case Kind.Pipe:
					layer = ObjectLayer.GasConduit;
					break;
				default:
					layer = ObjectLayer.Building;
					break;
			}
			GameObject go = Grid.Objects[p.Cell, (int)layer];
			Prioritizable pr = go != null ? go.GetComponent<Prioritizable>() : null;
			if (pr == null || pr.GetMasterPriority() == AirYieldPriority)
			{
				return "";
			}
			pr.SetMasterPriority(AirYieldPriority);
			return " (yields basic " + AirYieldPriority.priority_value + ")";
		}

		/// <summary>stage seven's build orders, one below the canister move's <see cref="SweepBinPriority"/> (see YieldToAir).</summary>
		private static readonly PrioritySetting AirYieldPriority = new PrioritySetting(PriorityScreen.PriorityClass.basic, 8);

		/// <summary>
		/// Order the loose lander canister moved while the room is still being swept, once room debris is below
		/// this mass. Moving it can take a substantial part of a cycle. Dumping still waits until the room is
		/// clear so cold debris cannot absorb the supply's heat. Only the move order is brought forward.
		/// </summary>
		private const float CanisterLeadKg = 2000f;

		/// <summary>The room debris mass SweepRoom counted on its last call, 0 when the room held none.</summary>
		private static float lastDebrisKg;

		/// <summary>Orders the loose lander canister moved to the air cell (Movable.MoveToLocation, Movable, after
		/// CanMoveTo:280) and returns the line for ORDERSTEP 7.</summary>
		private static string MoveCanister()
		{
			GameObject loose = Canister();
			if (loose == null)
			{
				return "no loose canister in the lander";
			}
			Movable m = loose.GetComponent<Movable>();
			if (m == null)
			{
				return "canister has no Movable";
			}
			if (m.IsMarkedForMove)
			{
				// The engine's live-call echo cuts a result near 280 characters (run 50 Player.log), so the probes go to
				// Player.log whole as well.
				string probe = PickupProbe(loose) + ChoreProbe(m);
				Debug.Log(Log + "MOVEPROBE" + probe);
				return "canister move already ordered" + RaiseMovePriority(m) + probe;
			}
			if (!m.CanMoveTo(airCell))
			{
				return "CanMoveTo(" + airCell + ") false";
			}
			m.MoveToLocation(airCell);
			return "move ordered (" + loose.GetComponent<PrimaryElement>().Mass.ToString("F1") + " kg "
				+ loose.GetComponent<PrimaryElement>().Temperature.ToString("F1") + " K) to cell " + airCell + RaiseMovePriority(m);
		}

		/// <summary>Pickupable.reservations (Pickupable) is private; read for the PICKUP probe only.</summary>
		private static readonly System.Reflection.FieldInfo ReservationsField = typeof(Pickupable).GetField("reservations",
			System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

		/// <summary>
		/// PICKUP probe. CanPickup (ChorePreconditions)
		/// is !StoredPrivate && CouldBePickedUpByMinion (Pickupable: UnreservedFetchAmount > 0 or an own
		/// reservation, and no automation-only storage) && ChoreConsumer.CanReach (ChoreConsumer). This names
		/// each term's value so the next run shows which one fails. Read only; changes nothing.
		/// </summary>
		private static string PickupProbe(GameObject loose)
		{
			try
			{
				Pickupable p = loose.GetComponent<Pickupable>();
				if (p == null)
				{
					return " | PICKUP no Pickupable";
				}
				var sb = new System.Text.StringBuilder();
				sb.Append(" | PICKUP cell=").Append(p.cachedCell)
					.Append(" total=").Append(p.FetchTotalAmount.ToString("F1", CultureInfo.InvariantCulture))
					.Append(" reserved=").Append(p.ReservedAmount.ToString("F1", CultureInfo.InvariantCulture))
					.Append(" storedPrivate=").Append(p.KPrefabID.HasTag(GameTags.StoredPrivate))
					.Append(" storage=").Append(p.storage != null ? p.storage.name : "none");
				if (p.storage != null && p.storage.automatable != null)
				{
					sb.Append(" automationOnly=").Append(p.storage.automatable.GetAutomationOnly());
				}
				var list = ReservationsField != null ? ReservationsField.GetValue(p) as List<Pickupable.Reservation> : null;
				sb.Append(" reservers=[");
				if (list != null)
				{
					for (int i = 0; i < list.Count; i++)
					{
						KPrefabID who = KPrefabIDTracker.Get().GetInstance(list[i].reserverID);
						sb.Append(i > 0 ? "; " : "")
							.Append(who != null ? who.name : "id" + list[i].reserverID)
							.Append(' ').Append(list[i].amount.ToString("F1", CultureInfo.InvariantCulture))
							.Append(" t").Append(list[i].ticket);
					}
				}
				else
				{
					sb.Append("unreadable");
				}
				sb.Append("] reach:");
				foreach (MinionIdentity minion in Components.LiveMinionIdentities.Items)
				{
					ChoreConsumer c = minion.GetComponent<ChoreConsumer>();
					KPrefabID id = minion.GetComponent<KPrefabID>();
					sb.Append(' ').Append(minion.GetProperName()).Append('=')
						.Append(c != null && c.CanReach(p))
						.Append("/couldPick=").Append(id != null && p.CouldBePickedUpByMinion(id.InstanceID));
				}
				return sb.ToString();
			}
			catch (Exception e)
			{
				return " | PICKUP probe threw " + e.GetType().Name + ": " + e.Message;
			}
		}

		/// <summary>CancellableMove.fetchChore (CancellableMove) is private; read for the CHORE probe only.</summary>
		private static readonly System.Reflection.FieldInfo FetchChoreField = typeof(CancellableMove).GetField("fetchChore",
			System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

		/// <summary>One object for the CHORE probe: name, null/destroyed, cell, world, mass, storage, MarkedForMove.</summary>
		private static string Describe(object o)
		{
			Component c = o as Component;
			GameObject g = c != null ? c.gameObject : o as GameObject;
			if (o == null)
			{
				return "null";
			}
			if (g == null)
			{
				return "destroyed(" + o.GetType().Name + ")";
			}
			int cell = Grid.PosToCell(g);
			Pickupable p = g.GetComponent<Pickupable>();
			PrimaryElement pe = g.GetComponent<PrimaryElement>();
			return g.name + "#" + g.GetInstanceID() + " cell=" + cell + " w=" + (Grid.IsValidCell(cell) ? Grid.WorldIdx[cell].ToString() : "-")
				+ " kg=" + (pe != null ? pe.Mass.ToString("F1", CultureInfo.InvariantCulture) : "-")
				+ " storage=" + (p != null && p.storage != null ? p.storage.name : "none")
				+ " marked=" + g.HasTag(GameTags.MarkedForMove) + " storedPrivate=" + g.HasTag(GameTags.StoredPrivate);
		}

		/// <summary>
		/// CHORE probe: the loose 50 kg pile Canister returns
		/// passed every CanPickup term for all 3 crew while the driver's SWEEP showed the move chore failing CanPickup.
		/// The chore's CanPickup data is the Pickupable fixed at chore creation (MovePickupableChore), so this
		/// reads the placer's own chore (CancellableMove.fetchChore) and names that object, the chore's pickupablesource
		/// and every movable the placer still lists (CancellableMove). Read only; changes nothing.
		/// </summary>
		private static string ChoreProbe(Movable m)
		{
			try
			{
				Storage proxy = m.StorageProxy;
				CancellableMove placer = proxy != null ? proxy.GetComponent<CancellableMove>() : null;
				if (placer == null)
				{
					return " | CHORE no placer";
				}
				var sb = new System.Text.StringBuilder(" | CHORE placer#");
				sb.Append(placer.gameObject.GetInstanceID());
				MovePickupableChore chore = FetchChoreField != null ? FetchChoreField.GetValue(placer) as MovePickupableChore : null;
				if (chore == null)
				{
					sb.Append(" chore=null");
				}
				else
				{
					sb.Append(" driver=").Append(chore.driver != null ? chore.driver.name : "none");
					List<Chore.PreconditionInstance> pre = chore.GetPreconditions();
					for (int i = 0; i < pre.Count; i++)
					{
						if (pre[i].condition.id == ChorePreconditions.instance.CanPickup.id)
						{
							sb.Append(" canPickupData=[").Append(Describe(pre[i].data)).Append(']');
						}
					}
					sb.Append(" source=[").Append(chore.smi != null ? Describe(chore.smi.sm.pickupablesource.Get(chore.smi)) : "no smi").Append(']');
				}
				sb.Append(" movables=[");
				List<Ref<Movable>> list = placer.movingObjects;
				for (int i = 0; i < list.Count; i++)
				{
					sb.Append(i > 0 ? "; " : "").Append(Describe(list[i].Get()));
				}
				return sb.Append(']').ToString();
			}
			catch (Exception e)
			{
				return " | CHORE probe threw " + e.GetType().Name + ": " + e.Message;
			}
		}

		/// <summary>
		/// .
		/// From.6 every duplicant failed IsMoreSatisfyingEarly against basic-5 Build, BuildFetch and GeneratePower
		/// (ChorePreconditions). The move chore is a basic-5 Fetch (MovePickupableChore) whose master
		/// priority follows the move placer's Prioritizable (MovePickupableChore, StandardChoreBase).
		/// Personal priorities are equal by default (3, ChoreConsumer), so the master value decides, and the
		/// placer goes to the sweep bin's basic 9. The one CanMoveTo failure (.22) fell while the lander airlock drained
		/// with both doors Locked, which closes the lander until the cycle ends; that needs no change here.
		/// Returns the ORDERSTEP 7 suffix: empty once the placer already holds the priority.
		/// </summary>
		private static string RaiseMovePriority(Movable m)
		{
			Storage proxy = m.StorageProxy;
			Prioritizable pr = proxy != null ? proxy.GetComponent<Prioritizable>() : null;
			if (pr == null)
			{
				return " | move placer has no Prioritizable";
			}
			if (pr.GetMasterPriority() == SweepBinPriority)
			{
				return "";
			}
			pr.SetMasterPriority(SweepBinPriority);
			return " | move priority basic " + SweepBinPriority.priority_value;
		}

		/// <summary>
		/// Sweep debris out before admitting air. Loose Regolith and other dig products form a large thermal sink
		/// on the habitat floor. Build the outdoor sweep bin from the kit's Titanium Alloy so it does not compete
		/// with the room's rock cleanup. Wait for the room to clear before dumping the oxygen supply.
		/// </summary>
		private static string SweepRoom()
		{
			var debris = new List<Pickupable>();
			float debrisKg = 0f;
			foreach (Pickupable p in Components.Pickupables.Items)
			{
				if (p == null || p.storage != null || !roomCells.Contains(Grid.PosToCell(p))
					|| p.GetComponent<MinionIdentity>() != null || p.GetComponent<Clearable>() == null)
				{
					continue;
				}
				PrimaryElement pe = p.PrimaryElement;
				if (pe == null || pe.ElementID == SimHashes.Oxygen || pe.Element == null || !pe.Element.IsSolid)
				{
					continue;
				}
				debris.Add(p);
				debrisKg += pe.Mass;
			}
			lastDebrisKg = debrisKg;
			// "Sweep during step": prepare the bin even before the first dig drops debris.
			if (debris.Count == 0 && reached != 2)
			{
				return null;
			}
			var sb = new System.Text.StringBuilder("sweep first: ").Append(debris.Count).Append(" items ")
				.Append(debrisKg.ToString("F0")).Append(" kg in the room");
			GameObject bin = null;
			int binCell = -1;
			// Bin candidates: u -2..-10 from the outer door, each at v 0 then down to -3, because the ground outside steps
			// down and the 1x2 OnFloor bin needs a solid cell under it. The already-there test walks the same
			// cells, so a bin ordered at v<0 is found again on the next step and never ordered twice.
			for (int u = -2; u >= -10 && bin == null; u--)
			{
				for (int v = 0; v >= BinLowestV && bin == null; v--)
				{
					int c = Cell(u, v);
					if (Grid.IsValidCell(c) && BuildingStartsWith(c, StorageLockerConfig.ID))
					{
						bin = Grid.Objects[c, (int)ObjectLayer.Building];
						binCell = c;
					}
				}
			}
			// 0.5.118: the descending scan meets the 1x2 bin at its upper cell; the bin's own cell is its origin.
			if (bin != null)
			{
				binCell = Grid.PosToCell(bin);
			}
			if (bin == null)
			{
				string last = null;
				int tried = 0;
				for (int u = -2; u >= -10; u--)
				{
					for (int v = 0; v >= BinLowestV; v--)
					{
						int c = Cell(u, v);
						if (!Grid.IsValidCell(c) || !Reachable(c))
						{
							continue;
						}
						int x, y;
						Grid.CellToXY(c, out x, out y);
						string order = HabAlloy.OrderAtBuildable(StorageLockerConfig.ID, x, y);
						tried++;
						if (order.EndsWith(" placed", StringComparison.Ordinal))
						{
							// "Sweep during step": one line per placed bin.
							Debug.Log(Log + "sweep bin ordered step " + reached + " cell " + c);
							return sb.Append(" | bin u").Append(u).Append(" v").Append(v).Append(": ").Append(order).ToString();
						}
						last = order;
					}
				}
				return sb.Append(" | bin NOT ordered: no buildable floor cell in u -2..-10 v 0..").Append(BinLowestV)
					.Append(" (").Append(tried).Append(" tried; last ").Append(last ?? "none").Append(")").ToString();
			}
			if (!Complete(bin))
			{
				sb.Append(" | bin at ").Append(Grid.CellToXY(binCell)).Append(" not built yet");
				// Probe (run 63 bin never built, cause not in the log): the bin's main status and reachability,
				// as Parts() reports them for the hab's own parts.
				KSelectable binSel = bin.GetComponent<KSelectable>();
				if (binSel != null)
				{
					StatusItemGroup.Entry binMain = binSel.GetStatusItem(Db.Get().StatusItemCategories.Main);
					sb.Append(" status ").Append(binMain.item != null ? binMain.item.Id : "-");
					if (binSel.HasStatusItem(Db.Get().BuildingStatusItems.ConstructionUnreachable))
					{
						sb.Append(" UNREACHABLE");
					}
				}
				var byElement = new Dictionary<SimHashes, float>();
				foreach (Pickupable p in debris)
				{
					SimHashes e = p.PrimaryElement.ElementID;
					float kg;
					byElement.TryGetValue(e, out kg);
					byElement[e] = kg + p.PrimaryElement.Mass;
				}
				foreach (KeyValuePair<SimHashes, float> kv in byElement)
				{
					sb.Append(" | ").Append(kv.Key).Append(" ").Append(kv.Value.ToString("F0")).Append("kg");
				}
				// Probe (run 64: 3 t of room IgneousRock left to a place the log did not show): the same elements
				// outside the room on the hab's world, loose or in storage.
				float looseOut = 0f, stored = 0f;
				int world = Grid.WorldIdx[binCell];
				foreach (Pickupable p in Components.Pickupables.Items)
				{
					if (p == null || p.PrimaryElement == null || !byElement.ContainsKey(p.PrimaryElement.ElementID))
					{
						continue;
					}
					int pc = Grid.PosToCell(p);
					if (!Grid.IsValidCell(pc) || Grid.WorldIdx[pc] != world || (p.storage == null && roomCells.Contains(pc)))
					{
						continue;
					}
					if (p.storage != null)
					{
						stored += p.PrimaryElement.Mass;
					}
					else
					{
						looseOut += p.PrimaryElement.Mass;
					}
				}
				sb.Append(" | same elements outside room: loose ").Append(looseOut.ToString("F0")).Append("kg stored ")
					.Append(stored.ToString("F0")).Append("kg");
				ProbeUnbuiltBin(bin, binCell);
				return sb.ToString();
			}
			RaiseSweepBinPriority(bin, binCell);
			TreeFilterable filter = bin.GetComponent<TreeFilterable>();
			// "Sweep during step": count only new marks, preserving existing chores.
			int marked = 0;
			float markedKg = 0f;
			foreach (Pickupable p in debris)
			{
				Tag t = p.PrimaryElement.Element.tag;
				if (filter != null && !filter.AcceptedTags.Contains(t))
				{
					filter.AddTagToFilter(t);
				}
				// .
				// A sweep errand takes the debris item's own master priority (ClearableManager), not the bin's, and
				// the guide's builds are at basic 9 (HabAlloy). "Sweep at 9 (Recommended)":
				// room debris goes to basic 9; at equal priority Transport ranks above Build (ChoreTypes).
				Prioritizable debrisPriority = p.GetComponent<Prioritizable>();
				if (debrisPriority != null && debrisPriority.GetMasterPriority() != SweepBinPriority)
				{
					debrisPriority.SetMasterPriority(SweepBinPriority);
				}
				Clearable cl = p.GetComponent<Clearable>();
				if (!(bool)HarmonyLib.Traverse.Create(cl).Field("isMarkedForClear").GetValue())
				{
					cl.MarkForClear();
					marked++;
					markedKg += p.PrimaryElement.Mass;
				}
			}
			if (marked > 0) Debug.Log(Log + "sweep marks " + marked + " kg " + markedKg.ToString("F1") + " step " + reached);
			ProbeBuiltBin(bin, binCell, debris);
			return sb.Append(" | bin at ").Append(Grid.CellToXY(binCell)).Append(" | ").Append(marked).Append(" newly marked for sweeping").ToString();
		}

		/// <summary>
		/// The outdoor sweep bin's master priority, also the room debris marks' and the canister
		/// move placer's. "Site + sweep order": while step's shell is being built the sweep goes to
		/// basic 8, under the panels' basic 9. At equal master priority the sweep's StorageFetch and a panel's BuildFetch tie
		/// on chore type too (ChoreTypes, both 5000), so Chore.Precondition.Context.CompareTo took the nearer
		/// chore and duplicants on the planet swept before walking back through the airlock for alloy. The sweep still runs whenever no panel work is
		/// within reach. From step on it is basic 9 again, so step's orders at <see cref="AirYieldPriority"/> still
		/// yield to the canister move.
		/// </summary>
		private static PrioritySetting SweepBinPriority
		{
			get { return new PrioritySetting(PriorityScreen.PriorityClass.basic, reached == 2 ? 8 : 9); }
		}

		private static bool sweepBinPrioLogged;

		/// <summary>
		/// .: the built outdoor sweep bin goes to basic 9; the lander bin is not touched.
		/// Prioritizable.GetMasterPriority/SetMasterPriority (Prioritizable). Sets only when the value differs,
		/// and logs the first change.
		/// </summary>
		private static void RaiseSweepBinPriority(GameObject bin, int binCell)
		{
			Prioritizable pr = bin != null ? bin.GetComponent<Prioritizable>() : null;
			if (pr == null)
			{
				return;
			}
			// Enable Sweep Only on the bin. Its FetchChore then requires GameTags.Garbage, which stored
			// items lack, so it receives only debris that the guide has marked for sweeping.
			Storage sweepStore = bin.GetComponent<Storage>();
			if (sweepStore != null && !sweepStore.GetOnlyFetchMarkedItems())
			{
				sweepStore.SetOnlyFetchMarkedItems(true);
				Vector2I sxy = Grid.CellToXY(binCell);
				Debug.Log(Log + "SWEEPBIN sweep only on cell " + sxy.x + ", " + sxy.y);
			}
			PrioritySetting cur = pr.GetMasterPriority();
			if (cur == SweepBinPriority)
			{
				return;
			}
			pr.SetMasterPriority(SweepBinPriority);
			if (!sweepBinPrioLogged)
			{
				sweepBinPrioLogged = true;
				Vector2I xy = Grid.CellToXY(binCell);
				Debug.Log(Log + "SWEEPBIN priority " + cur.priority_value + " -> " + SweepBinPriority.priority_value
					+ " cell " + xy.x + ", " + xy.y);
			}
		}

		/// <summary>The lowest v SweepRoom tries for the sweep bin, below the outer door's floor row (0.5.116).</summary>
		private const int BinLowestV = -3;

		private const float BinProbeSeconds = 10f;
		private static float binProbeAt = float.NegativeInfinity;
		private static bool binFetchThrew, binReachThrew, rockThrew, binSiteThrew;

		/// <summary>
		/// LOG PROBES ONLY. Called from SweepRoom
		/// while the bin is unbuilt, at most once per BinProbeSeconds of game time; writes three game-log lines and changes
		/// nothing: BINFETCH (the fetch status items, Constructable.cs; mass in the bin's own Storage; Titanium Alloy per world
		/// from WorldInventory.GetAmount/GetTotalAmount, WorldInventory,186; loose alloy pickupables per world),
		/// BINREACH (MinionGroupProber.IsReachable, MinionGroupProber, for the bin cell and the one above; each
		/// Duplicant's world, cell and Navigator.GetNavigationCost, Navigator; the outer door's CurrentState, IsOpen,
		/// Door,851, and Grid.DupePassable of its cells) and ROCK allworlds (every Igneous Rock and Regolith
		/// pickupable on every world, loose or per storage). Each part catches its own exception and logs its type once.
		/// </summary>
		private static void ProbeUnbuiltBin(GameObject bin, int binCell)
		{
			float now;
			try
			{
				now = GameClock.Instance != null ? GameClock.Instance.GetTime() : 0f;
			}
			catch (Exception)
			{
				now = 0f;
			}
			if (now - binProbeAt < BinProbeSeconds && now >= binProbeAt)
			{
				return;
			}
			binProbeAt = now;
			try
			{
				Debug.Log(Log + "BINFETCH " + BinFetchProbe(bin));
			}
			catch (Exception e)
			{
				if (!binFetchThrew)
				{
					binFetchThrew = true;
					Debug.Log(Log + "BINFETCH probe threw " + e.GetType().Name);
				}
			}
			try
			{
				Debug.Log(Log + "BINSITE " + BinSiteProbe(bin, binCell));
			}
			catch (Exception e)
			{
				if (!binSiteThrew)
				{
					binSiteThrew = true;
					Debug.Log(Log + "BINSITE probe threw " + e.GetType().Name);
				}
			}
			try
			{
				Debug.Log(Log + "BINREACH " + BinReachProbe(binCell));
			}
			catch (Exception e)
			{
				if (!binReachThrew)
				{
					binReachThrew = true;
					Debug.Log(Log + "BINREACH probe threw " + e.GetType().Name);
				}
			}
			LogRockAllWorlds();
		}

		/// <summary>The ROCK allworlds line (<see cref="RockAllWorldsProbe"/>), shared by the unbuilt- and built-bin probes.</summary>
		private static void LogRockAllWorlds()
		{
			try
			{
				string rock = RockAllWorldsProbe();
				Debug.Log(Log + "ROCK allworlds " + (rock.Length > 600 ? rock.Substring(0, 600) + "..." : rock));
			}
			catch (Exception e)
			{
				if (!rockThrew)
				{
					rockThrew = true;
					Debug.Log(Log + "ROCK allworlds probe threw " + e.GetType().Name);
				}
			}
		}

		private static float builtProbeAt = float.NegativeInfinity;
		private static bool sweepReachThrew, suitDockThrew, sweepChoreThrew, binStateThrew;

		/// <summary>Cuts a probe line to the 700-char log budget.</summary>
		private static string Cap700(string s)
		{
			return s.Length > 690 ? s.Substring(0, 690) + "..." : s;
		}

		/// <summary>
		/// LOG PROBES ONLY. Called from SweepRoom once the bin is built, at most once per BinProbeSeconds of game time; changes
		/// nothing. SWEEPREACH: each live Duplicant's world, suit (the CREW line's Suit-slot SuitTank test), current chore
		/// type and Navigator.GetNavigationCost (Navigator) to the bin cell and to the first still-marked debris item.
		/// SUITDOCK: every SuitLocker's world, cell, stored suit and its tank, CanDropOffSuit, GetPartiallyChargedOutfit,
		/// Operational, EnergyConsumer.IsPowered and the ConduitConsumer's connection and stored mass; then every registered
		/// suit marker's suit/locker counts (Grid.suitMarkers, Grid, as UpdateSuitMarker set them). ROCK allworlds as
		/// for the unbuilt bin. SWEEPCHORE: the room's debris still marked for clear and the bin's stored mass and
		/// remaining capacity. Each part catches its own exception and logs its type once.
		/// </summary>
		private static void ProbeBuiltBin(GameObject bin, int binCell, List<Pickupable> debris)
		{
			float now;
			try
			{
				now = GameClock.Instance != null ? GameClock.Instance.GetTime() : 0f;
			}
			catch (Exception)
			{
				now = 0f;
			}
			if (now - builtProbeAt < BinProbeSeconds && now >= builtProbeAt)
			{
				return;
			}
			builtProbeAt = now;
			Pickupable firstMarked = null;
			int stillMarked = 0;
			float stillMarkedKg = 0f;
			try
			{
				foreach (Pickupable p in debris)
				{
					if (p == null)
					{
						continue;
					}
					Clearable cl = p.GetComponent<Clearable>();
					if (cl != null && (bool)HarmonyLib.Traverse.Create(cl).Field("isMarkedForClear").GetValue())
					{
						stillMarked++;
						stillMarkedKg += p.PrimaryElement != null ? p.PrimaryElement.Mass : 0f;
						if (firstMarked == null)
						{
							firstMarked = p;
						}
					}
				}
			}
			catch (Exception)
			{
				stillMarked = -1;
			}
			try
			{
				Debug.Log(Log + Cap700("SWEEPREACH " + SweepReachProbe(binCell, bin != null ? bin.GetComponent<Storage>() : null, firstMarked)));
			}
			catch (Exception e)
			{
				if (!sweepReachThrew)
				{
					sweepReachThrew = true;
					Debug.Log(Log + "SWEEPREACH probe threw " + e.GetType().Name);
				}
			}
			try
			{
				Debug.Log(Log + Cap700("SUITDOCK " + SuitDockProbe()));
			}
			catch (Exception e)
			{
				if (!suitDockThrew)
				{
					suitDockThrew = true;
					Debug.Log(Log + "SUITDOCK probe threw " + e.GetType().Name);
				}
			}
			LogRockAllWorlds();
			try
			{
				Storage st = bin != null ? bin.GetComponent<Storage>() : null;
				var sb = new System.Text.StringBuilder("SWEEPCHORE room debris ").Append(debris.Count).Append(" items, still marked ")
					.Append(stillMarked).Append(" (").Append(stillMarkedKg.ToString("F0", CultureInfo.InvariantCulture)).Append("kg)");
				if (firstMarked != null)
				{
					int fc = Grid.PosToCell(firstMarked);
					sb.Append(" first ").Append(firstMarked.PrimaryElement != null ? firstMarked.PrimaryElement.ElementID.ToString() : "-")
						.Append("@").Append(Grid.IsValidCell(fc) ? Grid.CellToXY(fc).ToString() : "-");
				}
				sb.Append(" | bin ").Append(Grid.CellToXY(binCell)).Append(" stored ")
					.Append(st != null ? st.MassStored().ToString("F1", CultureInfo.InvariantCulture) + "kg" : "none")
					.Append(" remaining ").Append(st != null ? st.RemainingCapacity().ToString("F1", CultureInfo.InvariantCulture) + "kg" : "-");
				Debug.Log(Log + Cap700(sb.ToString()));
			}
			catch (Exception e)
			{
				if (!sweepChoreThrew)
				{
					sweepChoreThrew = true;
					Debug.Log(Log + "SWEEPCHORE probe threw " + e.GetType().Name);
				}
			}
			try
			{
				LogBinStates(bin);
			}
			catch (Exception e)
			{
				if (!binStateThrew)
				{
					binStateThrew = true;
					Debug.Log(Log + "BINSTATE probe threw " + e.GetType().Name);
				}
			}
		}

		/// <summary>
		/// BINSTATE (log probe only): one line for the outdoor sweep bin and one for every other Storage Bin
		/// (prefab starting StorageLocker, the lander bay bin <see cref="BayBin.PrefabId"/>, or a name holding
		/// "Storage Bin") on any world: prefab, world, cell, Operational.IsFunctional/IsOperational, the Prioritizable
		/// master priority, the TreeFilterable accepted-tag count and whether it holds Regolith and IgneousRock, Storage
		/// MassStored/RemainingCapacity, whether StorageLocker.filteredStorage has a live FetchList2 (FilteredStorage
		/// private fetchList) with its order count and GetRemaining sum, and each live Duplicant's
		/// Navigator.GetNavigationCost(IApproachable) to the Storage (Navigator). Reads only.
		/// </summary>
		private static void LogBinStates(GameObject outdoorBin)
		{
			var seen = new HashSet<int>();
			Storage outdoor = outdoorBin != null ? outdoorBin.GetComponent<Storage>() : null;
			if (outdoor != null)
			{
				seen.Add(outdoor.GetInstanceID());
				Debug.Log(Log + Cap700("BINSTATE outdoor " + BinStateLine(outdoor)));
			}
			else
			{
				Debug.Log(Log + "BINSTATE outdoor none");
			}
			string bay = BayBin.PrefabId;
			foreach (Storage s in UnityEngine.Object.FindObjectsByType<Storage>(FindObjectsSortMode.None))
			{
				if (s == null || seen.Contains(s.GetInstanceID()))
				{
					continue;
				}
				string id = s.PrefabID().Name ?? "";
				string name = s.GetProperName() ?? "";
				if (!(id.StartsWith(StorageLockerConfig.ID, StringComparison.Ordinal) || id == bay || name.Contains("Storage Bin")))
				{
					continue;
				}
				seen.Add(s.GetInstanceID());
				string line;
				try
				{
					line = BinStateLine(s);
				}
				catch (Exception e)
				{
					line = id + " threw " + e.GetType().Name;
				}
				Debug.Log(Log + Cap700("BINSTATE other " + line));
			}
		}

		private static string BinStateLine(Storage s)
		{
			int cell = Grid.PosToCell(s);
			var sb = new System.Text.StringBuilder(s.PrefabID().Name ?? "-").Append(" w").Append(s.gameObject.GetMyWorldId()).Append(" ")
				.Append(Grid.IsValidCell(cell) ? Grid.CellToXY(cell).ToString() : "-");
			Operational op = s.GetComponent<Operational>();
			sb.Append(" func ").Append(op == null ? "-" : (op.IsFunctional ? "1" : "0"))
				.Append(" op ").Append(op == null ? "-" : (op.IsOperational ? "1" : "0"));
			Prioritizable pr = s.GetComponent<Prioritizable>();
			if (pr != null)
			{
				PrioritySetting ps = pr.GetMasterPriority();
				sb.Append(" prio ").Append(ps.priority_class).Append(" ").Append(ps.priority_value);
			}
			else
			{
				sb.Append(" prio -");
			}
			TreeFilterable tf = s.GetComponent<TreeFilterable>();
			HashSet<Tag> acc = tf != null ? tf.AcceptedTags : null;
			if (acc != null)
			{
				sb.Append(" tags ").Append(acc.Count)
					.Append(" regolith ").Append(acc.Contains(SimHashes.Regolith.CreateTag()) ? 1 : 0)
					.Append(" igneous ").Append(acc.Contains(SimHashes.IgneousRock.CreateTag()) ? 1 : 0);
			}
			else
			{
				sb.Append(" tags -");
			}
			sb.Append(" stored ").Append(s.MassStored().ToString("F1", CultureInfo.InvariantCulture))
				.Append(" remaining ").Append(s.RemainingCapacity().ToString("F1", CultureInfo.InvariantCulture));
			StorageLocker locker = s.GetComponent<StorageLocker>();
			if (locker == null)
			{
				sb.Append(" fetch nolocker");
			}
			else
			{
				object fs = HarmonyLib.Traverse.Create(locker).Field("filteredStorage").GetValue();
				FetchList2 fl = fs != null ? HarmonyLib.Traverse.Create(fs).Field("fetchList").GetValue() as FetchList2 : null;
				if (fs == null)
				{
					sb.Append(" fetch nofs");
				}
				else if (fl == null)
				{
					sb.Append(" fetch null");
				}
				else
				{
					float rem = 0f;
					Dictionary<Tag, float> r = fl.GetRemaining();
					if (r != null)
					{
						foreach (KeyValuePair<Tag, float> kv in r)
						{
							rem += kv.Value;
						}
					}
					sb.Append(" fetch live orders ").Append(fl.FetchOrders != null ? fl.FetchOrders.Count : -1)
						.Append(" remaining ").Append(rem.ToString("F1", CultureInfo.InvariantCulture));
				}
			}
			foreach (MinionIdentity m in Components.LiveMinionIdentities.Items)
			{
				if (m == null)
				{
					continue;
				}
				Navigator nav = m.GetComponent<Navigator>();
				sb.Append(" | ").Append(m.GetProperName()).Append(" w").Append(m.GetMyWorldId())
					.Append(" cost ").Append(nav != null ? nav.GetNavigationCost((IApproachable)s).ToString() : "nonav");
			}
			return sb.ToString();
		}

		private static string SweepReachProbe(int binCell, Storage binStorage, Pickupable firstMarked)
		{
			int itemCell = firstMarked != null ? Grid.PosToCell(firstMarked) : -1;
			var sb = new System.Text.StringBuilder("bin ").Append(Grid.CellToXY(binCell)).Append(" item ")
				.Append(Grid.IsValidCell(itemCell) ? Grid.CellToXY(itemCell).ToString() : "none");
			foreach (MinionIdentity m in Components.LiveMinionIdentities.Items)
			{
				if (m == null)
				{
					continue;
				}
				Equipment eq = m.GetEquipment();
				AssignableSlotInstance slot = eq != null ? eq.GetSlot(Db.Get().AssignableSlots.Suit) : null;
				SuitTank tank = slot != null && slot.assignable != null ? slot.assignable.GetComponent<SuitTank>() : null;
				Navigator nav = m.GetComponent<Navigator>();
				ChoreDriver driver = m.GetComponent<ChoreDriver>();
				Chore chore = driver != null ? driver.GetCurrentChore() : null;
				sb.Append(" | ").Append(m.GetProperName()).Append(" w").Append(m.GetMyWorldId())
					.Append(tank != null ? " suit" : " nosuit")
					// Check bin reachability through Navigator.GetNavigationCost(IApproachable). Check item
					// reachability through Workable.GetNavigationCost(navigator, cachedCell), as
					// ClearableManager.CollectAndSortClearables does.
					.Append(" bin ").Append(nav == null ? "nonav" : (binStorage != null ? nav.GetNavigationCost((IApproachable)binStorage).ToString() : "nostorage"))
					.Append(" item ").Append(nav != null && firstMarked != null ? firstMarked.GetNavigationCost(nav, firstMarked.cachedCell).ToString() : "-")
					.Append(" chore ").Append(chore != null ? chore.choreType.Id : "-");
			}
			return sb.ToString();
		}

		private static string SuitDockProbe()
		{
			var sb = new System.Text.StringBuilder();
			foreach (SuitLocker l in UnityEngine.Object.FindObjectsByType<SuitLocker>(FindObjectsSortMode.None))
			{
				if (l == null)
				{
					continue;
				}
				KPrefabID stored = l.GetStoredOutfit();
				SuitTank tank = stored != null ? stored.GetComponent<SuitTank>() : null;
				Operational op = l.GetComponent<Operational>();
				EnergyConsumer ec = l.GetComponent<EnergyConsumer>();
				ConduitConsumer cc = l.GetComponent<ConduitConsumer>();
				int lc = Grid.PosToCell(l);
				sb.Append(" | ").Append(l.PrefabID()).Append(" w").Append(l.gameObject.GetMyWorldId()).Append(" ")
					.Append(Grid.IsValidCell(lc) ? Grid.CellToXY(lc).ToString() : "-")
					.Append(stored == null ? " empty" : (tank != null ? " suit " + tank.PercentFull().ToString("P0", CultureInfo.InvariantCulture) : " suit notank"))
					.Append(" drop ").Append(l.CanDropOffSuit() ? 1 : 0)
					.Append(" charged ").Append(l.GetPartiallyChargedOutfit() != null ? 1 : 0)
					.Append(" op ").Append(op == null ? "-" : (op.IsOperational ? "1" : "0"))
					.Append(" pwr ").Append(ec == null ? "-" : (ec.IsPowered ? "1" : "0"))
					.Append(" o2in ").Append(cc == null ? "-" : (cc.IsConnected ? "1" : "0"))
					.Append(" o2 ").Append(cc == null ? "-" : cc.MassAvailable.ToString("F1", CultureInfo.InvariantCulture));
				// 0.5.118: the dock's own oxygen (its Storage), and its SuitLocker state (the _smi field, read without
				// the lazy smi getter so the probe never creates an instance).
				try
				{
					Storage ls = l.GetComponent<Storage>();
					sb.Append(" tank ").Append(ls == null ? "-" : ls.GetMassAvailable(SimHashes.Oxygen).ToString("F1", CultureInfo.InvariantCulture));
					var lsmi = HarmonyLib.Traverse.Create(l).Field("_smi").GetValue() as StateMachine.Instance;
					StateMachine.BaseState cur = lsmi != null ? lsmi.GetCurrentState() : null;
					sb.Append(" state ").Append(cur != null && cur.name != null ? cur.name : "-");
				}
				catch (Exception e)
				{
					sb.Append(" tank threw ").Append(e.GetType().Name);
				}
			}
			if (sb.Length == 0)
			{
				sb.Append("no lockers");
			}
			var markers = HarmonyLib.Traverse.Create(typeof(Grid)).Field("suitMarkers").GetValue() as IDictionary<int, Grid.SuitMarker>;
			if (markers == null)
			{
				return sb.Append(" | markers unreadable").ToString();
			}
			foreach (KeyValuePair<int, Grid.SuitMarker> kv in markers)
			{
				sb.Append(" | marker ").Append(Grid.IsValidCell(kv.Key) ? Grid.CellToXY(kv.Key).ToString() : kv.Key.ToString())
					.Append(" w").Append(Grid.IsValidCell(kv.Key) ? (int)Grid.WorldIdx[kv.Key] : -1)
					.Append(" charged ").Append(kv.Value.suitCount).Append(" empty ").Append(kv.Value.emptyLockerCount)
					.Append(" flags ").Append(kv.Value.flags);
			}
			return sb.ToString();
		}

		/// <summary>
		/// BINSITE: Grid.Solid and element of the cell under the bin and of both bin cells; the result and reason of
		/// BuildingDef.IsValidBuildLocation for the bin (the test Constructable gates the build chore on); whether the
		/// bin shows BuildingStatusItems.InvalidBuildingLocation (Constructable).
		/// </summary>
		private static string BinSiteProbe(GameObject bin, int binCell)
		{
			var sb = new System.Text.StringBuilder("bin ").Append(Grid.CellToXY(binCell));
			int[] cells = { Grid.CellBelow(binCell), binCell, Grid.CellAbove(binCell) };
			string[] names = { "under", "low", "high" };
			for (int i = 0; i < cells.Length; i++)
			{
				int c = cells[i];
				sb.Append(' ').Append(names[i]).Append(' ');
				if (!Grid.IsValidCell(c))
				{
					sb.Append("invalid");
					continue;
				}
				Element el = Grid.Element[c];
				sb.Append(Grid.CellToXY(c)).Append(" solid=").Append(Grid.Solid[c] ? 1 : 0)
					.Append(" el=").Append(el != null ? el.id.ToString() : "-");
			}
			BuildingDef def = Assets.GetBuildingDef(StorageLockerConfig.ID);
			string why = null;
			bool ok = def != null && def.IsValidBuildLocation(null, binCell, Orientation.Neutral, false, out why);
			sb.Append(" | buildable=").Append(ok ? 1 : 0).Append(" reason ").Append(ok ? "-" : (why ?? "no def"));
			KSelectable sel = bin.GetComponent<KSelectable>();
			sb.Append(" | InvalidBuildingLocation=")
				.Append(sel == null ? "-" : (sel.HasStatusItem(Db.Get().BuildingStatusItems.InvalidBuildingLocation) ? "1" : "0"));
			return sb.ToString();
		}

		private static string BinFetchProbe(GameObject bin)
		{
			var sb = new System.Text.StringBuilder();
			KSelectable sel = bin != null ? bin.GetComponent<KSelectable>() : null;
			Database.BuildingStatusItems bsi = Db.Get() != null ? Db.Get().BuildingStatusItems : null;
			if (sel != null && bsi != null)
			{
				sb.Append("MaterialsUnavailable=").Append(bsi.MaterialsUnavailable != null && sel.HasStatusItem(bsi.MaterialsUnavailable) ? 1 : 0)
					.Append(" WaitingForMaterials=").Append(bsi.WaitingForMaterials != null && sel.HasStatusItem(bsi.WaitingForMaterials) ? 1 : 0)
					.Append(" Unreachable=").Append(bsi.ConstructionUnreachable != null && sel.HasStatusItem(bsi.ConstructionUnreachable) ? 1 : 0);
			}
			else
			{
				sb.Append("no KSelectable/status db");
			}
			Storage st = bin != null ? bin.GetComponent<Storage>() : null;
			sb.Append(" | binStorage ").Append(st != null ? st.MassStored().ToString("F1") + "kg" : "none");
			Element alloyEl = ElementLoader.FindElementByHash(HabAlloy.Hash);
			if (alloyEl == null)
			{
				return sb.Append(" | no TitaniumAlloy element").ToString();
			}
			Tag alloy = alloyEl.tag;
			if (ClusterManager.Instance != null && ClusterManager.Instance.WorldContainers != null)
			{
				foreach (WorldContainer w in ClusterManager.Instance.WorldContainers)
				{
					if (w == null)
					{
						continue;
					}
					sb.Append(" | w").Append(w.id).Append(w.IsModuleInterior ? " interior" : "");
					WorldInventory inv = w.worldInventory;
					if (inv != null)
					{
						sb.Append(" alloy avail ").Append(inv.GetAmount(alloy, false).ToString("F0"))
							.Append("kg total ").Append(inv.GetTotalAmount(alloy, false).ToString("F0")).Append("kg");
					}
					else
					{
						sb.Append(" no inventory");
					}
				}
			}
			var looseN = new Dictionary<int, int>();
			var looseKg = new Dictionary<int, float>();
			foreach (Pickupable p in Components.Pickupables.Items)
			{
				if (p == null || p.storage != null)
				{
					continue;
				}
				PrimaryElement pe = p.PrimaryElement;
				if (pe == null || pe.ElementID != HabAlloy.Hash)
				{
					continue;
				}
				int pc = Grid.PosToCell(p);
				int w = Grid.IsValidCell(pc) ? (int)Grid.WorldIdx[pc] : -1;
				int n;
				float kg;
				looseN.TryGetValue(w, out n);
				looseKg.TryGetValue(w, out kg);
				looseN[w] = n + 1;
				looseKg[w] = kg + pe.Mass;
			}
			sb.Append(" | loose alloy:");
			if (looseN.Count == 0)
			{
				sb.Append(" none");
			}
			foreach (KeyValuePair<int, int> kv in looseN)
			{
				sb.Append(" w").Append(kv.Key).Append(" ").Append(kv.Value).Append("x ").Append(looseKg[kv.Key].ToString("F0")).Append("kg");
			}
			return sb.ToString();
		}

		private static string BinReachProbe(int binCell)
		{
			var sb = new System.Text.StringBuilder();
			int above = Grid.CellAbove(binCell);
			MinionGroupProber prober = MinionGroupProber.Get();
			if (prober != null)
			{
				sb.Append("reach bin ").Append(prober.IsReachable(binCell) ? 1 : 0)
					.Append(" above ").Append(Grid.IsValidCell(above) && prober.IsReachable(above) ? 1 : 0);
			}
			else
			{
				sb.Append("no prober");
			}
			foreach (MinionIdentity m in Components.LiveMinionIdentities.Items)
			{
				if (m == null)
				{
					continue;
				}
				int mc = Grid.PosToCell(m);
				Navigator nav = m.GetComponent<Navigator>();
				sb.Append(" | ").Append(m.GetProperName()).Append(" w")
					.Append(Grid.IsValidCell(mc) ? (int)Grid.WorldIdx[mc] : -1).Append(" ")
					.Append(Grid.IsValidCell(mc) ? Grid.CellToXY(mc).ToString() : "-")
					.Append(" cost ").Append(nav != null ? nav.GetNavigationCost(binCell).ToString() : "nonav");
			}
			Door outer = outerDoorCell >= 0 && Grid.IsValidCell(outerDoorCell) ? DoorAt(outerDoorCell) : null;
			if (outer == null)
			{
				return sb.Append(" | outer door none").ToString();
			}
			sb.Append(" | outer door ").Append(outer.CurrentState).Append(" open ").Append(outer.IsOpen() ? 1 : 0).Append(" pass");
			Building b = outer.GetComponent<Building>();
			int[] cells = b != null ? b.PlacementCells : null;
			if (cells != null)
			{
				foreach (int c in cells)
				{
					sb.Append(" ").Append(Grid.CellToXY(c)).Append("=").Append(Grid.IsValidCell(c) && Grid.DupePassable[c] ? 1 : 0);
				}
			}
			return sb.ToString();
		}

		private static string RockAllWorldsProbe()
		{
			var kgBy = new Dictionary<string, float>();
			var nBy = new Dictionary<string, int>();
			foreach (Pickupable p in Components.Pickupables.Items)
			{
				if (p == null)
				{
					continue;
				}
				PrimaryElement pe = p.PrimaryElement;
				if (pe == null || (pe.ElementID != SimHashes.IgneousRock && pe.ElementID != SimHashes.Regolith))
				{
					continue;
				}
				int pc = Grid.PosToCell(p);
				int w = Grid.IsValidCell(pc) ? (int)Grid.WorldIdx[pc] : -1;
				string key;
				if (p.storage != null)
				{
					int sc = Grid.PosToCell(p.storage);
					key = "w" + w + " " + pe.ElementID + " in " + p.storage.gameObject.name + "@"
						+ (Grid.IsValidCell(sc) ? Grid.CellToXY(sc).ToString() : "-");
				}
				else
				{
					key = "w" + w + " " + pe.ElementID + " loose" + (roomCells.Contains(pc) ? " room" : "");
				}
				float kg;
				int n;
				kgBy.TryGetValue(key, out kg);
				nBy.TryGetValue(key, out n);
				kgBy[key] = kg + pe.Mass;
				nBy[key] = n + 1;
			}
			if (kgBy.Count == 0)
			{
				return "none";
			}
			var sb = new System.Text.StringBuilder();
			foreach (KeyValuePair<string, float> kv in kgBy)
			{
				if (sb.Length > 0)
				{
					sb.Append(" | ");
				}
				sb.Append(kv.Key).Append(" ").Append(nBy[kv.Key]).Append("x ").Append(kv.Value.ToString("F0")).Append("kg");
			}
			return sb.ToString();
		}

		/// <summary>A loose oxygen canister lying on a room cell.</summary>
		private static GameObject RoomCanister()
		{
			foreach (Pickupable p in Components.Pickupables.Items)
			{
				if (p == null || p.storage != null)
				{
					continue;
				}
				PrimaryElement pe = p.PrimaryElement;
				if (pe != null && pe.ElementID == SimHashes.Oxygen && roomCells.Contains(Grid.PosToCell(p)))
				{
					return p.gameObject;
				}
			}
			return null;
		}

		/// <summary>CREW lines every this many game seconds while the guide runs (run 20261113-010651: a crew member died in
		/// the lander hatch mid-build with no line saying why).</summary>
		private const float CrewLogSeconds = 10f;

		private static float crewSince;

		/// <summary>The step AIR line's cadence.</summary>
		private const float AirLogSeconds = 30f;

		private static float airSince;

		private static string DoorState(string name, Door d)
		{
			if (d == null || !d.isSpawned)
			{
				return name + " -";
			}
			return name + " cur " + d.CurrentState + " req " + d.RequestedState + " open " + (d.IsOpen() ? "1" : "0");
		}

		/// <summary>Cold-source probe: seconds each airlock door
		/// was seen open, both at once, and how often each opened, sampled every guide tick (TickSeconds).</summary>
		private static float innerOpenS, outerOpenS, bothOpenS;
		private static int innerOpens, outerOpens;
		private static bool innerWasOpen, outerWasOpen;

		private static void WatchDoors(float dt)
		{
			Door inner = DoorAt(innerDoorCell);
			Door outer = DoorAt(outerDoorCell);
			// Door.controller is created in Door.OnSpawn (Door) and Door.IsOpen dereferences it (Door):
			// a door the guide just laid can be in Grid.Objects before its OnSpawn ran.
			bool i = inner != null && inner.isSpawned && inner.IsOpen();
			bool o = outer != null && outer.isSpawned && outer.IsOpen();
			if (i) innerOpenS += dt;
			if (o) outerOpenS += dt;
			if (i && o) bothOpenS += dt;
			if (i && !innerWasOpen) innerOpens++;
			if (o && !outerWasOpen) outerOpens++;
			innerWasOpen = i;
			outerWasOpen = o;
		}

		/// <summary>Self-check probe and the COLD log line: door open time and counts since load, the room's mass-weighted
		/// gas temperature, its coldest gas cell, the cells under the frigid line (AtmosphereFacade.FrigidAirK) and the
		/// airlock chamber's cell (u1 v0).</summary>
		/// <summary>stage ten's heater, once it stands, gets <see cref="HeaterTargetK"/> (see there).</summary>
		private static void SetHeaterTarget()
		{
			foreach (Part p in parts)
			{
				if (p.Kind != Kind.Heater)
				{
					continue;
				}
				GameObject go = Grid.Objects[p.Cell, (int)ObjectLayer.Building];
				SpaceHeater heater = go != null ? go.GetComponent<SpaceHeater>() : null;
				if (heater != null && heater.targetTemperature != HeaterTargetK)
				{
					heater.targetTemperature = HeaterTargetK;
					Debug.Log(Log + "heater target " + HeaterTargetK.ToString("F1") + " K");
				}
			}
		}

		/// <summary>The move-in gate: every gas cell of the room at or above
		/// AtmosphereFacade.FrigidAirK, the line under which the breathed cell burns the lungs (AirPhysiology).
		/// <paramref name="why"/> names the coldest cell when it fails.</summary>
		internal static bool RoomWarm(out string why)
		{
			float minK = float.MaxValue;
			int minCell = -1, gas = 0;
			foreach (int c in roomCells)
			{
				if (Grid.Solid[c] || !Grid.Element[c].IsGas || Grid.Mass[c] <= 0f)
				{
					continue;
				}
				gas++;
				if (Grid.Temperature[c] < minK)
				{
					minK = Grid.Temperature[c];
					minCell = c;
				}
			}
			if (gas == 0)
			{
				why = "room has no gas";
				return false;
			}
			why = "room min " + minK.ToString("F1") + " K at " + Grid.CellToXY(minCell) + " (need "
				+ AtmosphereFacade.FrigidAirK.ToString("F2") + " K)";
			return minK >= AtmosphereFacade.FrigidAirK;
		}

		internal static string ColdStatus()
		{
			if (!hasSite)
			{
				return "COLD no site";
			}
			float mass = 0f, heat = 0f, minK = float.MaxValue;
			int minCell = -1, frigid = 0;
			foreach (int c in roomCells)
			{
				if (Grid.Solid[c] || !Grid.Element[c].IsGas || Grid.Mass[c] <= 0f)
				{
					continue;
				}
				mass += Grid.Mass[c];
				heat += Grid.Mass[c] * Grid.Temperature[c];
				if (Grid.Temperature[c] < AtmosphereFacade.FrigidAirK)
				{
					frigid++;
				}
				if (Grid.Temperature[c] < minK)
				{
					minK = Grid.Temperature[c];
					minCell = c;
				}
			}
			var sb = new System.Text.StringBuilder("COLD doors in ");
			sb.Append(innerOpens).Append("x ").Append(innerOpenS.ToString("F0")).Append("s out ").Append(outerOpens).Append("x ")
				.Append(outerOpenS.ToString("F0")).Append("s both ").Append(bothOpenS.ToString("F0")).Append("s | room gas ")
				.Append(mass.ToString("F2")).Append("kg ").Append((mass > 0f ? heat / mass : 0f).ToString("F1")).Append("K frigid ")
				.Append(frigid);
			if (minCell >= 0)
			{
				sb.Append(" min (").Append(minCell % Grid.WidthInCells).Append(",").Append(minCell / Grid.WidthInCells).Append(") ")
					.Append(Grid.Element[minCell].tag).Append(" ").Append(Grid.Mass[minCell].ToString("F3")).Append("kg ")
					.Append(minK.ToString("F1")).Append("K");
			}
			int ch = Cell(1, 0);
			sb.Append(" | chamber ").Append(Grid.Element[ch].tag).Append(" ").Append(Grid.Mass[ch].ToString("F3")).Append("kg ")
				.Append(Grid.Temperature[ch].ToString("F1")).Append("K");
			return sb.ToString();
		}

		/// <summary>
		/// Read-only room heat-sink probe. Lists non-gas cells beside room gas, buildings inside the room and
		/// loose items, grouped by kind. Each group reports mass, mass-weighted temperature and m*c*T in kJ.
		/// Differences between successive readings identify which solids absorbed heat from the room.
		/// </summary>
		internal static string SinkStatus()
		{
			if (!hasSite)
			{
				return "SINK no site";
			}
			var gasCells = new HashSet<int>();
			foreach (int c in roomCells)
			{
				if (!Grid.Solid[c] && Grid.Element[c].IsGas && Grid.Mass[c] > 0f)
				{
					gasCells.Add(c);
				}
			}
			var kinds = new SortedDictionary<string, float[]>();
			void Add(string kind, float massKg, float temperatureK, float shc)
			{
				if (!(massKg > 0f))
				{
					return;
				}
				if (!kinds.TryGetValue(kind, out float[] v))
				{
					v = new float[3];
					kinds[kind] = v;
				}
				v[0] += massKg;
				v[1] += massKg * temperatureK;
				v[2] += massKg * shc * temperatureK;
			}
			var seenCells = new HashSet<int>();
			var seenObjects = new HashSet<int>();
			void AddObject(GameObject go, string prefix)
			{
				if (go == null || !seenObjects.Add(go.GetInstanceID()))
				{
					return;
				}
				PrimaryElement pe = go.GetComponent<PrimaryElement>();
				if (pe != null && pe.Element != null)
				{
					Add(prefix + go.PrefabID().Name, pe.Mass, pe.Temperature, pe.Element.specificHeatCapacity);
				}
			}
			foreach (int c in gasCells)
			{
				foreach (int n in new[] { Grid.CellLeft(c), Grid.CellRight(c), Grid.CellAbove(c), Grid.CellBelow(c) })
				{
					if (!Grid.IsValidCell(n) || gasCells.Contains(n) || !seenCells.Add(n))
					{
						continue;
					}
					GameObject tile = Grid.Objects[n, (int)ObjectLayer.FoundationTile];
					GameObject bld = Grid.Objects[n, (int)ObjectLayer.Building];
					if (tile != null || bld != null)
					{
						AddObject(tile ?? bld, "edge-bld:");
						continue;
					}
					Element e = Grid.Element[n];
					if (!e.IsGas)
					{
						Add("edge-cell:" + e.id, Grid.Mass[n], Grid.Temperature[n], e.specificHeatCapacity);
					}
				}
				AddObject(Grid.Objects[c, (int)ObjectLayer.Building], "in-bld:");
				ObjectLayerListItem item = Grid.Objects[c, (int)ObjectLayer.Pickupables]?.GetComponent<Pickupable>()?.objectLayerListItem;
				while (item != null)
				{
					GameObject go = item.gameObject;
					if (go != null && go.GetComponent<MinionIdentity>() == null)
					{
						AddObject(go, "in-item:");
					}
					item = item.nextItem;
				}
			}
			var sb = new System.Text.StringBuilder("SINK gascells ").Append(gasCells.Count);
			foreach (KeyValuePair<string, float[]> k in kinds)
			{
				sb.Append(" | ").Append(k.Key).Append(" ").Append(k.Value[0].ToString("F1")).Append("kg ")
					.Append((k.Value[1] / k.Value[0]).ToString("F1")).Append("K ").Append(k.Value[2].ToString("F0")).Append("kJ");
			}
			return sb.ToString();
		}

		private static readonly HashSet<int> deadLogged = new HashSet<int>();

		private static void WatchCrew(float dt)
		{
			crewSince += dt;
			WatchDoors(dt);
			foreach (MinionIdentity m in Components.MinionIdentities.Items)
			{
				if (m != null && m.HasTag(GameTags.Dead) && deadLogged.Add(m.GetInstanceID()))
				{
					Debug.Log(Log + "CREW-DEATH " + CrewOne(m));
				}
			}
			if (crewSince >= CrewLogSeconds)
			{
				crewSince = 0f;
				Debug.Log(Log + Crew());
				Debug.Log(Log + ColdStatus());
				Debug.Log(Log + SinkStatus());
				if (reached == PowerStep)
				{
					Debug.Log(Log + WireStatus());
				}
			}
			// Every AirLogSeconds, report room air, both door states and the elapsed breathing-safety hold so a
			// stalled check can be diagnosed.
			airSince += dt;
			if (reached == 8 && airSince >= AirLogSeconds)
			{
				airSince = 0f;
				Debug.Log(Log + AirStatus() + " | " + DoorState("inner", DoorAt(innerDoorCell))
					+ " " + DoorState("outer", DoorAt(outerDoorCell)) + " | hold "
					+ breathable.ToString("F0", CultureInfo.InvariantCulture) + "/"
					+ BreathableHoldSeconds.ToString("F0", CultureInfo.InvariantCulture) + " s | suit parts "
					+ (StepBuilt(SuitStep) ? "built" : "building"));
			}
			LogSuitO2PerCycle();
			WatchSwap(dt);
		}

		/// <summary>The cycle SUITO2 last logged, -1 before the first line.</summary>
		private static int suitO2Cycle = -1;

		private static bool suitO2Threw;

		/// <summary>
		/// SUITO2: once per game cycle (GameClock.GetCycle,
		/// GameClock), sampled at the guide tick. Each live Duplicant: world, whether the Suit slot holds a suit
		/// with a SuitTank, and that tank's oxygen kg by SuitTank.GetTankAmount (SuitTank: the suit's
		/// Storage.GetMassAvailable(elementTag)). Every SuitLocker: its own Storage oxygen (as SUITDOCK reads it) and the
		/// tank of a suit docked in it. Sums: dock tanks, docked suit tanks, worn suit tanks, and their total, so the drop
		/// in the total between two lines is the oxygen used that cycle (less any dock refill from its pipe). A suit lying
		/// loose (neither worn nor docked) is not counted. Reads only.
		/// </summary>
		private static void LogSuitO2PerCycle()
		{
			int cycle;
			try
			{
				cycle = GameClock.Instance != null ? GameClock.Instance.GetCycle() : -1;
			}
			catch (Exception)
			{
				return;
			}
			if (cycle < 0 || cycle == suitO2Cycle)
			{
				return;
			}
			suitO2Cycle = cycle;
			try
			{
				var sb = new System.Text.StringBuilder("SUITO2 cycle ").Append(cycle);
				float worn = 0f;
				foreach (MinionIdentity m in Components.LiveMinionIdentities.Items)
				{
					if (m == null)
					{
						continue;
					}
					Equipment eq = m.GetEquipment();
					AssignableSlotInstance slot = eq != null ? eq.GetSlot(Db.Get().AssignableSlots.Suit) : null;
					SuitTank tank = slot != null && slot.assignable != null ? slot.assignable.GetComponent<SuitTank>() : null;
					sb.Append(" | ").Append(m.GetProperName()).Append(" w").Append(m.GetMyWorldId());
					if (tank != null)
					{
						float kg = tank.GetTankAmount();
						worn += kg;
						sb.Append(" suit ").Append(kg.ToString("F2", CultureInfo.InvariantCulture)).Append("kg");
					}
					else
					{
						sb.Append(" nosuit");
					}
				}
				float docks = 0f, docked = 0f;
				int lockers = 0;
				foreach (SuitLocker l in UnityEngine.Object.FindObjectsByType<SuitLocker>(FindObjectsSortMode.None))
				{
					if (l == null)
					{
						continue;
					}
					lockers++;
					Storage ls = l.GetComponent<Storage>();
					docks += ls != null ? ls.GetMassAvailable(SimHashes.Oxygen) : 0f;
					KPrefabID stored = l.GetStoredOutfit();
					SuitTank st = stored != null ? stored.GetComponent<SuitTank>() : null;
					docked += st != null ? st.GetTankAmount() : 0f;
				}
				sb.Append(" | docks ").Append(lockers).Append(" tank ").Append(docks.ToString("F2", CultureInfo.InvariantCulture))
					.Append("kg docked suits ").Append(docked.ToString("F2", CultureInfo.InvariantCulture))
					.Append("kg | worn suits ").Append(worn.ToString("F2", CultureInfo.InvariantCulture))
					.Append("kg | total ").Append((docks + docked + worn).ToString("F2", CultureInfo.InvariantCulture)).Append("kg");
				Debug.Log(Log + Cap700(sb.ToString()));
			}
			catch (Exception e)
			{
				if (!suitO2Threw)
				{
					suitO2Threw = true;
					Debug.Log(Log + "SUITO2 probe threw " + e.GetType().Name);
				}
			}
		}

		/// <summary>The swap probe's wall cell (<see cref="SwapOrder"/>), -1 before the order.</summary>
		private static int swapCell = -1;

		/// <summary>Seconds since the swap order, and since the Insulated Tile stood (-1 before).</summary>
		private static float swapT, swapDoneT = -1f;

		/// <summary>Seconds of SWAP lines after the Insulated Tile stands.</summary>
		private const float SwapAfterS = 60f;

		/// <summary>
		/// THE SWAP PROBE. A Tile replaced by an Insulated Tile ends as vanilla
		/// ends any replacement: the old tile's cell goes to Vacuum (SimCellOccupier.DestroySelf, SimCellOccupier)
		/// and the new one turns solid on the sim's callback (Constructable), so the wall may stand open for a
		/// frame. Live <c>call</c> for the self-check: orders the replacement of the far wall's Tile at u21 v1 as the build
		/// tool would (BuildTool IsValidReplaceLocation:376 TryReplaceTile), in the hab alloy, priority 9; from
		/// then on <see cref="WatchSwap"/> logs a SWAP line each second.
		/// </summary>
		internal static string SwapOrder()
		{
			if (!hasSite)
			{
				return "SWAP-ORDER no site";
			}
			if (swapCell >= 0)
			{
				return "SWAP-ORDER already ordered at " + Grid.CellToXY(swapCell);
			}
			BuildingDef def = Assets.GetBuildingDef(InsulationTileConfig.ID);
			int cell = Cell(FarU, 1);
			GameObject old = Grid.Objects[cell, (int)ObjectLayer.FoundationTile];
			if (def == null || old == null || old.PrefabID() != (Tag)TileConfig.ID || old.GetComponent<BuildingComplete>() == null)
			{
				return "SWAP-ORDER no finished Tile at " + Grid.CellToXY(cell);
			}
			Vector3 pos = Grid.CellToPosCBC(cell, def.SceneLayer);
			if (!def.IsValidReplaceLocation(pos, Orientation.Neutral, def.ReplacementLayer, def.ObjectLayer))
			{
				return "SWAP-ORDER " + Grid.CellToXY(cell) + " not a valid replace location";
			}
			GameObject go = def.TryReplaceTile(null, pos, Orientation.Neutral, new List<Tag> { new Tag(HabAlloy.Id) });
			if (go == null)
			{
				return "SWAP-ORDER " + Grid.CellToXY(cell) + " TryReplaceTile null";
			}
			Prioritizable pri = go.GetComponent<Prioritizable>();
			if (pri != null)
			{
				pri.SetMasterPriority(new PrioritySetting(PriorityScreen.PriorityClass.basic, 9));
			}
			swapCell = cell;
			swapT = 0f;
			swapDoneT = -1f;
			Debug.Log(Log + SwapStatus());
			return "SWAP-ORDER placed at " + Grid.CellToXY(cell);
		}

		private static void WatchSwap(float dt)
		{
			if (swapCell < 0 || (swapDoneT >= 0f && swapDoneT > SwapAfterS))
			{
				return;
			}
			swapT += dt;
			GameObject tile = Grid.Objects[swapCell, (int)ObjectLayer.FoundationTile];
			bool done = tile != null && tile.PrefabID() == (Tag)InsulationTileConfig.ID && tile.GetComponent<BuildingComplete>() != null;
			if (done)
			{
				swapDoneT = swapDoneT < 0f ? 0f : swapDoneT + dt;
			}
			Debug.Log(Log + SwapStatus());
		}

		/// <summary>One SWAP line: the room's gas mass and mean temperature, the wall cell (solid, element, mass, what
		/// stands in the tile layer and the replacement layer) and the open-sky cell beyond it.</summary>
		internal static string SwapStatus()
		{
			if (swapCell < 0)
			{
				return "SWAP none";
			}
			float mass = 0f, heat = 0f;
			foreach (int c in roomCells)
			{
				if (!Grid.Solid[c] && Grid.Element[c].IsGas && Grid.Mass[c] > 0f)
				{
					mass += Grid.Mass[c];
					heat += Grid.Mass[c] * Grid.Temperature[c];
				}
			}
			int outside = Cell(FarU + 1, 1);
			GameObject tile = Grid.Objects[swapCell, (int)ObjectLayer.FoundationTile];
			GameObject rep = Grid.Objects[swapCell, (int)ObjectLayer.ReplacementTile];
			var sb = new System.Text.StringBuilder("SWAP t ");
			sb.Append(swapT.ToString("F0")).Append("s done ").Append(swapDoneT.ToString("F0")).Append("s | room gas ")
				.Append(mass.ToString("F3")).Append("kg ").Append((mass > 0f ? heat / mass : 0f).ToString("F1")).Append("K | wall ")
				.Append(Grid.CellToXY(swapCell)).Append(Grid.Solid[swapCell] ? " solid " : " OPEN ").Append(Grid.Element[swapCell].tag)
				.Append(" ").Append(Grid.Mass[swapCell].ToString("F3")).Append("kg tile ")
				.Append(tile != null ? tile.PrefabID().Name + (tile.GetComponent<BuildingComplete>() != null ? "" : "(uc)") : "-")
				.Append(" repl ").Append(rep != null ? rep.PrefabID().Name : "-").Append(" | out ").Append(Grid.Element[outside].tag)
				.Append(" ").Append(Grid.Mass[outside].ToString("F3")).Append("kg ").Append(Grid.Temperature[outside].ToString("F1"))
				.Append("K");
			return sb.ToString();
		}

		/// <summary>Self-check probe (live <c>call</c>) and the CREW log line: each crew member, dead ones included.</summary>
		internal static string Crew()
		{
			var sb = new System.Text.StringBuilder("CREW step " + reached);
			foreach (MinionIdentity m in Components.MinionIdentities.Items)
			{
				if (m != null)
				{
					sb.Append(" | ").Append(CrewOne(m));
				}
			}
			return sb.ToString();
		}

		/// <summary>Self-check probe (live <c>call</c>): "Name=True|False" per crew member for the SoiledSuit effect (AtmoSuitConfig).
		/// Klei.AI.Effects.HasEffect has string and HashedString overloads of one arity (Effects,312), and the live
		/// call channel binds the first by name and arity, so a direct call casts String to HashedString.</summary>
		internal static string Soiled()
		{
			var sb = new System.Text.StringBuilder();
			foreach (MinionIdentity m in Components.MinionIdentities.Items)
			{
				if (m == null)
				{
					continue;
				}
				Klei.AI.Effects effects = m.GetComponent<Klei.AI.Effects>();
				sb.Append(sb.Length > 0 ? " " : "").Append(m.name).Append("=").Append(effects != null && effects.HasEffect("SoiledSuit"));
			}
			return sb.ToString();
		}

		/// <summary>Name, world, cell (" hab" when it is a room cell), suit tank (SuitTank.PercentFull), breath (Amounts.Breath), current chore, and for a
		/// dead one the Death (DeathMonitor.death, DeathMonitor).</summary>
		private static string CrewOne(MinionIdentity m)
		{
			int x, y;
			int at = Grid.PosToCell(m);
			Grid.CellToXY(at, out x, out y);
			var sb = new System.Text.StringBuilder(m.name);
			sb.Append(" w").Append(m.GetMyWorldId()).Append(" (").Append(x).Append(",").Append(y).Append(")");
			// The gate: " hab" on a room cell, for the driver.
			if (roomCells.Contains(at))
			{
				sb.Append(" hab");
			}
			Equipment eq = m.GetEquipment();
			AssignableSlotInstance slot = eq != null ? eq.GetSlot(Db.Get().AssignableSlots.Suit) : null;
			SuitTank tank = slot != null && slot.assignable != null ? slot.assignable.GetComponent<SuitTank>() : null;
			sb.Append(tank != null ? " tank " + tank.PercentFull().ToString("P0", CultureInfo.InvariantCulture) : " no suit");
			Klei.AI.AmountInstance breath = Db.Get().Amounts.Breath.Lookup(m.gameObject);
			if (breath != null)
			{
				sb.Append(" breath ").Append(breath.value.ToString("F0", CultureInfo.InvariantCulture));
			}
			ChoreDriver driver = m.GetComponent<ChoreDriver>();
			Chore chore = driver != null ? driver.GetCurrentChore() : null;
			sb.Append(" chore ").Append(chore != null ? chore.choreType.Id : "-");
			if (m.HasTag(GameTags.Dead))
			{
				DeathMonitor.Instance smi = m.GetSMI<DeathMonitor.Instance>();
				Death death = smi != null ? smi.sm.death.Get(smi) : null;
				sb.Append(" DEAD ").Append(death != null ? death.Id : "?");
			}
			return sb.ToString();
		}

		/// <summary>Self-check probe (live <c>call</c>): every room cell that is not Safe, with its element, kg and O2 kPa.</summary>
		internal static string AirStatus()
		{
			if (!hasSite)
			{
				return "AIR no site";
			}
			ushort o2 = ElementLoader.FindElementByHash(SimHashes.Oxygen).idx;
			int bad = 0;
			var sb = new System.Text.StringBuilder();
			foreach (int c in roomCells)
			{
				AirAssessment a = AtmosphereFacade.Assess(c);
				if (!Grid.Solid[c] && a.Oxygen == OxygenGrade.Safe)
				{
					continue;
				}
				bad++;
				if (bad > 24)
				{
					continue;
				}
				float pa;
				AtmosphereFacade.TryGetPartialPressurePa(c, o2, out pa);
				int x, y;
				Grid.CellToXY(c, out x, out y);
				sb.Append(" | (").Append(x).Append(",").Append(y).Append(") ").Append(Grid.Element[c].tag)
					.Append(" ").Append(Grid.Mass[c].ToString("F3")).Append("kg ").Append(Grid.Temperature[c].ToString("F0"))
					.Append("K O2 ").Append((pa / 1000f).ToString("F1")).Append("kPa ").Append(a.Oxygen);
			}
			var stands = new List<int>();
			UnbreathableStands(stands);
			sb.Insert(0, " stands not breathable " + stands.Count + (stands.Count > 0 ? " first (" + stands[0] % Grid.WidthInCells + "," + stands[0] / Grid.WidthInCells + ")" : ""));
			return "AIR room " + roomCells.Count + " cells, not Safe " + bad + ", O2 " + RoomOxygenKg().ToString("F2") + " kg" + sb;
		}
	}
}
