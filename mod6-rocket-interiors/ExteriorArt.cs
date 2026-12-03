using System.Collections.Generic;
using OniFramework;
using UnityEngine;

namespace Mod6RocketInteriors
{
	/// <summary>
	/// Draw the module's grounded animation behind each deck on Grid.SceneLayer.Backwall. Measure its
	/// first frame with ArtRect and stretch it across the deck box rather than fitting it uniformly to
	/// the module footprint. The nose box includes its fairing row and the engine box includes the
	/// thruster block. Transparent exterior tiles reveal this backdrop. Use AnimFiles[0] from the
	/// module BuildingDef for every module.
	///
	/// The nose narrows toward its tip, so AddCut builds a mesh from the same first frame and clips it
	/// row by row between the hull walls. Rebuild this mesh on redraw rather than every frame.
	///
	/// These effects are not saved. ExteriorArtAnchor queues a redraw when deck tiles spawn after
	/// stamping or loading, and when they are removed. This changes appearance only; it does not alter
	/// cells, mass or buildings.
	/// </summary>
	internal static class ExteriorArt
	{
		private const string Grounded = "grounded";

		private static readonly Dictionary<int, List<GameObject>> sprites = new Dictionary<int, List<GameObject>>();

		// World -> the frame its redraw was asked for. A frame number, not a pending flag: a callback lost with the
		// scheduler of an unloaded game must not block that world id in the next one.
		private static readonly Dictionary<int, int> queuedFrame = new Dictionary<int, int>();

		internal static int LastWorld = -1;
		internal static int LastCount = -1;

		internal static void DeckStamped(DeckInfo deck)
		{
			if (deck != null)
			{
				Queue(deck.WorldId);
			}
		}

		/// <summary>Redraw a world's art next frame, once however many tiles ask in this one (a deck stamps or
		/// loads dozens).</summary>
		internal static void Queue(int worldId)
		{
			if (worldId < 0 || GameScheduler.Instance == null
				|| (queuedFrame.TryGetValue(worldId, out int frame) && frame == Time.frameCount))
			{
				return;
			}
			queuedFrame[worldId] = Time.frameCount;
			GameScheduler.Instance.ScheduleNextFrame("Mod6RocketInteriors.ExteriorArt", _ => Refresh(worldId));
		}

		private static void Refresh(int worldId)
		{
			if (sprites.TryGetValue(worldId, out List<GameObject> old))
			{
				foreach (GameObject s in old)
				{
					if (s != null)
					{
						Util.KDestroyGameObject(s);
					}
				}
				sprites.Remove(worldId);
			}
			WorldContainer world = ClusterManager.Instance == null ? null : ClusterManager.Instance.GetWorld(worldId);
			Clustercraft craft = world == null ? null : world.GetComponent<Clustercraft>();
			if (craft == null)
			{
				return;
			}
			var made = new List<GameObject>();
			foreach (DeckInfo deck in RocketInteriors.GetDecks(craft))
			{
				BuildingDef def = Assets.GetBuildingDef(deck.PrefabId);
				if (def == null || def.AnimFiles == null || def.AnimFiles.Length == 0 || def.AnimFiles[0] == null)
				{
					continue;
				}
				if (deck.Kind == DeckKind.Tank)
				{
					// Tank decks draw no module backdrop; nose and engine decks retain theirs.
					continue;
				}
				RectInt box = deck.Cells;
				if (deck.Kind == DeckKind.Nose)
				{
					// The body behind the room, cut to the stepped hull, and the cap as its own piece in front, on the
					// ceiling row's width and CapRows tall above it.
					RectInt top = Bounds(OwnerDeckLayout.ExteriorTop, deck.HatchX, deck.Cells.yMax - 1);
					GameObject cut = AddCut(def, box, Grid.SceneLayer.Backwall, Rect.MinMaxRect(0f, 0f, 1f, 1f - CapFraction), true);
					GameObject cap = cut == null ? null : AddCut(def, new RectInt(top.xMin, top.yMin, top.width, CapRows),
						Grid.SceneLayer.TileFront, Rect.MinMaxRect(CapLeft, 1f - CapFraction, CapRight, 1f), false);
					if (cut != null && cap != null)
					{
						made.Add(cut);
						made.Add(cap);
						continue;
					}
					if (cut != null)
					{
						Util.KDestroyGameObject(cut);
					}
					box = Union(box, top);
				}
				else if (deck.Kind == DeckKind.Engine)
				{
					box = Union(box, Bounds(OwnerDeckLayout.ExteriorBottom, deck.HatchX, deck.Cells.yMin));
					// Extend the module art one row above its measured top so it runs behind the next deck's floor
					// tiles. Those tiles cover the overlap and prevent a visible strip of backwall below the
					// ceiling.
					box = new RectInt(box.xMin, box.yMin, box.width, box.height + 1);
				}
				Add(made, def, box, Grid.SceneLayer.Backwall);
			}
			HullLook.TrimZone(RocketInteriors.GetDecks(craft));
			sprites[worldId] = made;
			LastWorld = worldId;
			LastCount = made.Count;
			Debug.Log("[Mod6RocketInteriors] EXTERIOR-ART world=" + worldId + ": " + made.Count + " sprite(s)");
			// Draw the planet beside the hull in the exterior cells.
			Surroundings.Refresh(worldId);
		}

