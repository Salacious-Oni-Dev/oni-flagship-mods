using System.Collections.Generic;
using OniFramework;
using UnityEngine;

namespace Mod3DynamicPlanet
{
	/// <summary>
	/// The Storage Bin in the right-hand bay under the lander's cabin, holding the Titanium Alloy kit. The bays are Mod 6's airlock
	/// band opened up:
	/// the rows between the first deck's near hatch and the habitat's floor, two high, cabin air.
	///
	/// The bin is the lander variant of the vanilla Storage Bin (<see cref="LanderGating"/> Mod3LanderStorageLocker, in
	/// the lander alloy, so it never deconstructs into loot), placed when <see cref="RocketInteriors.OnDeckStamped"/>
	/// raises the first deck below a lander cabin (a world with the lander's hull door, <see cref="LanderAirlock.Origin"/>).
	/// It stands two cells right of the shaft, leaving the cell beside the ladder to stand on. A deck stamped again
	/// finds a building there and places nothing.
	///
	/// The kit is still laid by <see cref="HabAlloy.LayKit"/> from the cabin's furnish, new game only; the cabin and the
	/// decks are stamped on different frames in either order, so whichever of the two comes second moves the kit's
	/// chunks into the bin (<see cref="Pending"/>). The bin's filter takes the kit's alloy first, since a Storage Bin
	/// drops what its filter does not hold (TreeFilterable.UpdateFilters, DropFilteredItemsFromTargetStorage).
	/// </summary>
	internal static class BayBin
	{
		internal static string PrefabId => LanderGating.VariantId(StorageLockerConfig.ID);

		/// <summary>Columns right of the shaft the bin stands at.</summary>
		private const int OffsetX = 2;

		/// <summary>Kit chunks laid and not yet in a bin, by interior world id.</summary>
		private static readonly Dictionary<int, List<GameObject>> Pending = new Dictionary<int, List<GameObject>>();

		/// <summary>The bin placed in each interior world development.</summary>
		private static readonly Dictionary<int, Storage> Bins = new Dictionary<int, Storage>();

		/// <summary>The last placement's world and cell, and kg stored by the last move; -1 before any.</summary>
		internal static int LastWorld = -1;
		internal static int LastCell = -1;
		internal static float LastStoredKg = -1f;

		internal static void DeckStamped(DeckInfo deck)
		{
			if (deck == null || deck.Side >= 0 || deck.Index != 0 || !RocketInteriors.AirlockBaysBelow
				|| deck.Module == null || deck.Module.CraftInterface == null)
			{
				return;
			}
			WorldContainer world = ClusterManager.Instance.GetWorld(deck.WorldId);
			if (LanderAirlock.Origin(world) < 0)
			{
				return;
			}
			RocketDeckLayout layout = deck.Module.CraftInterface.GetComponent<RocketDeckLayout>();
			if (layout == null || !layout.Initialised)
			{
				return;
			}
			int row = layout.HabitatBottom - RocketInteriors.AirlockRowCount;
			int cell = Grid.XYToCell(deck.HatchX + OffsetX, row);
			string why = Blocked(cell);
			if (why != null)
			{
				Debug.Log("[Mod3DynamicPlanet] BAY-BIN world=" + deck.WorldId + " no bin at " + (deck.HatchX + OffsetX) + "," + row
					+ ": " + why);
				return;
			}
			BuildingDef def = Assets.GetBuildingDef(PrefabId);
			if (def == null)
			{
				Debug.Log("[Mod3DynamicPlanet] BAY-BIN world=" + deck.WorldId + " no " + PrefabId + " building (lander gating not registered)");
				return;
			}
			GameObject go = def.Build(cell, Orientation.Neutral, null, new[] { LanderGating.AlloyTag }, 295f, playsound: false);
			Storage storage = go == null ? null : go.GetComponent<Storage>();
			if (storage == null)
			{
				Debug.Log("[Mod3DynamicPlanet] BAY-BIN world=" + deck.WorldId + " " + PrefabId + " built no Storage");
				return;
			}
			TreeFilterable filter = go.GetComponent<TreeFilterable>();
			if (filter != null)
			{
				Element alloy = ElementLoader.FindElementByHash(HabAlloy.Hash);
				if (alloy != null)
				{
					DiscoveredResources.Instance.Discover(alloy.tag, alloy.materialCategory);
					filter.AddTagToFilter(alloy.tag);
				}
			}
			Bins[deck.WorldId] = storage;
			LastWorld = deck.WorldId;
			LastCell = cell;
			Debug.Log("[Mod3DynamicPlanet] BAY-BIN world=" + deck.WorldId + " " + PrefabId + " at " + (deck.HatchX + OffsetX) + ","
				+ row + " (right bay, filter " + (filter != null ? string.Join(",", TagNames(filter)) : "none") + ")");
			Store(deck.WorldId);
		}

