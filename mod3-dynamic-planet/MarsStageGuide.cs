using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using UnityEngine;

namespace Mod3DynamicPlanet
{
	/// <summary>
	/// THE STAGE GUIDE PAST THE HAB, first target T2 oxygen. It starts once <see cref="MarsHabGuide"/> reaches
	/// LivingStep (the hab holds air and has solar power) and walks the same way: fixed parts at (u, v) cells of the
	/// hab site (<see cref="MarsHabGuide.SiteCell"/>), ghosts on the current step's cells, a step that passes on what
	/// stands, and an <see cref="OrderStep"/> the self-check driver calls to place the orders a player would.
	/// <list type="bullet">
	/// <item>11 research: Improved Oxygen (tier 2, 20 basic, after Liquid Piping, tier 1, 15 basic; the lander's 2000 kg
	/// of Dirt pays for 40 at 50 kg a point, ResearchCenterConfig). Passes once the tech is complete. From Mod3
	/// the colony lands with it complete (<see cref="LanderGating.StartResearched"/>), so this step passes at once.</item>
	/// <item>12 intake: Mod 1's Active Vent (no tech, ActiveVent) on the roof above the far wall (u21, v5), open sky
	/// on three sides, set Inward (ActiveVentMode.SetMode, read and called by name: Mod 3 references no other mod), and
	/// a Gas Pipe down the far wall and along the room's top row to both splitter inputs.</item>
	/// <item>13 splitters: two CO2 Splitters (2x2, <see cref="CO2SplitterConfig"/>) on the room floor at u17-18 and
	/// u19-20, Wire from the hab's roof run (u13, v4) along the roof, down the far wall and along the floor to both
	/// splitter ports and the vent. Passes once both splitters and the vent are on the doors' circuit.</item>
	/// <item>14 RTG: Mod 6's RTG Cradle outside the far wall at
	/// u26-27, six cells from the room (the cell is unshielded: 120 rads, radius 5, RtgPower), Wire out along
	/// the floor row; once it stands, the lander dock's delivery is paused and the dock emptied, so a Duplicant carries
	/// the cell out. Passes once the cradle holds the cell on the doors' circuit. The lander dock then makes nothing.</item>
	/// <item>15 hold: the room's oxygen mass after 600 s (one cycle) is not below its mass at the start of the window.
	/// A window that ends lower starts again from there.</item>
	/// </list>
	/// Every part is Titanium Alloy from the hab kit (26000 kg, <see cref="HabAlloy.KitKg"/>, about 2000 kg of it left
	/// past the hab). The step is not saved: it is read again from what stands after a load, and
	/// only the hold window restarts.
	/// </summary>
	internal static class MarsStageGuide
	{
		private const string Log = "[Mod3DynamicPlanet] MarsStageGuide: ";

		internal const int ResearchStep = 11;
		internal const int IntakeStep = 12;
		internal const int SplitterStep = 13;
		internal const int RtgStep = 14;
		internal const int HoldStep = 15;
		internal const int DoneStep = 16;

		private const string VentId = "ActiveVent";
		private const string VentModeType = "ActiveVentMode";
		private const int VentInward = 1;
		private const string CradleId = "Mod6RtgCradle";
		private const string DockId = "Mod6RtgDock";
		private const float RtgCellKg = 20f;

		// Include habitat splitters and RTG power in the early progression.
		private static readonly Operational.Flag RtgReadyFlag =
			new Operational.Flag("mod3HabRtgReady", Operational.Flag.Type.Requirement);

		/// <summary>The splitters' left u (each takes u and u + 1) and the cradle's.</summary>
		private const int SplitterAU = 17;
		private const int SplitterBU = 19;
		private const int CradleU = 26;

		/// <summary>The hab's last roof wire (MarsHabGuide.WirePaths, the run to Panel B's port).</summary>
		private const int HabRoofWireEndU = 13;

		private const float HoldSeconds = 600f;
		private const float TickSeconds = 1f;

		private enum Kind
		{
			Vent,
			Pipe,
			Splitter,
			Wire,
			Cradle,
		}

		private struct Part
		{
			internal Kind Kind;
			internal int Step;
			internal int Cell;
		}

		private static readonly List<Part> parts = new List<Part>();
		private static readonly List<int[]> pipePaths = new List<int[]>();
		private static readonly List<KeyValuePair<int, int[]>> wirePaths = new List<KeyValuePair<int, int[]>>();
		private static readonly Dictionary<int, GameObject> ghosts = new Dictionary<int, GameObject>();