		/// <summary>The module's drawn art stretched onto <paramref name="box"/> (world cells): its measured rect's
		/// corners land on the box's corners, each axis scaled on its own. Art that cannot be measured falls back to the
		/// footprint (a building kanim's pivot is the bottom centre of its footprint), stretched the same way.</summary>
		private static void Add(List<GameObject> made, BuildingDef def, RectInt box, Grid.SceneLayer layer)
		{
			if (box.width <= 0 || box.height <= 0 || def.WidthInCells <= 0 || def.HeightInCells <= 0)
			{
				return;
			}
			Rect art = ArtRect(def.AnimFiles[0]);
			bool measured = art.width > 0f && art.height > 0f;
			if (!measured)
			{
				art = new Rect(-def.WidthInCells * 0.5f, 0f, def.WidthInCells, def.HeightInCells);
			}
			float sx = box.width / art.width, sy = box.height / art.height;
			var pos = new Vector3(box.xMin - art.xMin * sx, box.yMin - art.yMin * sy, Grid.GetLayerZ(layer));
			KBatchedAnimController kbac = FXHelpers.CreateEffect(def.AnimFiles[0].name, pos, null, false, layer);
			kbac.animWidth = sx;
			kbac.animHeight = sy;
			kbac.Play(Grounded, KAnim.PlayMode.Loop);
			made.Add(kbac.gameObject);
			Debug.Log(string.Format("[Mod6RocketInteriors] EXTERIOR-ART {0}: art ({1:F2},{2:F2}) {3:F2}x{4:F2} {5} -> box ({6},{7}) "
				+ "{8}x{9}, scale {10:F2}x{11:F2}", def.PrefabID, art.xMin, art.yMin, art.width, art.height,
				measured ? "measured" : "footprint", box.xMin, box.yMin, box.width, box.height, sx, sy));
		}

		private static Shader cutShader;

		/// <summary>The nose art's cap, measured on the reference (143x86, art 135x73): the red dome and the two
		/// plated bands under it are the top 0.40 of the art's height and span 0.12..0.88 of its width.</summary>
		private const float CapFraction = 0.40f, CapLeft = 0.12f, CapRight = 0.88f;

		/// <summary>Rows the cap stands above the nose's ceiling row.</summary>
		private const int CapRows = 2;

