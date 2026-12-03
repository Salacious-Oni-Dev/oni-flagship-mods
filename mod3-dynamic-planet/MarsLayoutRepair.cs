using System;
using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using ProcGen;
using UnityEngine;

namespace Mod3DynamicPlanet
{
	/// <summary>
	/// Log Mars world-generation nodes and repair an unmet subworld minCount in a finalizer on
	/// WorldLayout.ConvertUnknownCells. The Mars start requires SandstoneMiniWater within two nodes. A
	/// seed with only sky and crust in that ring can fail because no eligible node exists.
	///
	/// For worlds/Mars, log the seed, node count, hash and each node's subworld without altering
	/// successful generation. Repair only the minCount exception. For each deficient subworld, select
	/// a ground node by fewest AtStart node steps, then distance to the start site, then site id.
	/// Exclude sky, crust, the landing site and subworlds with no count to spare. If no eligible node
	/// exists, preserve the original exception.
	/// </summary>
	internal static class MarsLayoutRepair
	{
		private const string Log = "[Mod3DynamicPlanet] WORLD layout: ";

		private const string MarsWorld = "worlds/Mars";

		private const string MinCountMessage = "Could not guarantee minCount of Subworld";

		private static readonly string[] NotGround =
		{
			"subworlds/mars/MarsSky", "subworlds/mars/MarsCrust", "subworlds/mars/MarsLandingSite"
		};

		private const int DumpPerLine = 16;

		internal static void Install(Harmony harmony)
		{
			OniFramework.PatchTable.Declare(harmony.Id, typeof(WorldLayout), "ConvertUnknownCells", null,
				OniFramework.PatchKind.Finalizer, typeof(MarsLayoutRepair), nameof(Finalizer));
		}

		internal static Exception Finalizer(Exception __exception, WorldLayout __instance, SeededRandom myRandom)
		{
			try
			{
				if (__instance == null || __instance.worldGen == null || __instance.worldGen.Settings.world.filePath != MarsWorld)
				{
					return __exception;
				}
				int seed = myRandom != null ? myRandom.seed : 0;
				List<VoronoiTree.Node> leaves = Leaves(__instance);
				if (__exception != null && __exception.Message.StartsWith(MinCountMessage, StringComparison.Ordinal))
				{
					if (Repair(__instance, leaves, seed))
					{
						__exception = null;
					}
					else
					{
						Debug.LogWarning(Log + "seed " + seed + ": FAILED, no ground node to give: " + __exception.Message);
					}
				}
				else if (__exception != null)
				{
					Debug.LogWarning(Log + "seed " + seed + ": FAILED: " + __exception.Message);
				}
				Dump(__instance, leaves, seed, __exception == null);
			}
			catch (Exception e)
			{
				Debug.LogWarning(Log + "the finalizer itself failed, vanilla's result stands: " + e);
			}
			return __exception;
		}

		/// <summary>The overworld's leaf nodes, lowest site id first.</summary>
		private static List<VoronoiTree.Node> Leaves(WorldLayout layout)
		{
			var leaves = new List<VoronoiTree.Node>();
			layout.GetVoronoiTree().GetLeafNodes(leaves);
			leaves.Sort((a, b) => a.site.id.CompareTo(b.site.id));
			return leaves;
		}

		private static string TypeOf(WorldLayout layout, VoronoiTree.Node leaf)
		{
			ProcGen.Node node = layout.overworldGraph.FindNodeByID(leaf.site.id);
			return node != null ? node.type : null;
		}

		private static int Steps(VoronoiTree.Node leaf)
		{
			int d;
			return leaf.minDistanceToTag != null && leaf.minDistanceToTag.TryGetValue(WorldGenTags.AtStart, out d) ? d : int.MaxValue;
		}

