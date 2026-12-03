using System.Collections.Generic;
using OniFramework;
using TUNING;
using UnityEngine;

namespace Mod3DynamicPlanet
{
	/// <summary>
	/// The lander's hatch, which IS the airlock's outer door.
	///
	/// Klei's hatch cannot be that door. <c>ClustercraftInteriorDoorConfig</c> makes a placed entity
	/// of solid Unobtanium with a teleport beside it (offset (1, 0)), and it has no open or shut
	/// state: the cabin end and the module's surface door are one teleport pair. A <c>Door</c> cannot
	/// be added to it either, since Door requires a <c>Building</c> and reads its Def throughout
	/// (Door). So this is a building: the Mechanized Airlock
	/// (<c>PressureDoorConfig</c>, copied field for field) that also carries everything vanilla asks
	/// of a hatch, all of it found by COMPONENT, never by prefab id:
	/// <list type="bullet">
	/// <item><c>ClustercraftInteriorDoor</c>: <c>ClustercraftExteriorDoor.PairWithInteriorDoor</c> pairs
	/// with the first one in the cabin's world, the world's cleanup deletes it
	/// (WorldContainer).</item>
	/// <item><c>NavTeleporter</c> and <c>AssignmentGroupController</c>, which <c>SetTarget</c> links and
	/// groups; <c>AccessControl</c>, which the passenger module's crew restriction sets
	/// (PassengerRocketModule).</item>
	/// </list>
	/// The teleport stands on the door's own lower cell (offset (0, 0)), so a duplicant reaches it only
	/// by walking into the door: <c>DoorTransitionLayer</c> opens the door at a step's destination and
	/// holds the duplicant until it is open, and in Mod 5's Logic mode the walk-up is the press and the
	/// chip decides. Arrivals are held on the surface the same way by ExteriorDoorAir's door-layer
	/// prefix. Mod 5 gives this door its Logic component itself, as it does every door
	/// .
	///
	/// Not in any build menu and not deconstructable: it is the hull's only way out. Nothing stands
	/// behind it: the cells there hold the surface's air (<see cref="LanderHatchMirror"/>).
	/// </summary>
	public class LanderAirlockHatchConfig : IBuildingConfig
	{
		public const string Id = "Mod3LanderAirlockHatch";

		internal static void Install()
		{
			string prefix = "STRINGS.BUILDINGS.PREFABS." + Id.ToUpperInvariant() + ".";
			Strings.Add(prefix + "NAME", "Lander Hatch");
			Strings.Add(prefix + "DESC",
				"The lander's way out, and its airlock's outer door: it opens only when the airlock "
				+ "chip says the chamber is ready.");
			Strings.Add(prefix + "EFFECT",
				"A Mechanized Airlock in the hull that leads to the surface the rocket stands on. "
				+ "Duplicants wait at it until the airlock program opens it.");
		}

		public override BuildingDef CreateBuildingDef()
		{
			BuildingDef def = BuildingTemplates.CreateBuildingDef(Id, 1, 2, "door_external_kanim", 1000, 60f,
				new[] { 400f }, new[] { SimHashes.Unobtanium.ToString() }, 9999f, BuildLocationRule.Tile,
				noise: NOISE_POLLUTION.NONE, decor: BUILDINGS.DECOR.NONE, temperature_modification_mass_scale: 1f);
			def.Overheatable = false;
			def.RequiresPowerInput = true;
			def.EnergyConsumptionWhenActive = 120f;
			def.Floodable = false;
			def.Entombable = false;
			def.IsFoundation = true;
			def.ViewMode = OverlayModes.Power.ID;
			def.TileLayer = ObjectLayer.FoundationTile;
			def.AudioCategory = "Metal";
			// Door reads Rotatable.GetOrientation (Door); is what adds it, as on the airlock.
			def.PermittedRotations = PermittedRotations.R90;
			def.SceneLayer = Grid.SceneLayer.TileMain;
			def.ForegroundLayer = Grid.SceneLayer.InteriorWall;
			def.LogicInputPorts = DoorConfig.CreateSingleInputPortList(new CellOffset(0, 0));
			def.ShowInBuildMenu = false;
			def.Invincible = true;
			def.Replaceable = false;
			return def;
		}