		/// <summary>The art of <see cref="Add"/> as a mesh cut to the hull: each element of the anim's first frame is a
		/// quad (symbol frame box through the element's transform, KAnim; box corner and uv corner pair
		/// min with min, KGlobalAnimParser), stretched onto <paramref name="box"/> as Add stretches the anim and
		/// clipped to every row's span of tiles. Elements are stored front first, so they are written last first. Drawn
		/// with the sprite shader on the anims' queue, as the Library's DepthBox is (DepthBox). Null when the art
		/// cannot be read or no row has a tile; the caller then falls back to the stretched anim.
		/// <para><paramref name="part"/> is the piece of the art drawn, as fractions of the art's rect from its bottom
		/// left; that piece fills <paramref name="box"/>. <paramref name="toTiles"/> false draws the whole box.</para></summary>
		private static GameObject AddCut(BuildingDef def, RectInt box, Grid.SceneLayer layer, Rect part, bool toTiles)
		{
			KAnimFile file = def.AnimFiles[0];
			Rect art = ArtRect(file);
			KAnimFileData data = file.GetData();
			KAnim.Anim anim = data == null ? null : data.GetAnim(Grounded);
			KAnim.Build build = data == null ? null : data.build;
			if (art.width <= 0f || art.height <= 0f || anim == null || build == null
				|| !anim.TryGetFrame(build.batchTag, 0, out KAnim.Anim.Frame frame))
			{
				return null;
			}
			// One rect per run of rows with the same span of tiles.
			var spans = new List<Rect>();
			if (!toTiles)
			{
				spans.Add(Rect.MinMaxRect(box.xMin, box.yMin, box.xMax, box.yMax));
			}
			for (int y = box.yMin; toTiles && y < box.yMax; y++)
			{
				int left = int.MaxValue, right = int.MinValue;
				for (int x = box.xMin; x < box.xMax; x++)
				{
					int cell = Grid.XYToCell(x, y);
					if (Grid.IsValidCell(cell) && Grid.Objects[cell, (int)ObjectLayer.FoundationTile] != null)
					{
						left = Mathf.Min(left, x);
						right = Mathf.Max(right, x);
					}
				}
				if (left > right)
				{
					continue;
				}
				Rect last = spans.Count > 0 ? spans[spans.Count - 1] : default(Rect);
				if (spans.Count > 0 && last.xMin == left && last.xMax == right + 1 && last.yMax == y)
				{
					spans[spans.Count - 1] = Rect.MinMaxRect(left, last.yMin, right + 1, y + 1);
				}
				else
				{
					spans.Add(Rect.MinMaxRect(left, y, right + 1, y + 1));
				}
			}
			if (spans.Count == 0)
			{
				return null;
			}
			if (cutShader == null)
			{
				cutShader = Shader.Find("Sprites/Default") ?? Shader.Find("UI/Default");
				if (cutShader == null)
				{
					return null;
				}
			}
			float sx = box.width / (art.width * part.width), sy = box.height / (art.height * part.height);
			float ax = art.xMin + part.xMin * art.width, ay = art.yMin + part.yMin * art.height;
			KBatchGroupData group = KAnimBatchManager.Instance().GetBatchGroupData(data.animBatchTag);
			Texture2D texture = null;
			int otherTexture = 0;
			var vertices = new List<Vector3>();
			var uvs = new List<Vector2>();
			var colours = new List<Color>();
			var indices = new List<int>();
			var poly = new List<Vector4>();
			var next = new List<Vector4>();
			for (int i = frame.numElements - 1; i >= 0; i--)
			{
				KAnim.Anim.FrameElement element = group.GetFrameElement(frame.firstElementIdx + i);
				KAnim.Build.Symbol symbol = build.GetSymbol(element.symbol);
				if (symbol == null || element.multAlpha <= 0f)
				{
					continue;
				}
				KAnim.Build.SymbolFrameInstance sfi = symbol.GetFrame(element.frame);
				Texture2D tex = group.GetTexure(sfi.buildImageIdx);
				if (texture == null)
				{
					texture = tex;
				}
				if (tex == null || tex != texture)
				{
					otherTexture++;
					continue;
				}
				var quad = new Vector4[4];
				for (int c = 0; c < 4; c++)
				{
					bool maxX = c == 1 || c == 2, maxY = c >= 2;
					Vector3 p = element.transform.MultiplyPoint(new Vector3(maxX ? sfi.bboxMax.x : sfi.bboxMin.x,
						maxY ? sfi.bboxMax.y : sfi.bboxMin.y, 0f));
					quad[c] = new Vector4(box.xMin + (p.x * 0.005f - ax) * sx, box.yMin + (-p.y * 0.005f - ay) * sy,
						maxX ? sfi.uvMax.x : sfi.uvMin.x, maxY ? sfi.uvMax.y : sfi.uvMin.y);
				}
				var colour = new Color(1f, 1f, 1f, element.multAlpha);
				foreach (Rect span in spans)
				{
					poly.Clear();
					poly.AddRange(quad);
					Clip(poly, next, 0, span.xMin, true);
					Clip(poly, next, 0, span.xMax, false);
					Clip(poly, next, 1, span.yMin, true);
					Clip(poly, next, 1, span.yMax, false);
					if (poly.Count < 3)
					{
						continue;
					}
					int first = vertices.Count;
					foreach (Vector4 v in poly)
					{
						vertices.Add(new Vector3(v.x, v.y, 0f));
						uvs.Add(new Vector2(v.z, v.w));
						colours.Add(colour);
					}
					for (int t = 1; t < poly.Count - 1; t++)
					{
						indices.Add(first);
						indices.Add(first + t);
						indices.Add(first + t + 1);
					}
				}
			}
			if (indices.Count == 0 || texture == null)
			{
				return null;
			}
			var mesh = new Mesh { name = "Mod6ExteriorArtCut" };
			mesh.SetVertices(vertices);
			mesh.SetUVs(0, uvs);
			mesh.SetColors(colours);
			mesh.SetTriangles(indices, 0);
			mesh.RecalculateBounds();
			var go = new GameObject("Mod6ExteriorArtCut " + def.PrefabID);
			go.transform.position = new Vector3(0f, 0f, Grid.GetLayerZ(layer));
			go.AddComponent<MeshFilter>().sharedMesh = mesh;
			go.AddComponent<MeshRenderer>().sharedMaterial = new Material(cutShader) { renderQueue = 3500, mainTexture = texture };
			Debug.Log(string.Format("[Mod6RocketInteriors] EXTERIOR-ART {0}: " + (toTiles ? "cut mesh" : "cap mesh") + ", art ({1:F2},{2:F2}) {3:F2}x{4:F2} -> box ({5},{6}) "
				+ "{7}x{8}, scale {9:F2}x{10:F2}, {11} span(s), {12} triangle(s), shader {13}{14}", def.PrefabID, art.xMin, art.yMin,
				art.width, art.height, box.xMin, box.yMin, box.width, box.height, sx, sy, spans.Count, indices.Count / 3,
				cutShader.name, otherTexture > 0 ? ", " + otherTexture + " element(s) on another texture left out" : ""));
			return go;
		}