		private static bool Repair(WorldLayout layout, List<VoronoiTree.Node> leaves, int seed)
		{
			WorldGenSettings settings = layout.worldGen.Settings;
			List<WeightedSubWorld> wanted = settings.GetSubworldsForWorld(new List<WeightedSubworldName>(settings.world.subworldFiles));
			wanted.Sort((a, b) => string.CompareOrdinal(a.subWorld.name, b.subWorld.name));
			var minCount = new Dictionary<string, int>();
			foreach (WeightedSubWorld w in wanted)
			{
				minCount[w.subWorld.name] = w.minCount;
			}
			var count = new Dictionary<string, int>();
			Vector2 start = Vector2.zero;
			bool haveStart = false;
			foreach (VoronoiTree.Node leaf in leaves)
			{
				string type = TypeOf(layout, leaf);
				if (type != null)
				{
					int n;
					count.TryGetValue(type, out n);
					count[type] = n + 1;
				}
				if (!haveStart && Steps(leaf) == 0)
				{
					start = leaf.site.position;
					haveStart = true;
				}
			}
			var applyMethod = AccessTools.Method(typeof(WorldLayout), "ApplySubworldToNode");
			if (applyMethod == null)
			{
				Debug.LogWarning(Log + "WorldLayout.ApplySubworldToNode not found, no repair");
				return false;
			}
			bool any = false;
			foreach (WeightedSubWorld w in wanted)
			{
				int have;
				count.TryGetValue(w.subWorld.name, out have);
				for (int need = w.minCount - have; need > 0; need--)
				{
					VoronoiTree.Node best = null;
					string bestType = null;
					foreach (VoronoiTree.Node leaf in leaves)
					{
						string type = TypeOf(layout, leaf);
						int floor, n;
						if (type == null || type == w.subWorld.name || Array.IndexOf(NotGround, type) >= 0 || settings.TryGetSubWorld(type) == null)
						{
							continue;
						}
						minCount.TryGetValue(type, out floor);
						count.TryGetValue(type, out n);
						if (n <= floor)
						{
							continue;
						}
						if (best == null || Nearer(leaf, best, start))
						{
							best = leaf;
							bestType = type;
						}
					}
					if (best == null)
					{
						return false;
					}
					SubWorld old = settings.GetSubWorld(bestType);
					foreach (string tag in old.tags)
					{
						best.tags.Remove(new Tag(tag));
					}
					best.tags.Remove(new Tag(old.zoneType.ToString()));
					applyMethod.Invoke(layout, new object[] { best, w.subWorld, w.overridePower });
					count[bestType] = count[bestType] - 1;
					int now;
					count.TryGetValue(w.subWorld.name, out now);
					count[w.subWorld.name] = now + 1;
					any = true;
					Debug.Log(Log + "seed " + seed + ": REPAIR " + w.subWorld.name + " had no node its rules allow; it takes node "
						+ best.site.id + " (was " + bestType + "), " + (Steps(best) == int.MaxValue ? "no" : Steps(best).ToString())
						+ " node step(s) from the start, " + Vector2.Distance(best.site.position, start).ToString("F1") + " cells");
				}
			}
			return any;
		}

		/// <summary>True when a is nearer the start than b: node steps, then distance, then the lower site id.</summary>
		private static bool Nearer(VoronoiTree.Node a, VoronoiTree.Node b, Vector2 start)
		{
			int sa = Steps(a), sb = Steps(b);
			if (sa != sb)
			{
				return sa < sb;
			}
			float da = (a.site.position - start).sqrMagnitude, db = (b.site.position - start).sqrMagnitude;
			if (da != db)
			{
				return da < db;
			}
			return a.site.id < b.site.id;
		}

		private static void Dump(WorldLayout layout, List<VoronoiTree.Node> leaves, int seed, bool ok)
		{
			uint hash = 2166136261;
			var line = new StringBuilder();
			var lines = new List<string>();
			int inLine = 0;
			foreach (VoronoiTree.Node leaf in leaves)
			{
				string entry = leaf.site.id + "=" + (TypeOf(layout, leaf) ?? "<none>");
				foreach (char ch in entry + ";")
				{
					hash = (hash ^ ch) * 16777619;
				}
				int steps = Steps(leaf);
				line.Append(entry).Append('@').Append(steps == int.MaxValue ? "-" : steps.ToString()).Append(' ');
				if (++inLine == DumpPerLine)
				{
					lines.Add(line.ToString());
					line.Length = 0;
					inLine = 0;
				}
			}
			if (inLine > 0)
			{
				lines.Add(line.ToString());
			}
			Debug.Log(Log + "seed " + seed + ": " + (ok ? "OK" : "FAILED") + ", " + leaves.Count + " nodes, hash " + hash.ToString("x8"));
			for (int i = 0; i < lines.Count; i++)
			{
				Debug.Log(Log + "seed " + seed + " nodes " + (i + 1) + "/" + lines.Count + ": " + lines[i]);
			}
		}
	}
}