		private static Game game;
		private static bool laid;
		private static int reached;
		private static float sinceTick = TickSeconds;
		private static float holdT;
		private static float holdStartKg = -1f;
		private static int holdFails;
		private static int ventCell = -1;
		private static int splitterACell = -1;
		private static int splitterBCell = -1;
		private static int cradleCell = -1;
		private static string lastState = "-";

		/// <summary>The stage step (11..15), 16 once T2 oxygen holds, 0 before the hab reaches LivingStep.</summary>
		internal static int Step => laid ? reached : 0;

		/// <summary>From <see cref="MarsTutorials"/>' pass, after <see cref="MarsHabGuide.Tick"/>. <paramref name="habDone"/>:
		/// the hab passed its last step (or its last card was shown, which survives a load).</summary>
		internal static void Tick(float seconds, bool habDone)
		{
			if (Game.Instance != game)
			{
				game = Game.Instance;
				parts.Clear();
				pipePaths.Clear();
				wirePaths.Clear();
				ghosts.Clear();
				laid = false;
				reached = ResearchStep;
				holdStartKg = -1f;
				holdT = 0f;
				holdFails = 0;
				lastState = "-";
			}
			sinceTick += seconds;
			if (sinceTick < TickSeconds)
			{
				return;
			}
			float dt = sinceTick;
			sinceTick = 0f;
			if ((!habDone && MarsHabGuide.Step < MarsHabGuide.LivingStep) || !MarsHabGuide.HasSite)
			{
				return;
			}
			if (!laid)
			{
				Lay();
			}
			// Include habitat splitters and RTG power in the early progression.
			// Re-derive readiness from the loaded cradle/circuit after a load; solar and batteries have no
			// proven night reserve for the 320 W splitters plus up to 240 W intake. Keep doors/air powered.
			bool rtgReady = StepBuilt(RtgStep) && CradleCellKg() >= RtgCellKg - 0.01f
				&& HabCircuit() != ushort.MaxValue && CradleCircuit() == HabCircuit();
			foreach (Part p in parts)
			{
				if ((p.Kind == Kind.Splitter || p.Kind == Kind.Vent) && Built(p))
				{
					Operational op = At(p).GetComponent<Operational>();
					if (op != null)
					{
						op.SetFlag(RtgReadyFlag, rtgReady);
					}
				}
			}
			if (reached < DoneStep)
			{
				Advance(dt, habDone);
			}
			// Place the current construction orders without waiting for the post-hab self-check driver.
			// Existing footprints u17..20 leave step's pump, heater, docks and doors clear.
			if (reached >= IntakeStep && reached <= RtgStep)
			{
				OrderStep();
			}
			ShowGhosts();
		}

		/// <summary>A 2-wide building's origin u for the cells {a, a + 1}: the left one in the world (BuildingDef width 2
		/// covers origin and origin + 1 in x), so on a mirrored site it is a + 1.</summary>
		private static int OriginU(int a)
		{
			return MarsHabGuide.SiteDir > 0 ? a : a + 1;
		}

		/// <summary>The splitter's power port, offset (1, 0) from the origin (CO2SplitterConfig PowerInputOffset), as a u.</summary>
		private static int SplitterPowerU(int a)
		{
			return MarsHabGuide.SiteDir > 0 ? a + 1 : a;
		}

		private static int C(int u, int v)
		{
			return MarsHabGuide.SiteCell(u, v);
		}

