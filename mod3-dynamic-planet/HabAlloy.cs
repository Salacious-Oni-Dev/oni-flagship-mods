using System.Collections.Generic;
using OniFramework;
using UnityEngine;

namespace Mod3DynamicPlanet
{
	/// <summary>
	/// TITANIUM ALLOY, the lander's building stock. The 600 kg of Granite the kit
	/// carried was three tiles, and the crater's Regolith is no building material.
	///
	/// <b>THE ELEMENT.</b> Registered beside Lander Alloy (<see cref="LanderGating.Install"/>), but through
	/// <c>ElementRegistry.Register(ElementEntry)</c>, because <c>RegisterSolid</c> passes one material category and no
	/// tags. Category BuildableRaw makes Tile and Ladder take it (TileConfig, LadderConfig,
	/// TUNING/MATERIALS); the tag Metal makes the Pressure Door and Manual Airlock take it
	/// (PressureDoorConfig, ManualPressureDoorConfig, MATERIALS). Klei builds an element's ore tags
	/// from the category and <c>entry.tags</c> (ElementLoader), and the registry hands its entries to
	/// that same loader, so no recipe is patched. Noncrushable keeps it out of the Metal Refinery's and Rock
	/// Crusher's per-metal recipe loops (MetalRefineryConfig, RockCrusherConfig), which would
	/// otherwise offer "Titanium Alloy to Titanium Alloy".
	///
	/// <b>THE NUMBERS</b> are Ti-6Al-4V's, the aerospace alloy: specific heat 0.526 J/g/K, conductivity 6.7 W/m/K
	/// (steel is 54: a tile of it keeps the Mars cold out far better), melting at 1900 K.
	///
	/// <b>THE KIT.</b> A template cannot name a mod element (LanderFurnish.cs, the "Nitrogen" parse failure), so the
	/// 7000 kg is laid by <see cref="LayKit"/> from <see cref="LanderFurnish.Furnish"/>, new game only, on the loose
	/// supplies' cell (make-lander-interior.py LOOSE_CELL). 24 tiles (a 6 x 4 room), one Pressure Door and six ladder
	/// rungs were 5800 kg. 'Raise the kit': the 18x3 hab (MarsHabGuide) is 48 Tiles + 2 Pressure Doors =
	/// 10400 kg, so the kit is 11000 kg.
	/// </summary>
	public static class HabAlloy
	{
		internal const string Id = "TitaniumAlloy";
		internal const string MoltenId = "MoltenTitaniumAlloy";
		internal static readonly SimHashes Hash = (SimHashes)global::Hash.SDBMLower(Id);

		// 12000: + 700 kg for the roof ladder (MarsHabGuide.LadderUV), "Raise the kit".
		// 26000: the shell is 50 Insulated Tiles at
		// 400 kg (InsulationTileConfig) with the floor no longer natural ground, 20000 kg; + 2 Pressure Doors 800,
		// 7 ladder rungs 700 (LadderConfig TIER2 100), step's 3 Cots 600 (BedConfig TIER3), Battery 200, Gas Pump 50,
		// Space Heater 400 (SpaceHeaterConfig TIER4), 30 Wire 750 and 15 Pipe 375 (TIER0 25) = 23875 kg; the rest is the
		// T2 stage's splitters, vent, cradle, Wire and Pipe (MarsStageGuide).
		// Mod3: the shell is Tiles again on the natural floor,
		// 10000 kg; the kit stays 26000 so the swap to Insulated Tiles the to measure (MarsHabGuide.SwapOrder)
		// has its alloy.
		internal const float KitKg = 26000f;
		private const float ChunkKg = 1000f;
		private const float KitKelvin = 295f;
		/// <summary>make-lander-interior.py LOOSE_CELL, template coordinates.</summary>
		private static readonly Vector2I LooseCell = new Vector2I(4, 0);

		private const float Shc = 0.526f;
		private const float K = 6.7f;
		private const float MolarMass = 46.7f;
		private const float MeltK = 1900f;
		private const float LiquidShc = 0.83f;
		private const float LiquidK = 25f;
		private const float NeverK = 10000f;

		/// <summary>kg laid by the last <see cref="LayKit"/>; -1 before any.</summary>
		internal static float Laid = -1f;

