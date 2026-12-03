using System.Collections.Generic;
using HarmonyLib;
using Klei;
using ProcGen;
using ProcGenGame;
using TemplateClasses;
using UnityEngine;

namespace Mod3DynamicPlanet
{
	/// <summary>
	/// The landing site's buried fill blended into the ground around it. The fill (templates/bases/marsLander.yaml cells) is plain Regolith; since
	/// Mod3 it spans the hull and a few cells (x -7..7, was the template's whole 26-cell width) and its outer cells
	/// take the ground beside them.
	///
	/// WHERE. WorldGenSimUtil.DoSettleSim writes a template's cells into the world on its settle step
	/// (WorldGenSimUtil, SimMessages.ModifyCell from container.cells), over the cells worldgen and the surface
	/// carve (OniFramework PlanetSurfaces, a prefix on the same method) left there. A prefix ordered after that carve
	/// (<see cref="Priority.Last"/>) reads the natural cells from simData.cells and swaps the start template's cell list for
	/// a blended copy; the postfix puts the cached template's own list back, so no later worldgen sees the copy.
	///
	/// WHAT. On each side of every fill row, and under every fill column, the outermost 1..<see cref="MaxDepth"/> cells
	/// (a depth per row or column from the world's terrain seed) take the element and temperature of the nearest solid
	/// natural cell beyond the fill in that direction (up to <see cref="Reach"/> cells out). A cell keeps its own mass, so
	/// the fill weighs what the template says; a cell with no solid ground beyond it stays Regolith. The crash bowl and its
	/// compaction (MarsDescent, x -4..4 in the top two rows) stay inside the untouched core (x -4..4 at most depth 3).
	/// </summary>
	internal static class LandingFillBlend
	{
		private const string Log = "[Mod3DynamicPlanet] LANDING-BLEND ";

		private const string MarsWorld = "worlds/Mars";

		/// <summary>Deepest band, cells from the fill's edge.</summary>
		internal const int MaxDepth = 3;

		/// <summary>How far beyond the fill the natural ground is looked for.</summary>
		private const int Reach = 4;

		private static TemplateContainer swapped;
		private static List<Cell> original;

		internal static int LastBlended = -1;
		internal static int LastKept = -1;

		internal static void Install(Harmony harmony)
		{
			OniFramework.PatchTable.Declare(harmony.Id, typeof(WorldGenSimUtil), "DoSettleSim", null,
				OniFramework.PatchKind.Prefix, typeof(LandingFillBlend), nameof(Prefix), priority: Priority.Last);
			OniFramework.PatchTable.Declare(harmony.Id, typeof(WorldGenSimUtil), "DoSettleSim", null,
				OniFramework.PatchKind.Postfix, typeof(LandingFillBlend), nameof(Postfix));
			OniFramework.PatchTable.Declare(harmony.Id, typeof(TemplateSpawning), "SpawnStartingTemplate", null,
				OniFramework.PatchKind.Prefix, typeof(LandingFillBlend), nameof(StartSitePrefix));
		}

		/// <summary>
		/// Read-only probe. TemplateSpawning.SpawnStartingTemplate puts the start template at the centroid of the
		/// StartLocation cell (TemplateSpawning) and fails the world when its padded bounds overlap any rect in
		/// placedPOIBounds (TemplateSpawning), which at that point holds only the four world-border strips
		/// (WorldGen). This logs the centroid, the cell's polygon bounds, the padded template bounds and each
		/// strip, and which strips the template overlaps, so the edge that fails is read, not guessed.
		/// </summary>
		internal static void StartSitePrefix(WorldGenSettings settings, List<TerrainCell> terrainCells,
			ref List<RectInt> placedPOIBounds)
		{
			try
			{
				if (settings == null || settings.world == null || settings.world.filePath != MarsWorld || terrainCells == null
					|| string.IsNullOrEmpty(settings.world.startingBaseTemplate))
				{
					return;
				}
				TerrainCell start = terrainCells.Find(tc => tc.node.tags.Contains(WorldGenTags.StartLocation));
				if (start == null)
				{
					Debug.Log(Log + "START-SITE no StartLocation cell");
					return;
				}
				TemplateContainer template = TemplateCache.GetTemplate(settings.world.startingBaseTemplate);
				Vector2 c = start.poly.Centroid();
				var at = new Vector2I((int)c.x, (int)c.y);
				int padding = Traverse.Create(typeof(TemplateSpawning)).Field("s_poiPadding").GetValue<int>();
				RectInt t = template.GetTemplateBounds(at, padding);
				Rect pb = start.poly.bounds;
				var sb = new System.Text.StringBuilder();
				sb.Append(Log).Append("START-SITE centroid ").Append(at.x).Append(',').Append(at.y)
					.Append(" cell bounds x ").Append((int)pb.xMin).Append("..").Append((int)pb.xMax)
					.Append(" y ").Append((int)pb.yMin).Append("..").Append((int)pb.yMax)
					.Append("; template bounds ").Append(R(t)).Append(" (padding ").Append(padding).Append("); strips");
				int hits = 0;
				if (placedPOIBounds != null)
				{
					foreach (RectInt r in placedPOIBounds)
					{
						bool hit = t.Overlaps(r);
						hits += hit ? 1 : 0;
						sb.Append(' ').Append(R(r)).Append(hit ? "*HIT" : "");
					}
				}
				sb.Append("; overlaps ").Append(hits);
				Debug.Log(sb.ToString());
			}
			catch (System.Exception e)
			{
				Debug.LogWarning(Log + "START-SITE probe failed: " + e.Message);
			}
		}

