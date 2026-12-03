using HarmonyLib;
using UnityEngine;

namespace Mod3DynamicPlanet
{
	/// <summary>
	/// On Mars, open the vanilla WattsonMessage welcome dialog immediately because there is no
	/// printing-pod scene. It reads the cluster welcomeMessage from
	/// worldgen/clusters/MarsCluster.yaml, which points to STRINGS.CLUSTER_NAMES.MARS.WELCOME
	/// registered in Mod.cs. Closing it still performs vanilla game-start actions, including unpause,
	/// the first save and TM_Basics.
	///
	/// MarsDescent runs the crash landing first. At touchdown, use
	/// CameraController.ActiveWorldStarWipe to transition into the lander cabin, centred on
	/// LanderAirlock.ArrivalCell.
	/// </summary>
	internal static class MarsIntro
	{
		internal static void Install(Harmony harmony)
		{
			OniFramework.PatchTable.Declare(harmony.Id, typeof(WattsonMessage), "OnDeactivate", null, OniFramework.PatchKind.Postfix,
				typeof(MarsIntro), nameof(OnDeactivatePostfix));
		}

		private static void OnDeactivatePostfix()
		{
			if (!MarsCrew.OnMars())
			{
				return;
			}
			if (MarsDescent.Falling)
			{
				// The wipe follows crash touchdown (MarsDescent.Touchdown).
				Debug.Log("[Mod3DynamicPlanet] MarsIntro: T-00 closed during the crash descent, the cabin wipe waits for touchdown");
				return;
			}
			WipeToCabin("T-00 closed");
		}

		/// <summary>The star wipe into the cabin; from the dialog close, or from <see cref="MarsDescent"/>'s touchdown.</summary>
		internal static void WipeToCabin(string after)
		{
			if (CameraController.Instance == null)
			{
				return;
			}
			WorldContainer cabin = Cabin();
			int cell = cabin != null ? LanderAirlock.ArrivalCell(cabin) : -1;
			if (cell < 0 || !Grid.IsValidCell(cell))
			{
				Debug.LogWarning("[Mod3DynamicPlanet] MarsIntro: no lander cabin arrival cell, camera left where it is");
				return;
			}
			// ("Whole ship, centred"): the wipe frames the whole lander, engine deck to nose, not the
			// arrival cell, which is the cabin floor's left end by the airlock (LanderAirlock.Arrival (-3,-4)) and left the
			// ship off centre at vanilla's forced size 10 (CameraController).
			Vector3 centre = Grid.CellToPosCCC(cell, Grid.SceneLayer.Move);
			float size = 10f;
			if (ShipBounds(cabin, out Vector2 min, out Vector2 max))
			{
				centre = new Vector3((min.x + max.x + 1f) * 0.5f, (min.y + max.y + 1f) * 0.5f, centre.z);
				float aspect = Camera.main != null && Camera.main.aspect > 0f ? Camera.main.aspect : 16f / 9f;
				// Orthographic size is half the view's height; one cell of margin all round, capped at the player's own
				// zoom-out limit (CameraController.maxOrthographicSize 20, :67).
				size = Mathf.Clamp(Mathf.Max((max.y - min.y + 3f) * 0.5f, (max.x - min.x + 3f) * 0.5f / aspect), 10f, 20f);
			}
			Debug.Log("[Mod3DynamicPlanet] MarsIntro: " + after + ", camera to the whole lander (world " + cabin.id + ", centre "
				+ centre.x.ToString("F1") + "," + centre.y.ToString("F1") + ", size " + size.ToString("F1") + ")");
			CameraController.Instance.ActiveWorldStarWipe(cabin.id, centre, size);
		}

		/// <summary>The cells the lander's buildings cover (hull tiles included, they are buildings), so the frame is the
		/// ship and not the interior world's empty margin.</summary>
		private static bool ShipBounds(WorldContainer world, out Vector2 min, out Vector2 max)
		{
			min = new Vector2(float.MaxValue, float.MaxValue);
			max = new Vector2(float.MinValue, float.MinValue);
			foreach (BuildingComplete b in Components.BuildingCompletes.Items)
			{
				if (b == null || b.GetMyWorldId() != world.id)
				{
					continue;
				}
				Vector2I xy = Grid.CellToXY(Grid.PosToCell(b));
				min = Vector2.Min(min, new Vector2(xy.x, xy.y));
				max = Vector2.Max(max, new Vector2(xy.x, xy.y));
			}
			return min.x <= max.x;
		}

		/// <summary>The lander cabin: a craft interior with a hull door, as MarsLanderRig finds it (MarsLanderRig).</summary>
		private static WorldContainer Cabin()
		{
			foreach (WorldContainer w in ClusterManager.Instance.WorldContainers)
			{
				if (w != null && w.IsModuleInterior && Components.ClusterCraftInteriorDoors.GetWorldItems(w.id).Count > 0)
				{
					return w;
				}
			}
			return null;
		}
	}
}