		/// <summary>
		/// (Game 9, "make it 4x as light"): a Tile is 200 kg (TileConfig) and a duplicant
		/// carries 200 kg (DUPLICANTSTATS), so the crew built one tile per trip through the airlock. A load of
		/// Titanium Alloy counts a quarter of its mass against the carrier: 800 kg a trip.
		/// </summary>
		internal const float CarryFactor = 4f;

		private static readonly Klei.AI.AttributeModifier lightLoad =
			new Klei.AI.AttributeModifier("CarryAmount", CarryFactor - 1f, "Titanium Alloy", is_multiplier: true);

		/// <summary>
		/// The carry limit is read once per fetch, in FetchAreaChore.StatesInstance.Begin (FetchAreaChore), from
		/// the carrier's CarryAmount attribute; the load gathered there is all of the root item's kind. So the
		/// multiplier sits on the carrier for that one call only, and only when the root item is the alloy.
		/// </summary>
		internal static void Patch(HarmonyLib.Harmony harmony)
		{
			PatchTable.Declare(harmony.Id, typeof(FetchAreaChore.StatesInstance), "Begin", null,
				PatchKind.Prefix, typeof(HabAlloy), nameof(BeginPrefix));
			PatchTable.Declare(harmony.Id, typeof(FetchAreaChore.StatesInstance), "Begin", null,
				PatchKind.Finalizer, typeof(HabAlloy), nameof(BeginFinalizer));
		}

		internal static void BeginPrefix(Chore.Precondition.Context context, out Klei.AI.AttributeInstance __state)
		{
			__state = null;
			Pickupable root = context.data as Pickupable;
			if (root == null || root.PrimaryElement == null || root.PrimaryElement.ElementID != Hash
				|| context.consumerState.gameObject == null)
			{
				return;
			}
			Klei.AI.AttributeInstance carry = Db.Get().Attributes.CarryAmount.Lookup(context.consumerState.gameObject);
			if (carry == null)
			{
				return;
			}
			carry.Remove(lightLoad);
			carry.Add(lightLoad);
			__state = carry;
		}

		internal static void BeginFinalizer(Klei.AI.AttributeInstance __state)
		{
			if (__state != null)
			{
				__state.Remove(lightLoad);
			}
		}

		internal static void Install()
		{
			ElementRegistry.AddStrings(Id, "Titanium Alloy",
				"A light, strong aerospace alloy the lander carries as building stock. A Duplicant carries four times as "
				+ "much of it as of rock. It conducts heat far worse than "
				+ "steel, so a wall of it holds the Mars cold out. Tiles, ladders and airlock doors can be built from it. "
				+ "Mars has no foundry that makes more.");
			ElementRegistry.AddStrings(MoltenId, "Molten Titanium Alloy",
				"Titanium Alloy above its 1900 K melting point. It freezes back into the alloy.");
			ElementRegistry.Register(new ElementData.ElementEntry
			{
				elementId = Id,
				localizationID = "STRINGS.ELEMENTS.TITANIUMALLOY.NAME",
				dlcId = "",
				state = Element.State.Solid,
				specificHeatCapacity = Shc,
				thermalConductivity = K,
				molarMass = MolarMass,
				solidSurfaceAreaMultiplier = 1f,
				liquidSurfaceAreaMultiplier = 1f,
				gasSurfaceAreaMultiplier = 1f,
				strength = 2f,
				hardness = 50,
				highTemp = MeltK,
				highTempTransitionTarget = MoltenId,
				defaultTemperature = 300f,
				defaultMass = 600f,
				maxMass = 4000f,
				lightAbsorptionFactor = 1f,
				radiationAbsorptionFactor = 0.5f,
				radiationPer1000Mass = 0f,
				materialCategory = "BuildableRaw",
				tags = new[] { "Metal", "Noncrushable" },
				isDisabled = false
			});
			ElementRegistry.SetArtDonor(Id, SimHashes.Steel);
			ElementRegistry.RegisterLiquid(
				elementId: MoltenId,
				localizationID: "STRINGS.ELEMENTS.MOLTENTITANIUMALLOY.NAME",
				specificHeatCapacity: LiquidShc,
				thermalConductivity: LiquidK,
				molarMass: MolarMass,
				freezesTo: Id,
				freezingPointK: MeltK,
				boilsTo: MoltenId,
				boilingPointK: NeverK,
				defaultTemperatureK: 2000f,
				materialCategory: "Special");
			ElementRegistry.SetArtDonor(MoltenId, SimHashes.MoltenSteel);
		}