		private static string R(RectInt r)
		{
			return "[" + r.xMin + "," + r.yMin + " " + r.width + "x" + r.height + "]";
		}

		internal static void Prefix(WorldGenSettings settings, ref WorldgenSimData simData, Data data,
			List<TemplateSpawning.TemplateSpawner> templateSpawnTargets)
		{
			try
			{
				if (settings == null || settings.world == null || settings.world.filePath != MarsWorld || simData.cells == null
					|| templateSpawnTargets == null)
				{
					return;
				}
				TemplateSpawning.TemplateSpawner start = null;
				foreach (TemplateSpawning.TemplateSpawner s in templateSpawnTargets)
				{
					if (s != null && s.container != null && s.container.name == settings.world.startingBaseTemplate)
					{
						start = s;
						break;
					}
				}
				if (start == null || start.container.cells == null || start.container.cells.Count == 0)
				{
					Debug.Log(Log + "no start template cells; nothing blended");
					return;
				}
				Solidify(start, simData.cells, settings.world.worldsize.x, settings.world.worldsize.y);
				Blend(start, simData.cells, data != null ? data.globalTerrainSeed : 0);
			}
			catch (System.Exception e)
			{
				Debug.LogWarning(Log + "failed, fill left plain: " + e);
				Restore();
			}
		}

		internal static void Postfix()
		{
			Restore();
		}

		private static void Restore()
		{
			if (swapped != null)
			{
				swapped.cells = original;
				swapped = null;
				original = null;
			}
		}

		/// <summary>Columns each side of the landing x kept free of pockets.</summary>
		internal const int SolidHalfWidth = 24;

		/// <summary>Rows under each column's surface kept free of pockets.</summary>
		internal const int SolidDepth = 32;

		internal static int LastSolidified = -1;

		/// <summary>
		/// NO HOLES WHERE THE SHIP LANDS. The lander is moved down onto the carved ground (OniFramework
		/// PlanetSurfaces.Carve), so the rock under it belongs to whichever subworld lies there, and the Mars Oxide and
		/// Basalt bands carry CarbonDioxide pockets (worldgen/biomes/Mars.yaml, bandSize 0.1, massOverride 0.05): live,
		/// rows 302-326 around x 87-125 read as gas between solid cells. In a box <see cref="SolidHalfWidth"/> columns each
		/// side of the landing x and <see cref="SolidDepth"/> rows down from each column's surface (its first solid cell
		/// from the top, after the carve), every cell that is not solid becomes a copy of the nearest solid cell in its own
		/// row (element, mass, temperature; nearest left or right, left on a tie), else of the solid cell above it. The
		/// sky above the surface is not touched; pockets elsewhere on Mars stay. The template's own cells are written
		/// after this (step), so the lander's slot and fill are exactly what the template says.
		/// </summary>
		private static void Solidify(TemplateSpawning.TemplateSpawner start, Sim.Cell[] cells, int width, int height)
		{
			int filled = 0, columns = 0;
			int x0 = Mathf.Max(1, start.position.x - SolidHalfWidth), x1 = Mathf.Min(width - 2, start.position.x + SolidHalfWidth);
			for (int x = x0; x <= x1; x++)
			{
				// The surface is the first solid cell under the sky: the top world-border strip is solid, so the scan
				// first passes it, then the open sky, and stops at the ground.
				int surface = -1;
				bool sky = false;
				for (int y = height - 1; y >= 0; y--)
				{
					bool solid = Solid(cells, x, y);
					if (!solid)
					{
						sky = true;
					}
					else if (sky)
					{
						surface = y;
						break;
					}
				}
				if (surface < 0)
				{
					continue;
				}
				columns++;
				for (int y = surface - 1; y >= Mathf.Max(0, surface - SolidDepth); y--)
				{
					if (Solid(cells, x, y))
					{
						continue;
					}
					int from = -1;
					for (int d = 1; d <= width && from < 0; d++)
					{
						bool l = x - d >= 0 && Solid(cells, x - d, y), r = x + d < width && Solid(cells, x + d, y);
						if (l)
						{
							from = Grid.XYToCell(x - d, y);
						}
						else if (r)
						{
							from = Grid.XYToCell(x + d, y);
						}
					}
					if (from < 0)
					{
						from = Grid.XYToCell(x, y + 1);
					}
					cells[Grid.XYToCell(x, y)] = cells[from];
					filled++;
				}
			}
			LastSolidified = filled;
			Debug.Log(Log + "LANDING-SOLID " + filled + " non-solid cells filled in " + columns + " columns x " + x0 + ".." + x1
				+ ", " + SolidDepth + " rows under each column's surface");
		}

