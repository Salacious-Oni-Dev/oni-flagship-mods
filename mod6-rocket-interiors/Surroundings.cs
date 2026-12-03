using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using OniFramework;
using UnityEngine;

namespace Mod6RocketInteriors
{
	/// <summary>
	/// The world outside a landed craft, drawn in the cells beside its hull.
	///
	/// WHICH CELLS. The interior box's outside cells are the ones the composer zones Space (RocketInteriors,
	/// InteriorZone: RocketInterior inside the hull, Space outside), which is what draws the starfield there. Each gets one
	/// quad; no zone, cell, mass or building is touched (the zone is read by the sim too).
	///
	/// WHERE ON THE PLANET. The hull is far taller and wider than the modules it stands for, so the map runs deck by
	/// deck: a deck's rows span its own module's rows on the planet (a module is <see cref="Building.GetExtents"/> of the
	/// module building, which stands in the exterior world), the habitat's rows its habitat module's, so a hull row is
	/// buried exactly when the module it belongs to is. Rows past the top or bottom deck run on one to one. Across, a
	/// column k cells outside the hull maps to the cell k outside that module's side; a column over the hull (above the
	/// nose, under the engine) is spread across the module's width.
	///
	/// HOW IT LOOKS. A solid cell is drawn with the ground renderer's own opaque material for its element
	/// (GroundRenderer, elementMaterials[id].opaque; its alpha-test map is white:610, so the quad's uv does not
	/// matter and the texture is the ground's own), or with the element's colour when there is none. An open cell (gas,
	/// vacuum) is the sky: <see cref="SkyColour"/>. A liquid cell is its substance colour. A cell still under the fog of
	/// war is black. With no landed craft nothing is drawn, and the starfield stays: a craft in flight is in space.
	///
	/// WHEN. Built with the decks' art (<see cref="ExteriorArt"/>, at a deck's stamp and on load), and again every 4 s
	/// while the interior is the world on screen (<see cref="SurroundingsView"/>), so a hab being built beside the lander
	/// shows up. Never per frame.
	/// </summary>
	internal static class Surroundings
	{
		/// <summary>The Martian daytime sky (a dusty butterscotch); a look call, the at playtest.</summary>
		internal static Color SkyColour = new Color(0.69f, 0.49f, 0.36f, 1f);
		internal static Color FogColour = new Color(0.02f, 0.02f, 0.02f, 1f);

		/// <summary>Live switch: false draws solids flat in their element colour instead of the ground material.</summary>
		public static bool UseGroundMaterial = true;

		private static readonly Dictionary<int, List<GameObject>> drawn = new Dictionary<int, List<GameObject>>();
		private static Shader flatShader;
		private static Material flatMaterial;

		internal static int LastWorld = -1;
		internal static int LastCells = -1;
		internal static int LastSolid = -1;
		internal static int LastSky = -1;
		internal static int LastFog = -1;
		internal static string LastNote = "never";

		private struct Span
		{
			public int Lo, Hi;          // interior rows, inclusive
			public Extents Module;      // the module on the planet
			public int WorldId;         // the planet's world
		}