		private static void Lay()
		{
			int far = MarsHabGuide.FarWallU;
			int inA = OriginU(SplitterAU);
			int inB = OriginU(SplitterBU);
			int cradleO = OriginU(CradleU);
			ventCell = C(far, 5);
			splitterACell = C(inA, 0);
			splitterBCell = C(inB, 0);
			cradleCell = C(cradleO, 0);

			var p1 = new List<int> { far, 5, far, 4, far, 3 };
			for (int u = far - 1; u >= inA; u--)
			{
				p1.Add(u);
				p1.Add(3);
			}
			p1.AddRange(new[] { inA, 2, inA, 1, inA, 0 });
			pipePaths.Add(p1.ToArray());
			pipePaths.Add(new[] { inB, 3, inB, 2, inB, 1, inB, 0 });

			var roof = new List<int>();
			for (int u = HabRoofWireEndU; u <= far; u++)
			{
				roof.Add(u);
				roof.Add(4);
			}
			wirePaths.Add(new KeyValuePair<int, int[]>(SplitterStep, roof.ToArray()));
			wirePaths.Add(new KeyValuePair<int, int[]>(SplitterStep, new[] { far, 5, far, 4, far, 3, far, 2, far, 1, far, 0 }));
			var floor = new List<int>();
			for (int u = SplitterAU; u <= far; u++)
			{
				floor.Add(u);
				floor.Add(0);
			}
			wirePaths.Add(new KeyValuePair<int, int[]>(SplitterStep, floor.ToArray()));
			var outside = new List<int>();
			for (int u = far; u <= cradleO; u++)
			{
				outside.Add(u);
				outside.Add(0);
			}
			wirePaths.Add(new KeyValuePair<int, int[]>(RtgStep, outside.ToArray()));

			var seen = new HashSet<int>();
			Add(seen, Kind.Vent, IntakeStep, ventCell);
			foreach (int[] path in pipePaths)
			{
				for (int i = 0; i < path.Length; i += 2)
				{
					Add(seen, Kind.Pipe, IntakeStep, C(path[i], path[i + 1]));
				}
			}
			Add(seen, Kind.Splitter, SplitterStep, splitterACell);
			Add(seen, Kind.Splitter, SplitterStep, splitterBCell);
			foreach (KeyValuePair<int, int[]> path in wirePaths)
			{
				for (int i = 0; i < path.Value.Length; i += 2)
				{
					int u = path.Value[i];
					if (u == HabRoofWireEndU)
					{
						continue;   // the hab's own wire, built at its power step
					}
					Add(seen, Kind.Wire, path.Key, C(u, path.Value[i + 1]));
				}
			}
			Add(seen, Kind.Cradle, RtgStep, cradleCell);
			laid = true;
			Debug.Log(Log + "laid " + parts.Count + " parts, dir " + MarsHabGuide.SiteDir + ", vent cell " + ventCell + ", cradle cell " + cradleCell);
		}

		private static void Add(HashSet<int> seen, Kind kind, int step, int cell)
		{
			if (cell >= 0 && seen.Add(cell * 8 + (int)kind))
			{
				parts.Add(new Part { Kind = kind, Step = step, Cell = cell });
			}
		}

		private static string IdOf(Kind kind)
		{
			switch (kind)
			{
				case Kind.Vent:
					return VentId;
				case Kind.Pipe:
					return GasConduitConfig.ID;
				case Kind.Splitter:
					return CO2SplitterConfig.Id;
				case Kind.Wire:
					return WireConfig.ID;
				default:
					return CradleId;
			}
		}

		private static GameObject At(Part p)
		{
			switch (p.Kind)
			{
				case Kind.Pipe:
					return Grid.Objects[p.Cell, (int)ObjectLayer.GasConduit];
				case Kind.Wire:
					return Grid.Objects[p.Cell, (int)ObjectLayer.Wire];
				default:
					return Grid.Objects[p.Cell, (int)ObjectLayer.Building];
			}
		}

		private static bool Built(Part p)
		{
			GameObject go = At(p);
			return MarsHabGuide.Complete(go) && go.PrefabID().Name == IdOf(p.Kind);
		}

