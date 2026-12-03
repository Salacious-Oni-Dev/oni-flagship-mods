using System.Collections.Generic;
using HarmonyLib;
using OniFramework;
using Rendering;
using UnityEngine;

namespace Mod6RocketInteriors
{
	/// <summary>
	/// Two look fixes for the stepped hull. Look only: no cell's matter, building or path changes.
	/// <para><b>Corners.</b> The Library sets the rocket-interior zone's outline to the hull's whole rectangle
	/// (InteriorZone.Rebuild, RocketInteriors), so the cells beside a deck row's outermost wall, outside the
	/// hull where the nose steps in, drew the interior's wall background. <see cref="TrimZone"/> replaces the outline
	/// with the stepped one, row by row between the two outermost tiles of the nose and the engine, and has the game redraw from it. The
	/// outline is the only input: SubworldZoneRenderData.GenerateTexture resets every cell to space and
	/// refills from the zone polygons, and OnActiveWorldChanged paints the two textures from them, so
	/// Mod6's edit of worldZoneTypes was discarded by its own redraw call. The simulation's zone follows
	/// (InitSimZones:211): the trimmed cells are outside the hull's walls, space like every cell around the ship.
	/// The Library puts the rectangle back at each deck sync, so this runs with every <see cref="ExteriorArt"/>
	/// redraw: at a deck's stamp and on load.</para>
	/// <para><b>Seams.</b> A tile's face joins only neighbours of its own BuildingDef (BlockTileRenderer.MatchesDef,
	/// BlockTileRenderer, read by GetConnectionBits:581-627); the connector id both tiles share joins only
	/// their tops (IsDecorConnectable:630-641). So the hull's RocketWallTile and the deck plating beside it, which use
	/// one atlas, each drew a closed edge where they meet. The postfix below adds the bits for a neighbour of the other
	/// kind.</para>
	/// </summary>
	internal static class HullLook
	{
		internal static int LastTrimmed = -1;

		private static BuildingDef wall, plating;

		/// <summary>True for the two tiles that draw the hull's one surface.</summary>
		internal static bool IsHull(GameObject go)
		{
			if (go == null)
			{
				return false;
			}
			if (wall == null)
			{
				wall = Assets.GetBuildingDef(RocketWallTileConfig.ID);
				plating = Assets.GetBuildingDef(RocketDeckTileConfig.Id);
			}
			Building building = go.GetComponent<Building>();
			return building != null && (building.Def == wall || building.Def == plating);
		}

		/// <summary>In every deck row that has a hull wall at both ends: cells outside the two walls are drawn as space,
		/// cells from wall to wall as interior. Returns the number of cells changed (0 once done, so a second redraw
		/// costs no texture).</summary>
		/// <summary>True when <paramref name="deck"/> is a deck whose hull steps in (the nose, the engine) and row
		/// <paramref name="y"/> has a tile at both ends: <paramref name="left"/>..<paramref name="right"/> are those two
		/// outermost tiles, and the row's cells outside them are outside the hull. False for every other deck and row.</summary>
		internal static bool SteppedRow(DeckInfo deck, int y, out int left, out int right)
		{
			left = int.MaxValue;
			right = int.MinValue;
			if (deck.Kind != DeckKind.Nose && deck.Kind != DeckKind.Engine)
			{
				return false;
			}
			for (int x = deck.Cells.xMin; x < deck.Cells.xMax; x++)
			{
				int cell = Grid.XYToCell(x, y);
				if (Grid.IsValidCell(cell) && Grid.Objects[cell, (int)ObjectLayer.FoundationTile] != null)
				{
					left = Mathf.Min(left, x);
					right = Mathf.Max(right, x);
				}
			}
			return left < right;
		}