		/// <summary>Lays the kit's alloy on the cabin floor; new game only (the caller's contract).</summary>
		internal static void LayKit(int origin, List<string> missing)
		{
			Laid = 0f;
			Element element = ElementLoader.FindElementByHash(Hash);
			int cell = Grid.OffsetCell(origin, LooseCell.x, LooseCell.y);
			if (element == null || element.substance == null || !Grid.IsValidCell(cell))
			{
				missing.Add("titanium alloy");
				return;
			}
			Vector3 at = Grid.CellToPosCCC(cell, Grid.SceneLayer.Ore);
			var chunks = new List<GameObject>();
			for (float left = KitKg; left > 0f; left -= ChunkKg)
			{
				float kg = Mathf.Min(ChunkKg, left);
				GameObject chunk = element.substance.SpawnResource(at, kg, KitKelvin, byte.MaxValue, 0);
				if (chunk != null)
				{
					chunks.Add(chunk);
				}
				Laid += kg;
			}
			// Mod3: the kit goes into the right bay's Storage Bin once it stands.
			BayBin.KitLaid(Grid.WorldIdx[cell], chunks);
		}

		private static readonly List<KeyValuePair<string, int>> ordered = new List<KeyValuePair<string, int>>();

		/// <summary>
		/// Self-check probe (live <c>call</c>, no arguments): orders one Tile, one Ladder and one Pressure Door in
		/// Titanium Alloy on the first valid cells beside the lander door's outside cell, as the build tool would
		/// (BuildingDef.TryPlace), and returns what it placed. <see cref="FirstBuildLine"/> reads them back.
		/// </summary>
		public static string OrderFirstBuild()
		{
			ordered.Clear();
			ClustercraftExteriorDoor door = null;
			foreach (WorldContainer w in ClusterManager.Instance.WorldContainers)
			{
				door = w.IsModuleInterior ? ExteriorDoorAir.DoorIntoWorld(w.id) : null;
				if (door != null)
				{
					break;
				}
			}
			if (door == null)
			{
				return "FIRST-BUILD no landed door";
			}
			int outside = door.GetComponent<NavTeleporter>().GetCell();
			var tags = new List<Tag> { new Tag(Id) };
			var used = new HashSet<int> { outside, Grid.CellAbove(outside) };
			var text = new System.Text.StringBuilder("FIRST-BUILD outside " + Grid.CellToXY(outside));
			foreach (string id in new[] { "PressureDoor", "Ladder", "Tile" })
			{
				BuildingDef def = Assets.GetBuildingDef(id);
				string why = "no def";
				int placed = -1;
				// The door (1x2) is ordered first: the crater floor has two free cells beside the lander, so the
				// 1x1 parts take what is left, one row up when the floor row is full.
				bool tall = def != null && def.HeightInCells > 1;
				for (int scan = 0; def != null && scan < 16 && placed < 0; scan++)
				{
					int step = scan % 8 + 1;
					foreach (int dx in new[] { step, -step })
					{
						int cell = Grid.OffsetCell(outside, dx, scan / 8);
						if (!Grid.IsValidCell(cell) || used.Contains(cell) || Grid.Solid[cell]
							|| (tall && (used.Contains(Grid.CellAbove(cell)) || Grid.Solid[Grid.CellAbove(cell)]))
							|| !def.IsValidPlaceLocation(null, cell, Orientation.Neutral, false, out why, false))
						{
							continue;
						}
						GameObject go = def.TryPlace(null, Grid.CellToPosCBC(cell, def.SceneLayer), Orientation.Neutral, tags, null, false, 0);
						if (go == null)
						{
							why = "TryPlace null";
							continue;
						}
						Prioritizable pri = go.GetComponent<Prioritizable>();
						if (pri != null)
						{
							pri.SetMasterPriority(new PrioritySetting(PriorityScreen.PriorityClass.basic, 9));
						}
						placed = cell;
						used.Add(cell);
						if (tall)
						{
							used.Add(Grid.CellAbove(cell));
						}
						break;
					}
				}
				ordered.Add(new KeyValuePair<string, int>(id, placed));
				text.Append(" | " + id + (placed >= 0 ? " ordered at " + Grid.CellToXY(placed) : " NOT placed (" + why + ")"));
			}
			return text.ToString();
		}