		public override void DoPostConfigureComplete(GameObject go)
		{
			Door door = go.AddOrGet<Door>();
			door.hasComplexUserControls = true;
			door.unpoweredAnimSpeed = 0.65f;
			door.poweredAnimSpeed = 5f;
			door.doorClosingSoundEventName = "MechanizedAirlock_closing";
			door.doorOpeningSoundEventName = "MechanizedAirlock_opening";
			go.AddOrGet<ZoneTile>();
			go.AddOrGet<AccessControl>();
			go.AddOrGet<KBoxCollider2D>();
			Prioritizable.AddRef(go);
			go.AddOrGet<CopyBuildingSettings>().copyGroupTag = GameTags.Door;
			go.AddOrGet<Workable>().workTime = 5f;
			Object.DestroyImmediate(go.GetComponent<BuildingEnabledButton>());
			go.GetComponent<AccessControl>().controlEnabled = true;
			go.GetComponent<KBatchedAnimController>().initialAnim = "closed";

			// The hatch half (ClustercraftInteriorDoorConfig.CreatePrefab, :26-35).
			go.AddTag(GameTags.NotRoomAssignable);
			go.AddOrGet<ClustercraftInteriorDoor>();
			// ClustercraftInteriorDoor.OnCleanUp walks OccupyArea.GetOccupiedGridCells, which stays null while
			// objectLayers is empty (OccupyArea), so the vanilla door sets the Building layer
			// (ClustercraftInteriorDoorConfig). Without it destroying the lander threw when the interior door was missing.
			go.GetComponent<OccupyArea>().objectLayers = new ObjectLayer[1] { ObjectLayer.Building };
			go.AddOrGet<AssignmentGroupController>().generateGroupOnStart = false;
			go.AddOrGet<NavTeleporter>().offset = new CellOffset(0, 0);
			go.AddOrGet<Deconstructable>().allowDeconstruction = false;
			go.AddOrGet<LanderHatchMirror>();
		}
	}

	/// <summary>
	/// THE CELLS BEHIND THE HATCH HOLD THE SURFACE'S AIR.
	///
	/// The cabin is a world of its own, 32x32 around the hull (ROCKETRY), and every cell
	/// outside the hull is zone Space (WorldContainer.PlaceInteriorTemplate, WorldContainer),
	/// where nothing deletes gas. So the hatch opens onto two of those cells, and once a second, while
	/// the rocket is landed and linked, each is mixed with a cell of the module's own footprint in the
	/// world the rocket stands in: per species, half the difference moves from the richer cell to the
	/// other. That is Stationeers' <c>AtmosphereHelper.Mix</c> (AtmosphereHelper) for two
	/// equal volumes, and it goes through the sim's consume and emit messages
	/// (<see cref="ExteriorDoorAir.Consume"/>), so nothing is created or destroyed. In flight the link
	/// is broken (ClustercraftExteriorDoor.OnLaunch) and nothing runs.
	/// </summary>
	internal sealed class LanderHatchMirror : KMonoBehaviour, ISim1000ms
	{
		/// <summary>Below this a species' half difference is not sent.</summary>
		private const float MinKg = 1e-6f;

		/// <summary>Seconds in which a mix sent anything, all hatches. The LANDER rig reads it.</summary>
		internal static int Mixes { get; private set; }

		private static readonly ushort[] species = new ushort[GasMixtureFacade.MaxSpeciesPerCell];
		private static readonly float[] speciesKg = new float[GasMixtureFacade.MaxSpeciesPerCell];
		private static readonly Dictionary<SimHashes, float> behind = new Dictionary<SimHashes, float>();
		private static readonly Dictionary<SimHashes, float> surface = new Dictionary<SimHashes, float>();

		// Canary 20261016-145313 (archive 5cb6c317): 0 mixes, and a new NullReferenceException every
		// frame in Game.Update with no frame below it. These show which: the state each time it
		// changes (at most five lines), and the first exception with its own stack.
		private static string lastState;
		private static int stateLines;
		private static bool loggedThrow;
		// Diagnostic : the throw has no frames below Sim1000ms, so
		// Step names the stage it reached; the catch logs it with the method that threw.
		private static int stage;

		public void Sim1000ms(float dt)
		{
			try
			{
				Step();
			}
			catch (System.Exception e)
			{
				if (!loggedThrow)
				{
					loggedThrow = true;
					Debug.Log("[Mod3DynamicPlanet] HATCH-MIRROR threw at stage " + stage + " in "
						+ (e.TargetSite == null ? "?" : e.TargetSite.DeclaringType + "." + e.TargetSite.Name)
						+ ": " + e + "\n" + e.StackTrace);
				}
			}
		}