		/// <summary>Sutherland-Hodgman against one axis-aligned edge; x, y, u and v are interpolated together, which is
		/// exact because a quad's uv is an affine function of its position.</summary>
		private static void Clip(List<Vector4> poly, List<Vector4> scratch, int axis, float edge, bool keepAbove)
		{
			scratch.Clear();
			for (int i = 0; i < poly.Count; i++)
			{
				Vector4 a = poly[i], b = poly[(i + 1) % poly.Count];
				float da = (keepAbove ? a[axis] - edge : edge - a[axis]), db = (keepAbove ? b[axis] - edge : edge - b[axis]);
				if (da >= 0f)
				{
					scratch.Add(a);
				}
				if ((da >= 0f) != (db >= 0f))
				{
					scratch.Add(Vector4.Lerp(a, b, da / (da - db)));
				}
			}
			poly.Clear();
			poly.AddRange(scratch);
		}

		private static readonly Dictionary<string, Rect> artRects = new Dictionary<string, Rect>();

		/// <summary>What the kanim draws in the first frame of <c>grounded</c>, in world units at scale 1, relative to
		/// the anim's origin: the union of every frame element's symbol bbox through the element's transform
		/// (KAnim; read as FaceGraph does). Kanim space is y-down at 0.005 world units per
		/// unit, the conversion KGlobalAnimParser applies to a frame's own bbox. Zero size when unreadable.</summary>
		internal static Rect ArtRect(KAnimFile file)
		{
			if (file == null)
			{
				return default(Rect);
			}
			if (artRects.TryGetValue(file.name, out Rect cached))
			{
				return cached;
			}
			Rect rect = default(Rect);
			KAnimFileData data = file.GetData();
			KAnim.Anim anim = data == null ? null : data.GetAnim(Grounded);
			KAnim.Build build = data == null ? null : data.build;
			if (anim != null && build != null && anim.TryGetFrame(build.batchTag, 0, out KAnim.Anim.Frame frame))
			{
				KBatchGroupData group = KAnimBatchManager.Instance().GetBatchGroupData(data.animBatchTag);
				float xMin = float.MaxValue, yMin = float.MaxValue, xMax = float.MinValue, yMax = float.MinValue;
				for (int i = 0; i < frame.numElements; i++)
				{
					KAnim.Anim.FrameElement element = group.GetFrameElement(frame.firstElementIdx + i);
					KAnim.Build.Symbol symbol = build.GetSymbol(element.symbol);
					if (symbol == null || element.multAlpha <= 0f)
					{
						continue;
					}
					KAnim.Build.SymbolFrameInstance sfi = symbol.GetFrame(element.frame);
					foreach (Vector2 c in new[] { sfi.bboxMin, new Vector2(sfi.bboxMin.x, sfi.bboxMax.y), sfi.bboxMax,
						new Vector2(sfi.bboxMax.x, sfi.bboxMin.y) })
					{
						Vector3 p = element.transform.MultiplyPoint(new Vector3(c.x, c.y, 0f));
						float x = p.x * 0.005f, y = -p.y * 0.005f;
						xMin = Mathf.Min(xMin, x);
						xMax = Mathf.Max(xMax, x);
						yMin = Mathf.Min(yMin, y);
						yMax = Mathf.Max(yMax, y);
					}
				}
				if (xMax > xMin && yMax > yMin)
				{
					rect = Rect.MinMaxRect(xMin, yMin, xMax, yMax);
				}
			}
			artRects[file.name] = rect;
			return rect;
		}