		/// <summary>
		/// For the hab walk-through self-check, over the live channel: one build order of <paramref name="id"/> in
		/// Titanium Alloy at a world cell, priority 9, as the player's own order would be placed (BuildingDef.TryPlace).
		/// </summary>
		public static string OrderAt(string id, int x, int y)
		{
			return OrderAt(id, x, y, new Tag(Id));
		}

		/// <summary>
		/// <see cref="OrderAt(string,int,int)"/> placed only where the building can also be BUILT: BuildingDef.IsValidPlaceLocation
		/// (BuildingDef) does not test the OnFloor foundation rule, so an order on a cell with no floor is placed and
		/// fetched for, but Constructable (Constructable) finds IsValidBuildLocation (BuildingDef, OnFloor
		/// :1236-1242) false and never makes the build chore. Returns a "NOT placed (build: reason)" line for such a cell.
		/// The other OrderAt callers keep the place-only test.
		/// </summary>
		public static string OrderAtBuildable(string id, int x, int y)
		{
			BuildingDef def = Assets.GetBuildingDef(id);
			int cell = Grid.XYToCell(x, y);
			string why;
			if (def != null && Grid.IsValidCell(cell) && !def.IsValidBuildLocation(null, cell, Orientation.Neutral, false, out why))
			{
				return "ORDER " + id + " (" + x + "," + y + ") NOT placed (build: " + why + ")";
			}
			return OrderAt(id, x, y);
		}

		/// <summary>The same order in <paramref name="element"/> (the hab's power step: Glass panels, a Copper Battery and Wire).</summary>
		public static string OrderAt(string id, int x, int y, Tag element)
		{
			return OrderAt(id, x, y, element, Orientation.Neutral);
		}

		/// <summary>The same order turned to <paramref name="orientation"/> (the hab's Checkpoint faces its docks, FlipH
		/// when they lie to its right in the world: SuitMarker.GetAttachedLockers walks +x when rotated, SuitMarker).</summary>
		public static string OrderAt(string id, int x, int y, Tag element, Orientation orientation)
		{
			BuildingDef def = Assets.GetBuildingDef(id);
			int cell = Grid.XYToCell(x, y);
			string why = "no def";
			if (def == null || !Grid.IsValidCell(cell) || !def.IsValidPlaceLocation(null, cell, orientation, false, out why, false))
			{
				return "ORDER " + id + " (" + x + "," + y + ") NOT placed (" + why + ")";
			}
			GameObject go = def.TryPlace(null, Grid.CellToPosCBC(cell, def.SceneLayer), orientation, new List<Tag> { element }, null, false, 0);
			Prioritizable pri = go != null ? go.GetComponent<Prioritizable>() : null;
			if (pri != null)
			{
				pri.SetMasterPriority(new PrioritySetting(PriorityScreen.PriorityClass.basic, 9));
			}
			return "ORDER " + id + " (" + x + "," + y + ") " + (go != null ? "placed" : "NOT placed (TryPlace null)");
		}

		/// <summary>Reads back <see cref="OrderFirstBuild"/>'s cells: built (with its element) or still an order.</summary>
		public static string FirstBuildLine()
		{
			var text = new System.Text.StringBuilder("FIRST-BUILD");
			int built = 0;
			foreach (KeyValuePair<string, int> o in ordered)
			{
				BuildingDef def = Assets.GetBuildingDef(o.Key);
				GameObject go = o.Value >= 0 && def != null ? Grid.Objects[o.Value, (int)def.ObjectLayer] : null;
				BuildingComplete done = go != null ? go.GetComponent<BuildingComplete>() : null;
				if (done != null)
				{
					built++;
					PrimaryElement pe = done.GetComponent<PrimaryElement>();
					text.Append(" | " + o.Key + " BUILT of " + pe.ElementID + " " + pe.Mass.ToString("F0") + "kg");
				}
				else
				{
					text.Append(" | " + o.Key + (o.Value < 0 ? " not ordered" : go != null ? " order pending" : " nothing at the cell"));
				}
			}
			return text.Append(" | built " + built + "/" + ordered.Count).ToString();
		}
	}
}