		internal static int TrimZone(IEnumerable<DeckInfo> decks)
		{
			LastTrimmed = 0;
			if (World.Instance == null || World.Instance.zoneRenderData == null)
			{
				return 0;
			}
			// Every deck row's span: between its two outermost tiles in the nose and the engine, the deck's whole width
			// elsewhere and while a row has no tile at both ends (half built).
			var spans = new SortedDictionary<int, Vector2Int>();
			int worldId = -1;
			foreach (DeckInfo deck in decks)
			{
				worldId = deck.WorldId;
				RectInt box = deck.Cells;
				for (int y = box.yMin; y < box.yMax; y++)
				{
					// Only the nose and the engine step in. Every other deck keeps its whole width whatever stands in
					// it, since the simulation's zone follows this outline and a cabin cell called space loses its gas.
					if (!SteppedRow(deck, y, out int left, out int right))
					{
						left = box.xMin;
						right = box.xMax - 1;
					}
					if (spans.TryGetValue(y, out Vector2Int had))
					{
						left = Mathf.Min(left, had.x);
						right = Mathf.Max(right, had.y);
					}
					spans[y] = new Vector2Int(left, right);
				}
			}
			WorldContainer world = worldId < 0 || ClusterManager.Instance == null ? null : ClusterManager.Instance.GetWorld(worldId);
			Klei.WorldDetailSave.OverworldCell zone = world == null ? null : Zone(world);
			if (zone == null || spans.Count == 0)
			{
				return 0;
			}
			// Place each outline edge half a cell beyond the row's outermost cell centre, tracing the left
			// side upward and the right side downward. Decks do not cover the entire hull: the cabin
			// occupies lander rows 31 through 42 between the tanks and nose, and hull floor and roof rows
			// extend beyond decks.
			//
			// Rows between decks retain the full hull width. Rows below the lowest or above the highest deck
			// use that deck's span so the roof over the stepped nose stays narrow. Read hull bounds from the
			// existing outline. Both the Library rectangle and this method's half-cell bounds round to the
			// same cell indices.
			if (zone.poly != null)
			{
				Rect hull = zone.poly.bounds;
				int fullLeft = Mathf.FloorToInt(hull.xMin + 0.5f), fullRight = Mathf.CeilToInt(hull.xMax - 0.5f);
				int low = Mathf.FloorToInt(hull.yMin + 0.5f), high = Mathf.CeilToInt(hull.yMax - 0.5f);
				int first = int.MaxValue, last = int.MinValue;
				foreach (int key in spans.Keys)
				{
					first = Mathf.Min(first, key);
					last = Mathf.Max(last, key);
				}
				Vector2Int bottom = spans[first], top = spans[last];
				for (int y = Mathf.Min(low, first); y <= Mathf.Max(high, last); y++)
				{
					if (!spans.ContainsKey(y))
					{
						spans[y] = y < first ? bottom : y > last ? top : new Vector2Int(fullLeft, fullRight);
					}
				}
			}
			var verts = new List<Vector2>();
			var rightSide = new List<Vector2>();
			int expect = int.MinValue;
			foreach (KeyValuePair<int, Vector2Int> row in spans)
			{
				if (expect != int.MinValue && row.Key != expect)
				{
					Debug.LogWarning("[Mod6RocketInteriors] HULL-LOOK zone outline left as it is: no span for row " + expect);
					return 0;
				}
				expect = row.Key + 1;
				verts.Add(new Vector2(row.Value.x - 0.5f, row.Key - 0.5f));
				verts.Add(new Vector2(row.Value.x - 0.5f, row.Key + 0.5f));
				rightSide.Add(new Vector2(row.Value.y + 0.5f, row.Key - 0.5f));
				rightSide.Add(new Vector2(row.Value.y + 0.5f, row.Key + 0.5f));
			}
			for (int i = rightSide.Count - 1; i >= 0; i--)
			{
				verts.Add(rightSide[i]);
			}
			List<Vector2> now = zone.poly == null ? null : zone.poly.Vertices;
			bool same = now != null && now.Count == verts.Count;
			for (int i = 0; same && i < verts.Count; i++)
			{
				same = now[i] == verts[i];
			}
			if (same)
			{
				return 0;
			}
			zone.poly = new Delaunay.Geo.Polygon(verts);
			SubworldZoneRenderData render = World.Instance.zoneRenderData;
			render.GenerateTexture();
			render.OnActiveWorldChanged();
			LastTrimmed = spans.Count;
			Debug.Log("[Mod6RocketInteriors] HULL-LOOK zone outline redrawn to the stepped hull: " + spans.Count + " row(s), "
				+ verts.Count + " point(s)");
			return LastTrimmed;
		}

		/// <summary>The world's rocket-interior zone entry, found as the Library finds it (RocketInteriors):
		/// the world's own, or after a load the save's entry inside the world's box.</summary>
		private static Klei.WorldDetailSave.OverworldCell Zone(WorldContainer world)
		{
			var own = (Klei.WorldDetailSave.OverworldCell)AccessTools.Field(typeof(WorldContainer), "overworldCell").GetValue(world);
			if (own != null)
			{
				return own;
			}
			Klei.WorldDetailSave save = SaveLoader.Instance == null ? null : SaveLoader.Instance.clusterDetailSave;
			if (save == null)
			{
				return null;
			}
			var box = new Rect(world.WorldOffset.x, world.WorldOffset.y, world.WorldSize.x, world.WorldSize.y);
			foreach (Klei.WorldDetailSave.OverworldCell c in save.overworldCells)
			{
				if (c.zoneType == ProcGen.SubWorld.ZoneType.RocketInterior && c.poly != null && box.Contains(c.poly.bounds.center))
				{
					return c;
				}
			}
			return null;
		}
	}

	[HarmonyPatch(typeof(BlockTileRenderer), nameof(BlockTileRenderer.GetConnectionBits))]
	internal static class BlockTileRenderer_GetConnectionBits
	{
		private static readonly int[] Dx = { -1, 0, 1, -1, 1, -1, 0, 1 };
		private static readonly int[] Dy = { 1, 1, 1, 0, 0, -1, -1, -1 };
		private static readonly BlockTileRenderer.Bits[] Bit =
		{
			BlockTileRenderer.Bits.UpLeft, BlockTileRenderer.Bits.Up, BlockTileRenderer.Bits.UpRight,
			BlockTileRenderer.Bits.Left, BlockTileRenderer.Bits.Right,
			BlockTileRenderer.Bits.DownLeft, BlockTileRenderer.Bits.Down, BlockTileRenderer.Bits.DownRight,
		};

		private static void Postfix(int x, int y, int query_layer, ref BlockTileRenderer.Bits __result)
		{
			if (query_layer != (int)ObjectLayer.FoundationTile
				|| !HullLook.IsHull(Grid.Objects[y * Grid.WidthInCells + x, query_layer]))
			{
				return;
			}
			for (int i = 0; i < 8; i++)
			{
				int nx = x + Dx[i], ny = y + Dy[i];
				if (nx >= 0 && nx < Grid.WidthInCells && ny >= 0 && ny < Grid.HeightInCells
					&& HullLook.IsHull(Grid.Objects[ny * Grid.WidthInCells + nx, query_layer]))
				{
					__result |= Bit[i];
				}
			}
		}
	}
}