		internal static void Refresh(int worldId)
		{
			Clear(worldId);
			WorldContainer world = ClusterManager.Instance == null ? null : ClusterManager.Instance.GetWorld(worldId);
			Clustercraft craft = world == null ? null : world.GetComponent<Clustercraft>();
			RocketDeckLayout layout = world == null ? null : world.GetComponent<RocketDeckLayout>();
			if (craft == null || layout == null || !layout.Initialised)
			{
				return;
			}
			world.gameObject.AddOrGet<SurroundingsView>();
			LastWorld = worldId;
			if (craft.Status != Clustercraft.CraftStatus.Grounded)
			{
				Note(worldId, "craft not grounded (" + craft.Status + "): starfield kept");
				return;
			}
			IList<DeckInfo> decks = RocketInteriors.GetDecks(craft);
			var spans = new List<Span>();
			int hullL = int.MaxValue, hullR = int.MinValue;
			foreach (DeckInfo d in decks)
			{
				Building b = d.Module == null ? null : d.Module.GetComponent<Building>();
				if (b == null)
				{
					continue;
				}
				spans.Add(new Span { Lo = d.Cells.yMin, Hi = d.Cells.yMax - 1, Module = b.GetExtents(), WorldId = d.Module.GetMyWorldId() });
				hullL = Mathf.Min(hullL, d.Cells.xMin);
				hullR = Mathf.Max(hullR, d.Cells.xMax - 1);
			}
			Building hab = HabitatModule(craft, decks);
			if (hab != null)
			{
				spans.Add(new Span { Lo = layout.HabitatBottom, Hi = layout.HabitatTop, Module = hab.GetExtents(), WorldId = hab.GetMyWorldId() });
			}
			if (spans.Count == 0 || hullL > hullR)
			{
				Note(worldId, "no deck or habitat module to map");
				return;
			}
			spans.Sort((a, c) => a.Lo.CompareTo(c.Lo));
			int hullW = hullR - hullL + 1;

			var byMaterial = new Dictionary<Material, Quads>();
			Quads flat = new Quads();
			int cells = 0, solid = 0, sky = 0, fog = 0;
			var zones = World.Instance.zoneRenderData.worldZoneTypes;
			int x0 = world.WorldOffset.x, y0 = world.WorldOffset.y;
			for (int y = y0; y < y0 + world.Height; y++)
			{
				Span s = SpanFor(spans, y);
				int my = MarsRow(s, y);
				for (int x = x0; x < x0 + world.Width; x++)
				{
					int cell = Grid.XYToCell(x, y);
					if (!Grid.IsValidCell(cell) || zones[cell] != ProcGen.SubWorld.ZoneType.Space)
					{
						continue;
					}
					int mx = x < hullL ? s.Module.x - (hullL - x)
						: x > hullR ? s.Module.x + s.Module.width - 1 + (x - hullR)
						: s.Module.x + (x - hullL) * s.Module.width / hullW;
					int mcell = Grid.XYToCell(mx, my);
					cells++;
					if (!Grid.IsValidCell(mcell) || Grid.WorldIdx[mcell] != s.WorldId || !Grid.IsVisible(mcell))
					{
						flat.Add(x, y, FogColour);
						fog++;
						continue;
					}
					Element e = Grid.Element[mcell];
					if (e.IsSolid)
					{
						Material m = UseGroundMaterial ? GroundOpaque(e.id) : null;
						if (m != null)
						{
							if (!byMaterial.TryGetValue(m, out Quads q))
							{
								q = new Quads();
								byMaterial[m] = q;
							}
							q.Add(x, y, Color.white);
						}
						else
						{
							flat.Add(x, y, e.substance != null ? (Color)e.substance.colour : Color.grey);
						}
						solid++;
					}
					else if (e.IsLiquid)
					{
						flat.Add(x, y, e.substance != null ? (Color)e.substance.colour : SkyColour);
					}
					else
					{
						flat.Add(x, y, SkyColour);
						sky++;
					}
				}
			}
			var made = new List<GameObject>();
			// Behind the module art. ExteriorArt stretches the engine's art, thrusters included, onto Backwall over the cells below the deck;
			// at that depth the opaque ground quads hid it (/), and leaving those cells out showed the
			// starfield around it. One layer back, the ground (opaque, depth-written) is behind the art, and the flat quads,
			// in the art's own queue (Klei_BatchedAnimation "Transparent+500" = 3500, ZWrite Off), sort back to front.
			float z = Grid.GetLayerZ(Grid.SceneLayer.Background);
			foreach (KeyValuePair<Material, Quads> kv in byMaterial)
			{
				made.Add(kv.Value.Make("Mod6Surroundings " + kv.Key.name, kv.Key, z));
			}
			Material fm = FlatMaterial();
			if (fm != null && flat.Count > 0)
			{
				made.Add(flat.Make("Mod6Surroundings flat", fm, z));
			}
			drawn[worldId] = made;
			LastCells = cells;
			LastSolid = solid;
			LastSky = sky;
			LastFog = fog;
			Note(worldId, cells + " outside cells: " + solid + " ground (" + byMaterial.Count + " ground material(s)), " + sky
				+ " sky, " + fog + " fog; " + spans.Count + " span(s), hull x " + hullL + ".." + hullR);
		}

		private static void Note(int worldId, string what)
		{
			// The 4 s rebuild repeats the same line; log only a change.
			if (what == LastNote)
			{
				return;
			}
			LastNote = what;
			Debug.Log("[Mod6RocketInteriors] SURROUNDINGS world=" + worldId + " " + what);
		}

		private static void Clear(int worldId)
		{
			if (drawn.TryGetValue(worldId, out List<GameObject> old))
			{
				foreach (GameObject go in old)
				{
					if (go != null)
					{
						MeshFilter f = go.GetComponent<MeshFilter>();
						if (f != null && f.sharedMesh != null)
						{
							Object.Destroy(f.sharedMesh);
						}
						Util.KDestroyGameObject(go);
					}
				}
				drawn.Remove(worldId);
			}
		}

		private static Span SpanFor(List<Span> spans, int y)
		{
			foreach (Span s in spans)
			{
				if (y >= s.Lo && y <= s.Hi)
				{
					return s;
				}
			}
			if (y < spans[0].Lo)
			{
				return spans[0];
			}
			if (y > spans[spans.Count - 1].Hi)
			{
				return spans[spans.Count - 1];
			}
			Span best = spans[0];
			int gap = int.MaxValue;
			foreach (Span s in spans)
			{
				int g = Mathf.Min(Mathf.Abs(y - s.Lo), Mathf.Abs(y - s.Hi));
				if (g < gap)
				{
					gap = g;
					best = s;
				}
			}
			return best;
		}

		private static int MarsRow(Span s, int y)
		{
			if (y < s.Lo)
			{
				return s.Module.y - (s.Lo - y);
			}
			if (y > s.Hi)
			{
				return s.Module.y + s.Module.height - 1 + (y - s.Hi);
			}
			return s.Module.y + (y - s.Lo) * s.Module.height / (s.Hi - s.Lo + 1);
		}