		/// <summary>From <see cref="HabAlloy.LayKit"/>: the chunks just laid wait for the world's bin, or go into it now.</summary>
		internal static void KitLaid(int worldId, List<GameObject> chunks)
		{
			if (!Pending.TryGetValue(worldId, out List<GameObject> list))
			{
				list = new List<GameObject>();
				Pending[worldId] = list;
			}
			list.AddRange(chunks);
			Store(worldId);
		}

		private static void Store(int worldId)
		{
			if (!Bins.TryGetValue(worldId, out Storage bin) || bin == null || !Pending.TryGetValue(worldId, out List<GameObject> list))
			{
				return;
			}
			float kg = 0f;
			int chunks = 0;
			foreach (GameObject chunk in list)
			{
				// A chunk that merged into another on the floor (Pickupable.Absorb, Pickupable) is destroyed only at
				// the frame's end; storing it too stored its mass twice. Its mass is already in the chunk that absorbed it.
				Pickupable pick = chunk == null ? null : chunk.GetComponent<Pickupable>();
				if (chunk == null || (pick != null && pick.wasAbsorbed))
				{
					continue;
				}
				PrimaryElement pe = chunk.GetComponent<PrimaryElement>();
				float m = pe != null ? pe.Mass : 0f;
				if (bin.Store(chunk, hide_popups: true) != null)
				{
					kg += m;
					chunks++;
				}
			}
			Pending.Remove(worldId);
			LastStoredKg = kg;
			Debug.Log("[Mod3DynamicPlanet] BAY-BIN world=" + worldId + " kit stored: " + chunks + " chunks, " + kg.ToString("F0")
				+ " kg; bin holds " + bin.MassStored().ToString("F0") + " kg");
		}

		/// <summary>Why the bin cannot stand with its origin at <paramref name="cell"/> (1 x 2), or null.</summary>
		private static string Blocked(int cell)
		{
			foreach (int c in new[] { cell, Grid.CellAbove(cell) })
			{
				if (!Grid.IsValidCell(c))
				{
					return "cell " + c + " invalid";
				}
				if (Grid.Solid[c])
				{
					return "cell " + c + " solid";
				}
				if (Grid.Objects[c, (int)ObjectLayer.Building] != null)
				{
					return "cell " + c + " holds " + Grid.Objects[c, (int)ObjectLayer.Building].PrefabID();
				}
			}
			// The deck's near-hatch row under the bay: its plating may not read solid yet in the stamp's own callback
			// (SimCellOccupier sets the cell through the sim), so a tile standing there counts too.
			int below = Grid.CellBelow(cell);
			if (!Grid.IsValidCell(below) || (!Grid.Solid[below] && Grid.Objects[below, (int)ObjectLayer.FoundationTile] == null))
			{
				return "no floor under it";
			}
			return null;
		}

		private static IEnumerable<string> TagNames(TreeFilterable filter)
		{
			foreach (Tag t in filter.GetTags())
			{
				yield return t.Name;
			}
		}

		/// <summary>Self-check probe (live <c>call</c>): where the bin stands and what it holds.</summary>
		public static string Status()
		{
			var parts = new List<string>();
			foreach (KeyValuePair<int, Storage> kv in Bins)
			{
				parts.Add("world " + kv.Key + ": " + (kv.Value == null ? "gone" : kv.Value.MassStored().ToString("F0") + " kg in "
					+ kv.Value.items.Count + " items at cell " + Grid.PosToCell(kv.Value)));
			}
			return "BAY-BIN last world " + LastWorld + " cell " + LastCell + " stored " + LastStoredKg.ToString("F0") + " kg; "
				+ (parts.Count == 0 ? "no bins" : string.Join("; ", parts.ToArray()))
				+ "; pending " + Pending.Count;
		}
	}
}