		private void Step()
		{
			stage = 1;
			int hatch = Grid.PosToCell(this);
			stage = 2;
			ClustercraftExteriorDoor door = ExteriorDoorAir.DoorFor(hatch);
			stage = 3;
			List<int> mirror = door == null ? null : MirrorCells(hatch);
			stage = 4;
			NavTeleporter teleporter = door == null ? null : door.GetComponent<NavTeleporter>();
			stage = 5;
			List<int> outside = mirror == null || mirror.Count == 0 ? null
				: ExteriorDoorAir.OutsideCells(door, teleporter.GetCell());
			stage = 6;
			string state = "hatch " + hatch + " door " + (door == null ? "none" : door.GetMyWorldId().ToString())
				+ " behind " + (mirror == null ? -1 : mirror.Count) + " surface " + (outside == null ? -1 : outside.Count);
			if (state != lastState && stateLines < 5)
			{
				lastState = state;
				stateLines++;
				Debug.Log("[Mod3DynamicPlanet] HATCH-MIRROR " + state);
			}
			if (outside == null)
			{
				return;
			}
			stage = 7;
			int pairs = Mathf.Min(mirror.Count, outside.Count), sent = 0;
			for (int i = 0; i < pairs; i++)
			{
				sent += Mix(mirror[i], outside[i]);
			}
			if (sent > 0)
			{
				Mixes++;
			}
			// FLOW probe: the cabin took 40-70 kg per cell Mars
			// air through this mirror and nothing logged the flow. One line per 60 mirror seconds
			// (all hatches), capped: the halves sent each way (what Mix asked ExteriorDoorAir.Consume
			// to move), and the last pair's totals and CO2.
			flowSeconds++;
			if (flowSeconds >= 60)
			{
				if (flowLines < 300)
				{
					flowLines++;
					Debug.Log("[Mod3DynamicPlanet] HATCH-MIRROR FLOW 60s in=" + flowInKg.ToString("F4")
						+ " out=" + flowOutKg.ToString("F4") + " kg; last pair behind " + Sum(behind).ToString("F4")
						+ " kg (CO2 " + Get(behind, SimHashes.CarbonDioxide).ToString("F4") + ") surface "
						+ Sum(surface).ToString("F4") + " kg (CO2 " + Get(surface, SimHashes.CarbonDioxide).ToString("F4")
						+ ") pairs " + pairs);
				}
				flowSeconds = 0;
				flowInKg = 0.0;
				flowOutKg = 0.0;
			}
		}

		private static int flowSeconds;
		private static int flowLines;
		private static double flowInKg;
		private static double flowOutKg;

		private static float Sum(Dictionary<SimHashes, float> d)
		{
			float s = 0f;
			foreach (KeyValuePair<SimHashes, float> kv in d)
			{
				s += kv.Value;
			}
			return s;
		}

		private static float Get(Dictionary<SimHashes, float> d, SimHashes id)
		{
			float v;
			return d.TryGetValue(id, out v) ? v : 0f;
		}

		/// <summary>
		/// The open gas cells beside the hatch on its zone-Space side, lower first. Empty when neither
		/// side or both sides are Space, so a hatch whose cabin side is not known mixes nothing.
		/// </summary>
		internal static List<int> MirrorCells(int hatch)
		{
			var cells = new List<int>(2);
			bool left = IsSpace(Grid.CellLeft(hatch)), right = IsSpace(Grid.CellRight(hatch));
			if (left == right)
			{
				return cells;
			}
			int dx = left ? -1 : 1;
			for (int dy = 0; dy < 2; dy++)
			{
				int cell = Grid.OffsetCell(hatch, dx, dy);
				if (IsSpace(cell) && ExteriorDoorAir.OpenGas(cell))
				{
					cells.Add(cell);
				}
			}
			return cells;
		}

		private static bool IsSpace(int cell)
		{
			return Grid.IsValidCell(cell)
				&& World.Instance.zoneRenderData.GetSubWorldZoneType(cell) == ProcGen.SubWorld.ZoneType.Space;
		}

		private static int Mix(int mirrorCell, int surfaceCell)
		{
			Read(mirrorCell, behind);
			Read(surfaceCell, surface);
			foreach (KeyValuePair<SimHashes, float> kv in surface)
			{
				if (!behind.ContainsKey(kv.Key))
				{
					behind[kv.Key] = 0f;
				}
			}
			int sent = 0;
			foreach (KeyValuePair<SimHashes, float> kv in behind)
			{
				float other;
				surface.TryGetValue(kv.Key, out other);
				float half = (kv.Value - other) * 0.5f;
				if (half > MinKg)
				{
					ExteriorDoorAir.Consume(mirrorCell, surfaceCell, kv.Key, half, true);
					flowOutKg += half;
					sent++;
				}
				else if (-half > MinKg)
				{
					ExteriorDoorAir.Consume(surfaceCell, mirrorCell, kv.Key, -half, false);
					flowInKg += -half;
					sent++;
				}
			}
			return sent;
		}

		/// <summary>Every gas species in the cell: the mixture's, plus the vanilla gas (a promoted
		/// cell reads Vacuum there, so nothing counts twice), as ExteriorDoorAir.SendAll reads it.</summary>
		private static void Read(int cell, Dictionary<SimHashes, float> into)
		{
			into.Clear();
			int n = GasMixtureFacade.ReadComposition(cell, species, speciesKg);
			for (int i = 0; i < n; i++)
			{
				if (speciesKg[i] > 0f && species[i] < ElementLoader.elements.Count)
				{
					Add(into, ElementLoader.elements[species[i]].id, speciesKg[i]);
				}
			}
			Element vanilla = Grid.Element[cell];
			if (vanilla.IsGas && Grid.Mass[cell] > 0f)
			{
				Add(into, vanilla.id, Grid.Mass[cell]);
			}
		}

		private static void Add(Dictionary<SimHashes, float> into, SimHashes id, float kg)
		{
			float have;
			into.TryGetValue(id, out have);
			into[id] = have + kg;
		}
	}
}