		private static bool Solid(Sim.Cell[] cells, int x, int y)
		{
			int cell = Grid.XYToCell(x, y);
			if (!Grid.IsValidCell(cell) || cell >= cells.Length)
			{
				return false;
			}
			ushort e = cells[cell].elementIdx;
			return e < ElementLoader.elements.Count && ElementLoader.elements[e].IsSolid;
		}

		private static void Blend(TemplateSpawning.TemplateSpawner start, Sim.Cell[] cells, int seed)
		{
			List<Cell> source = start.container.cells;
			var at = new Dictionary<Vector2I, Cell>();
			foreach (Cell c in source)
			{
				at[new Vector2I(c.location_x, c.location_y)] = c;
			}
			var copy = new List<Cell>(source.Count);
			int blended = 0, kept = 0;
			foreach (Cell c in source)
			{
				var n = new Cell(c.location_x, c.location_y, c.element, c.temperature, c.mass, c.diseaseName, c.diseaseCount,
					c.preventFoWReveal, c.backwallElement, c.backwallMass, c.backwallTemperature);
				if (InBand(at, c, seed, out Vector2I dir, out int beyond))
				{
					if (Natural(start.position, c, dir, beyond, cells, out ushort idx, out float kelvin))
					{
						n.element = ElementLoader.elements[idx].id;
						n.temperature = kelvin;
						blended++;
					}
					else
					{
						kept++;
					}
				}
				copy.Add(n);
			}
			swapped = start.container;
			original = source;
			start.container.cells = copy;
			LastBlended = blended;
			LastKept = kept;
			Debug.Log(Log + "start template at " + start.position.x + "," + start.position.y + ": " + source.Count + " fill cells, "
				+ blended + " edge cells take the ground beside them, " + kept + " edge cells stay Regolith (no solid ground within "
				+ Reach + "); seed " + seed);
		}

		/// <summary>True when <paramref name="c"/> lies within its row's or column's band; <paramref name="dir"/> points out
		/// of the fill toward the nearest edge (sideways first, then down) and <paramref name="beyond"/> counts the fill cells
		/// between it and that edge.</summary>
		private static bool InBand(Dictionary<Vector2I, Cell> at, Cell c, int seed, out Vector2I dir, out int beyond)
		{
			int x = c.location_x, y = c.location_y;
			int left = Run(at, x, y, -1, 0), right = Run(at, x, y, 1, 0), below = Run(at, x, y, 0, -1);
			int dl = Depth(seed, y, 1), dr = Depth(seed, y, 2), db = Depth(seed, x, 3);
			dir = new Vector2I(0, 0);
			int best = int.MaxValue;
			if (left < dl && left < best)
			{
				best = left;
				dir = new Vector2I(-1, 0);
			}
			if (right < dr && right < best)
			{
				best = right;
				dir = new Vector2I(1, 0);
			}
			if (below < db && below < best)
			{
				best = below;
				dir = new Vector2I(0, -1);
			}
			beyond = best;
			return dir.x != 0 || dir.y != 0;
		}

		/// <summary>Fill cells beyond <paramref name="x"/>, <paramref name="y"/> in direction dx, dy before the fill ends.</summary>
		private static int Run(Dictionary<Vector2I, Cell> at, int x, int y, int dx, int dy)
		{
			int n = 0;
			while (at.ContainsKey(new Vector2I(x + dx * (n + 1), y + dy * (n + 1))))
			{
				n++;
			}
			return n;
		}

		/// <summary>The band's depth, 1..<see cref="MaxDepth"/>, for one row or column and one side: fixed by the seed.</summary>
		private static int Depth(int seed, int line, int side)
		{
			unchecked
			{
				uint h = (uint)seed * 2654435761u ^ (uint)(line + 1000) * 2246822519u ^ (uint)side * 3266489917u;
				h ^= h >> 15;
				h *= 2246822519u;
				h ^= h >> 13;
				return 1 + (int)(h % MaxDepth);
			}
		}

		/// <summary>The nearest solid natural cell beyond the fill from <paramref name="c"/> in <paramref name="dir"/>: the
		/// ground starts <paramref name="beyond"/> + 1 cells out, and is looked for <see cref="Reach"/> cells further.</summary>
		private static bool Natural(Vector2I origin, Cell c, Vector2I dir, int beyond, Sim.Cell[] cells, out ushort idx,
			out float kelvin)
		{
			idx = 0;
			kelvin = 0f;
			int x = origin.x + c.location_x, y = origin.y + c.location_y;
			for (int step = beyond + 1; step <= beyond + Reach; step++)
			{
				int cell = Grid.XYToCell(x + dir.x * step, y + dir.y * step);
				if (!Grid.IsValidCell(cell) || cell >= cells.Length)
				{
					return false;
				}
				ushort e = cells[cell].elementIdx;
				if (e < ElementLoader.elements.Count && ElementLoader.elements[e].IsSolid)
				{
					idx = e;
					kelvin = cells[cell].temperature;
					return true;
				}
			}
			return false;
		}
	}
}