		/// <summary>World cells covered by a fixture list stamped at (hatchX, anchorRow).</summary>
		private static RectInt Bounds(DeckFixture[] tiles, int hatchX, int anchorRow)
		{
			if (tiles.Length == 0)
			{
				return new RectInt(0, 0, 0, 0);
			}
			int xMin = int.MaxValue, yMin = int.MaxValue, xMax = int.MinValue, yMax = int.MinValue;
			foreach (DeckFixture f in tiles)
			{
				xMin = Mathf.Min(xMin, hatchX + f.X);
				xMax = Mathf.Max(xMax, hatchX + f.X);
				yMin = Mathf.Min(yMin, anchorRow + f.Y);
				yMax = Mathf.Max(yMax, anchorRow + f.Y);
			}
			return new RectInt(xMin, yMin, xMax - xMin + 1, yMax - yMin + 1);
		}

		private static RectInt Union(RectInt a, RectInt b)
		{
			if (b.width <= 0 || b.height <= 0)
			{
				return a;
			}
			int xMin = Mathf.Min(a.xMin, b.xMin), yMin = Mathf.Min(a.yMin, b.yMin);
			return new RectInt(xMin, yMin, Mathf.Max(a.xMax, b.xMax) - xMin, Mathf.Max(a.yMax, b.yMax) - yMin);
		}
	}

	/// <summary>On every deck tile: tells <see cref="ExteriorArt"/> its world changed. It holds no state and is not
	/// saved, so saves made before it load unchanged.</summary>
	public sealed class ExteriorArtAnchor : KMonoBehaviour
	{
		protected override void OnSpawn()
		{
			base.OnSpawn();
			ExteriorArt.Queue(this.GetMyWorldId());
		}

		protected override void OnCleanUp()
		{
			if (!Game.IsQuitting())
			{
				ExteriorArt.Queue(this.GetMyWorldId());
			}
			base.OnCleanUp();
		}
	}
}