		/// <summary>The part's order or building is on its cell (an order's prefab id is the id + "UnderConstruction").</summary>
		private static bool Ordered(Part p)
		{
			GameObject go = At(p);
			if (go == null)
			{
				return false;
			}
			string name = go.PrefabID().Name;
			string id = IdOf(p.Kind);
			return name == id || name == id + "UnderConstruction";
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

		private static Tech SplitterTech()
		{
			return Db.Get().Techs.TryGet(LanderGating.SplitterTech);
		}

		private static bool TechDone()
		{
			Tech tech = SplitterTech();
			TechInstance ti = tech != null && Research.Instance != null ? Research.Instance.Get(tech) : null;
			return ti != null && ti.IsComplete();
		}

		private static Component VentMode(GameObject vent)
		{
			if (vent == null)
			{
				return null;
			}
			foreach (KMonoBehaviour c in vent.GetComponents<KMonoBehaviour>())
			{
				if (c != null && c.GetType().Name == VentModeType)
				{
					return c;
				}
			}
			return null;
		}

		/// <summary>The vent's mode (0 Outward, 1 Inward), -1 with no vent or no Mod 1.</summary>
		private static int VentModeValue()
		{
			Component mode = VentMode(Grid.Objects[ventCell, (int)ObjectLayer.Building]);
			PropertyInfo prop = mode != null ? mode.GetType().GetProperty("Mode") : null;
			return prop != null ? (int)prop.GetValue(mode, null) : -1;
		}

		private static ushort HabCircuit()
		{
			Door inner = DoorAt(MarsHabGuide.InnerDoorCell);
			EnergyConsumer ec = inner != null ? inner.GetComponent<EnergyConsumer>() : null;
			return ec != null ? ec.CircuitID : ushort.MaxValue;
		}

		private static Door DoorAt(int cell)
		{
			GameObject go = cell >= 0 ? Grid.Objects[cell, (int)ObjectLayer.Building] : null;
			return go != null ? go.GetComponent<Door>() : null;
		}

		private static ushort ConsumerCircuit(int cell)
		{
			GameObject go = Grid.Objects[cell, (int)ObjectLayer.Building];
			EnergyConsumer ec = MarsHabGuide.Complete(go) ? go.GetComponent<EnergyConsumer>() : null;
			return ec != null ? ec.CircuitID : ushort.MaxValue;
		}

		private static GameObject Cradle()
		{
			GameObject go = Grid.Objects[cradleCell, (int)ObjectLayer.Building];
			return MarsHabGuide.Complete(go) && go.PrefabID().Name == CradleId ? go : null;
		}

		private static float CradleCellKg()
		{
			GameObject cradle = Cradle();
			Storage s = cradle != null ? cradle.GetComponent<Storage>() : null;
			return s != null ? s.MassStored() : 0f;
		}

		private static ushort CradleCircuit()
		{
			GameObject cradle = Cradle();
			global::Generator g = cradle != null ? cradle.GetComponent<global::Generator>() : null;
			return g != null ? g.CircuitID : ushort.MaxValue;
		}

		private static void Advance(float dt, bool habDone)
		{
			ushort hab = HabCircuit();
			if (reached == ResearchStep && TechDone())
			{
				reached = IntakeStep;
				Debug.Log(Log + "Improved Oxygen researched");
			}
			if (reached == IntakeStep && StepBuilt(IntakeStep) && VentModeValue() == VentInward)
			{
				reached = SplitterStep;
				Debug.Log(Log + "roof vent Inward and piped");
			}
			if (reached == SplitterStep && StepBuilt(SplitterStep) && hab != ushort.MaxValue
				&& ConsumerCircuit(splitterACell) == hab && ConsumerCircuit(splitterBCell) == hab && ConsumerCircuit(ventCell) == hab)
			{
				reached = RtgStep;
				Debug.Log(Log + "both splitters and the vent on the doors' circuit " + hab);
			}
			if (reached == RtgStep && StepBuilt(RtgStep) && CradleCellKg() >= RtgCellKg - 0.01f && hab != ushort.MaxValue
				&& CradleCircuit() == hab)
			{
				reached = HoldStep;
				holdStartKg = -1f;
				holdT = 0f;
				Debug.Log(Log + "RTG cell in the cradle on circuit " + hab);
			}
			// Include habitat splitters and RTG power in the early progression.
			// Step keeps its post-hab window; early construction must not pass later progression.
			if (reached == HoldStep && habDone)
			{
				float kg = MarsHabGuide.RoomO2Kg();
				if (holdStartKg < 0f)
				{
					holdStartKg = kg;
					holdT = 0f;
				}
				holdT += dt;
				if (holdT >= HoldSeconds)
				{
					if (kg >= holdStartKg)
					{
						reached = DoneStep;
						ClearGhosts();
						Debug.Log(Log + "T2 oxygen holds: room O2 " + holdStartKg.ToString("F1") + " -> " + kg.ToString("F1") + " kg over " + holdT.ToString("F0") + " s");
					}
					else
					{
						holdFails++;
						Debug.Log(Log + "hold window " + holdFails + " fell: " + holdStartKg.ToString("F1") + " -> " + kg.ToString("F1") + " kg");
						holdStartKg = kg;
						holdT = 0f;
					}
				}
			}
			lastState = "circuit hab " + Circuit(hab) + " splitters " + Circuit(ConsumerCircuit(splitterACell)) + "/"
				+ Circuit(ConsumerCircuit(splitterBCell)) + " vent " + Circuit(ConsumerCircuit(ventCell)) + " cradle "
				+ Circuit(CradleCircuit()) + " cell " + CradleCellKg().ToString("F1") + "kg";
		}

		private static string Circuit(ushort id)
		{
			return id == ushort.MaxValue ? "none" : id.ToString(CultureInfo.InvariantCulture);
		}

		private static int Key(Part p)
		{
			return p.Cell * 8 + (int)p.Kind;
		}

		private static void ShowGhosts()
		{
			foreach (Part p in parts)
			{
				bool want = reached < DoneStep && p.Step == reached && !Ordered(p);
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
		}

		private static GameObject MakeGhost(Part p)
		{
			switch (p.Kind)
			{
				case Kind.Pipe:
					BuildingDef pipe = Assets.GetBuildingDef(GasConduitConfig.ID);
					return MarsHabGuide.Square(p.Cell, pipe != null ? pipe.GetUISprite() : null, MarsHabGuide.AirTint, "pipe");
				case Kind.Wire:
					BuildingDef wire = Assets.GetBuildingDef(WireConfig.ID);
					return MarsHabGuide.Square(p.Cell, wire != null ? wire.GetUISprite() : null, MarsHabGuide.PowerTint, "wire");
				case Kind.Vent:
					return MarsHabGuide.Preview(VentId, p.Cell, MarsHabGuide.AirTint, "vent");
				case Kind.Splitter:
					return MarsHabGuide.Preview(CO2SplitterConfig.Id, p.Cell, MarsHabGuide.AirTint, "splitter");
				default:
					return MarsHabGuide.Preview(CradleId, p.Cell, MarsHabGuide.PowerTint, "cradle");
			}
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
		}

		/// <summary>Live probe: the step, the current step's parts built, research, the vent's mode, circuits and the hold.</summary>
		internal static string Status()
		{
			if (!laid)
			{
				return "STAGEGUIDE waiting: hab step " + MarsHabGuide.Step;
			}
			int built = 0, of = 0;
			foreach (Part p in parts)
			{
				if (p.Step == reached)
				{
					of++;
					if (Built(p))
					{
						built++;
					}
				}
			}
			string research = "-";
			if (Research.Instance != null)
			{
				TechInstance active = Research.Instance.GetActiveResearch();
				research = active != null
					? active.tech.Id + " " + (active.GetTotalPercentageComplete() * 100f).ToString("F0") + "%"
					: "none";
			}
			return "STAGEGUIDE step " + reached + " built " + built + "/" + of + " | research " + research + " done=" + TechDone()
				+ " | vent mode " + VentModeValue() + " | " + lastState + " | room O2 " + MarsHabGuide.RoomO2Kg().ToString("F1")
				+ "kg hold " + holdT.ToString("F0") + "/" + HoldSeconds.ToString("F0") + "s from " + holdStartKg.ToString("F1")
				+ "kg fails " + holdFails;
		}

		/// <summary>
		/// Self-check driver (live <c>call</c>): what the player does at the current step. Research: Improved Oxygen picked
		/// (Research.SetActiveResearch queues the prerequisite, Research). Parts: every unordered part placed in
		/// Titanium Alloy through <see cref="HabAlloy.OrderAt"/>, pipe and wire runs joined first as a drag joins them.
		/// The vent is switched Inward once built. At the RTG step, once the cradle stands, the dock's delivery is paused
		/// (its user-menu path, ManualDeliveryKG.OnPause) and the dock emptied (DropAllWorkable.DropAll).
		/// </summary>
		internal static string OrderStep()
		{
			if (!laid)
			{
				return "STAGEGUIDE not laid";
			}
			var sb = new System.Text.StringBuilder("STAGEORDER " + reached);
			if (reached == ResearchStep)
			{
				Tech tech = SplitterTech();
				TechInstance target = Research.Instance != null ? Research.Instance.GetTargetResearch() : null;
				if (tech == null || Research.Instance == null)
				{
					sb.Append(" | no tech " + LanderGating.SplitterTech);
				}
				else if (target != null && target.tech == tech)
				{
					sb.Append(" | research already queued");
				}
				else
				{
					Research.Instance.SetActiveResearch(tech, true);
					sb.Append(" | research set " + tech.Id);
				}
				return sb.ToString();
			}
			if (reached == IntakeStep)
			{
				Connect(pipePaths, GasConduitConfig.ID);
			}
			var paths = new List<int[]>();
			foreach (KeyValuePair<int, int[]> w in wirePaths)
			{
				if (w.Key == reached)
				{
					paths.Add(w.Value);
				}
			}
			if (paths.Count > 0)
			{
				Connect(paths, WireConfig.ID);
			}
			foreach (Part p in parts)
			{
				if (p.Step != reached || Ordered(p))
				{
					continue;
				}
				int x, y;
				Grid.CellToXY(p.Cell, out x, out y);
				sb.Append(" | " + HabAlloy.OrderAt(IdOf(p.Kind), x, y));
			}
			if (reached == IntakeStep)
			{
				Component mode = VentMode(Grid.Objects[ventCell, (int)ObjectLayer.Building]);
				if (mode != null && VentModeValue() != VentInward)
				{
					MethodInfo set = mode.GetType().GetMethod("SetMode");
					if (set != null)
					{
						set.Invoke(mode, new object[] { VentInward });
						sb.Append(" | vent set Inward");
					}
				}
			}
			if (reached == RtgStep && Cradle() != null)
			{
				sb.Append(" | " + EmptyDock());
			}
			return sb.ToString();
		}

		private static string EmptyDock()
		{
			GameObject dock = null;
			foreach (BuildingComplete b in Components.BuildingCompletes.Items)
			{
				if (b != null && b.PrefabID().Name == DockId)
				{
					dock = b.gameObject;
					break;
				}
			}
			if (dock == null)
			{
				return "no dock";
			}
			string text = "dock";
			ManualDeliveryKG delivery = dock.GetComponent<ManualDeliveryKG>();
			if (delivery != null && !(bool)HarmonyLib.Traverse.Create(delivery).Field("userPaused").GetValue())
			{
				HarmonyLib.Traverse.Create(delivery).Method("OnPause").GetValue();
				text += " delivery paused";
			}
			Storage storage = dock.GetComponent<Storage>();
			DropAllWorkable drop = dock.GetComponent<DropAllWorkable>();
			if (storage != null && storage.MassStored() > 0f && drop != null)
			{
				if ((bool)HarmonyLib.Traverse.Create(drop).Field("markedForDrop").GetValue())
				{
					text += " empty already ordered";
				}
				else
				{
					drop.DropAll();
					text += " empty ordered (" + storage.MassStored().ToString("F1") + " kg)";
				}
			}
			else
			{
				text += " holds " + (storage != null ? storage.MassStored().ToString("F1") : "?") + " kg";
			}
			return text;
		}

		/// <summary>
		/// What a drag does first (BaseUtilityBuildTool.ApplyPathToConduitSystem, then BuildPath, BaseUtilityBuildTool):
		/// each adjacent pair gets its order-side connection both ways; a cell whose utility already stands gets its
		/// visualizer's connections joined with them, so the hab's built roof wire takes the new run.
		/// </summary>
		internal static void Connect(List<int[]> paths, string defId)
		{
			BuildingDef def = Assets.GetBuildingDef(defId);
			IUtilityNetworkMgr mgr = defId == WireConfig.ID
				? (IUtilityNetworkMgr)Game.Instance.electricalConduitSystem
				: Conduit.GetNetworkManager(ConduitType.Gas);
			if (def == null || mgr == null)
			{
				return;
			}
			foreach (int[] path in paths)
			{
				for (int i = 2; i < path.Length; i += 2)
				{
					int a = C(path[i - 2], path[i - 1]);
					int b = C(path[i], path[i + 1]);
					UtilityConnections d = UtilityConnectionsExtensions.DirectionFromToCell(a, b);
					if (a >= 0 && b >= 0 && d != 0)
					{
						mgr.AddConnection(d, a, is_physical_building: false);
						mgr.AddConnection(d.InverseDirection(), b, is_physical_building: false);
					}
				}
				for (int i = 0; i < path.Length; i += 2)
				{
					int c = C(path[i], path[i + 1]);
					GameObject go = c >= 0 ? Grid.Objects[c, (int)def.TileLayer] : null;
					if (go != null && go.GetComponent<BuildingComplete>() != null)
					{
						IUtilityItem item = go.GetComponent<KAnimGraphTileVisualizer>();
						if (item != null)
						{
							item.UpdateConnections(item.Connections | mgr.GetConnections(c, is_physical_building: false));
						}
					}
				}
			}
		}

		/// <summary>Live probe: every part with its kind, step, cell and state (built / ordered / open).</summary>
		internal static string Parts()
		{
			var sb = new System.Text.StringBuilder("STAGEPARTS step " + reached);
			foreach (Part p in parts)
			{
				if (p.Step != reached)
				{
					continue;
				}
				sb.Append(' ').Append(p.Kind).Append(Grid.CellToXY(p.Cell)).Append(Built(p) ? "=B" : Ordered(p) ? "=o" : "=-");
			}
			return sb.ToString();
		}
	}
}