		/// <summary>The craft's habitat: the module that is no deck and carries passengers.</summary>
		private static Building HabitatModule(Clustercraft craft, IList<DeckInfo> decks)
		{
			var deckModules = new HashSet<RocketModuleCluster>();
			foreach (DeckInfo d in decks)
			{
				if (d.Module != null)
				{
					deckModules.Add(d.Module);
				}
			}
			foreach (Ref<RocketModuleCluster> r in craft.ModuleInterface.ClusterModules)
			{
				RocketModuleCluster m = r.Get();
				if (m != null && !deckModules.Contains(m) && m.GetComponent<PassengerRocketModule>() != null)
				{
					return m.GetComponent<Building>();
				}
			}
			return null;
		}

		/// <summary>GroundRenderer's opaque material for an element (a private dictionary of a private struct).</summary>
		private static Material GroundOpaque(SimHashes id)
		{
			GroundRenderer g = World.Instance == null ? null : World.Instance.groundRenderer;
			IDictionary dict = g == null ? null : Traverse.Create(g).Field("elementMaterials").GetValue() as IDictionary;
			if (dict == null || !dict.Contains(id))
			{
				return null;
			}
			return Traverse.Create(dict[id]).Field("opaque").GetValue<Material>();
		}

		private static Material FlatMaterial()
		{
			if (flatMaterial != null)
			{
				return flatMaterial;
			}
			flatShader = flatShader ?? Shader.Find("Sprites/Default") ?? Shader.Find("UI/Default");
			if (flatShader == null)
			{
				return null;
			}
			flatMaterial = new Material(flatShader) { renderQueue = 3500, mainTexture = Texture2D.whiteTexture, name = "Mod6SurroundingsFlat" };
			return flatMaterial;
		}

		/// <summary>One quad per cell, cell (x, y) covering [x, x+1] x [y, y+1] in world units.</summary>
		private sealed class Quads
		{
			private readonly List<Vector3> v = new List<Vector3>();
			private readonly List<Vector2> uv = new List<Vector2>();
			private readonly List<Color> c = new List<Color>();
			private readonly List<int> t = new List<int>();

			public int Count => v.Count / 4;

			public void Add(int x, int y, Color colour)
			{
				int i = v.Count;
				v.Add(new Vector3(x, y, 0f));
				v.Add(new Vector3(x + 1, y, 0f));
				v.Add(new Vector3(x, y + 1, 0f));
				v.Add(new Vector3(x + 1, y + 1, 0f));
				uv.Add(new Vector2(0f, 0f));
				uv.Add(new Vector2(1f, 0f));
				uv.Add(new Vector2(0f, 1f));
				uv.Add(new Vector2(1f, 1f));
				for (int k = 0; k < 4; k++)
				{
					c.Add(colour);
				}
				t.Add(i);
				t.Add(i + 2);
				t.Add(i + 1);
				t.Add(i + 1);
				t.Add(i + 2);
				t.Add(i + 3);
			}

			public GameObject Make(string name, Material material, float z)
			{
				var mesh = new Mesh { name = name };
				mesh.indexFormat = v.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
				mesh.SetVertices(v);
				mesh.SetUVs(0, uv);
				mesh.SetColors(c);
				mesh.SetTriangles(t, 0);
				mesh.RecalculateBounds();
				var go = new GameObject(name);
				go.transform.position = new Vector3(0f, 0f, z);
				go.AddComponent<MeshFilter>().sharedMesh = mesh;
				go.AddComponent<MeshRenderer>().sharedMaterial = material;
				return go;
			}
		}

		/// <summary>Self-check probe (live <c>call</c>): the last build's counts.</summary>
		public static string Status()
		{
			return "SURROUNDINGS world " + LastWorld + ": " + LastNote + " (cells " + LastCells + ", ground " + LastSolid + ", sky "
				+ LastSky + ", fog " + LastFog + ", ground material " + UseGroundMaterial + ")";
		}

		/// <summary>Self-check probe (live <c>call</c>): rebuild the active world's view now.</summary>
		public static string RefreshActive()
		{
			if (ClusterManager.Instance == null)
			{
				return "no cluster";
			}
			Refresh(ClusterManager.Instance.activeWorldId);
			return Status();
		}
	}

	/// <summary>On a craft's interior world: rebuilds <see cref="Surroundings"/> every 4 s while that world is on
	/// screen. A behaviour on the world, so it goes with it; not saved state (added again at the first redraw).</summary>
	public sealed class SurroundingsView : KMonoBehaviour, ISim4000ms
	{
		public void Sim4000ms(float dt)
		{
			WorldContainer world = GetComponent<WorldContainer>();
			if (world != null && ClusterManager.Instance != null && ClusterManager.Instance.activeWorldId == world.id)
			{
				Surroundings.Refresh(world.id);
			}
		}
	}
}
