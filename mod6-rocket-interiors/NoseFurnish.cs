using System.Collections.Generic;
using OniFramework;
using UnityEngine;

namespace Mod6RocketInteriors
{
	/// <summary>
	/// Stock life support when the nose deck is stamped, using 295 K contents as LanderFurnish does
	/// for the cabin. Fill the Gas Reservoir to 15 percent capacity with 21 percent oxygen and 79
	/// percent nitrogen by mass, the Liquid Reservoir to 15 percent with Water, the Water Sieve with
	/// its full Sand filter load, and the Storage Tile at world (275,48), local (7,2), to 15 percent
	/// with Sand.
	///
	/// Store gas in the reservoir Storage rather than deck cells. Nose pipes route it to the Canister
	/// Filler. Loose gas canisters are unmerged pickupables, matching Bottler and Substance behavior.
	/// The Canister Drainer initially accepts both gases and feeds the Oxygen filter and reservoir.
	/// The cabin chip can narrow that checklist to control the mix. Find Lander Alloy fixture variants
	/// by their base ids through IsOrCopies.
	///
	/// Air at 21 percent oxygen by mass is 18.9 percent oxygen by moles. At 101 kPa it provides about
	/// 19 kPa oxygen partial pressure, above AirPhysiology's 16 kPa safe threshold. Without Mod 2's
	/// Nitrogen, load only the oxygen share.
	/// </summary>
	internal static class NoseFurnish
	{
		/// <summary>The id itself, or a registered copy of it: the lander cabin's buildings are Mod 3's Lander Alloy
		/// copies, registered in <see cref="PrefabAliases"/>.</summary>
		internal static bool IsOrCopies(string prefabId, string baseId)
		{
			return prefabId == baseId || (PrefabAliases.TryGetBase(prefabId, out string b) && b == baseId);
		}

		internal const float FillFraction = 0.15f;
		internal const float OxygenMassFraction = 0.21f;
		internal const float ReserveOxygenKg = 590f;
		internal const float SupplyTemperature = 295f;
		internal static readonly Vector2I SandTile = new Vector2I(7, 2);
		private const string NitrogenId = "Nitrogen";
		private const string DrainerId = "BottleEmptierConduitGas";
		internal const float CanisterKg = 25f;
		internal const int OxygenCanisters = 6;
		internal const int NitrogenCanisters = 3;

		/// <summary>The last furnish's world and what it stocked, for the rigs; -1 before any.</summary>
		internal static int LastWorld = -1;
		internal static string LastLine = "";

		internal static void DeckStamped(DeckInfo deck)
		{
			if (deck == null || deck.Kind != DeckKind.Nose)
			{
				return;
			}
			var done = new List<string>();
			var missing = new List<string>();
			var seen = new HashSet<GameObject>();
			Element nitrogen = ElementLoader.FindElementByName(NitrogenId);
			for (int y = deck.Cells.yMin; y < deck.Cells.yMax; y++)
			{
				for (int x = deck.Cells.xMin; x < deck.Cells.xMax; x++)
				{
					int cell = Grid.XYToCell(x, y);
					GameObject go = Grid.IsValidCell(cell) ? Grid.Objects[cell, (int)ObjectLayer.Building] : null;
					if (go == null || !seen.Add(go))
					{
						continue;
					}
					Storage storage = go.GetComponent<Storage>();
					string id = go.PrefabID().Name;
					Filterable filter = NoseFurnish.IsOrCopies(id, GasFilterConfig.ID) ? go.GetComponent<Filterable>() : null;
					if (filter != null)
					{
						// The suit docks' branch: oxygen on to the docks, the rest to the reservoir. ElementFilter sorts on this tag (ElementFilter).
						filter.SelectedTag = SimHashes.Oxygen.CreateTag();
						done.Add("gas filter Oxygen");
					}
					TreeFilterable drains = NoseFurnish.IsOrCopies(id, DrainerId) ? go.GetComponent<TreeFilterable>() : null;
					if (drains != null)
					{
						// The drainer takes the canisters its checklist names (TreeFilterable; BottleEmptierConduitGasConfig,
						// :38): both gases to start, which the cabin chip may narrow to steer the reservoir's mix.
						var gases = new HashSet<Tag> { SimHashes.Oxygen.CreateTag() };
						if (nitrogen != null)
						{
							gases.Add(nitrogen.tag);
						}
						drains.UpdateFilters(gases);
						// Off at landing: an emptier's fetch is world-wide for
						// its tags (BottleEmptier), so on it carried the cabin's ten loose oxygen canisters to the
						// nose and on to the suit docks. Disabled it leaves Operational (BuildingEnabledButton.IsEnabled) and drops its
						// chore (BottleEmptier waitingfordelivery Exit CancelChore); the player turns it on.
						BuildingEnabledButton onOff = go.GetComponent<BuildingEnabledButton>();
						if (onOff != null)
						{
							onOff.IsEnabled = false;
						}
						done.Add("drainer " + gases.Count + " gas(es)" + (onOff != null ? " off" : " (no on/off)"));
					}
					if (storage == null)
					{
						continue;
					}
					if (NoseFurnish.IsOrCopies(id, GasReservoirConfig.ID))
					{
						// Provide the crew's oxygen reserve: three crew at 0.1 kg/s for three 600-second cycles
						// require 540 kg. Add 200 kg because the Canister Filler on this line fills first. Mod 3's
						// bridge routes the remaining oxygen to the cabin vent; see LanderHeFilter.cs.
						storage.AddGasChunk(SimHashes.Oxygen, Mathf.Min(ReserveOxygenKg, storage.capacityKg), SupplyTemperature, byte.MaxValue, 0, keep_zero_mass: false);
						done.Add("gas " + storage.MassStored().ToString("F1") + " kg");
					}
					else if (NoseFurnish.IsOrCopies(id, LiquidReservoirConfig.ID))
					{
						storage.AddLiquid(SimHashes.Water, storage.capacityKg * FillFraction, SupplyTemperature, byte.MaxValue, 0);
						done.Add("water " + storage.MassStored().ToString("F1") + " kg");
					}
					else if (NoseFurnish.IsOrCopies(id, WaterPurifierConfig.ID))
					{
						ManualDeliveryKG delivery = go.GetComponent<ManualDeliveryKG>();
						float kg = delivery == null ? 0f : delivery.capacity;
						if (kg > 0f)
						{
							storage.Store(Sand(kg, go), true);
						}
						done.Add("sieve sand " + kg.ToString("F0") + " kg");
					}
				}
			}

			int tileCell = Grid.XYToCell(deck.HatchX + SandTile.x, deck.RoomBottom + SandTile.y);
			GameObject tile = Grid.IsValidCell(tileCell) ? Grid.Objects[tileCell, (int)ObjectLayer.Building] : null;
			StorageTile.Instance smi = tile == null ? null : tile.GetSMI<StorageTile.Instance>();
			Storage tileStorage = tile == null ? null : tile.GetComponent<Storage>();
			if (smi != null && tileStorage != null)
			{
				float kg = tileStorage.capacityKg * FillFraction;
				tileStorage.Store(Sand(kg, tile), true);
				smi.SetTargetItem(SimHashes.Sand.CreateTag());
				done.Add("tile sand " + kg.ToString("F0") + " kg");
			}
			else
			{
				missing.Add("sand tile" + SandTile);
			}

			int canisters = LayCanisters(deck, nitrogen, out string floorNote);
			done.Add("canisters " + canisters + " x " + CanisterKg.ToString("F0") + " kg (" + floorNote + ")");

			LastWorld = deck.WorldId;
			LastLine = string.Join(", ", done.ToArray());
			Debug.Log("[Mod6RocketInteriors] NOSE-FURNISH world=" + deck.WorldId + " " + LastLine
				+ (missing.Count > 0 ? " missing=" + string.Join(",", missing.ToArray()) : ""));
			if (canisters == 0)
			{
				RetryCanisters(deck, nitrogen, 1);
			}
		}

		/// <summary>Retries while the nose's floor reads empty: 0.2 s apart, up to 5 s of game time.</summary>
		private const int CanisterRetries = 25;

		/// <summary>
		/// The furnish found no free floor once in nine landings with the same dll. The only zero path is an empty floor list (Canisters, the
		/// floor.Count test), and the floor test reads Grid.Solid, which a tile building sets only when the sim reports
		/// the cell's change (Game, after SimCellOccupier.OnSpawn's ReplaceAndDisplaceElement,
		/// SimCellOccupier). Why the floor was not yet solid at furnish time is not yet verified, so the canisters
		/// are laid again a little later, and each try prints the room and floor sizes it saw.
		/// </summary>
		private static void RetryCanisters(DeckInfo deck, Element nitrogen, int attempt)
		{
			GameScheduler.Instance.Schedule("Mod6RocketInteriors.NoseCanisters", 0.2f, _ =>
			{
				if (ClusterManager.Instance.GetWorld(deck.WorldId) == null)
				{
					return;
				}
				int laid = LayCanisters(deck, nitrogen, out string note);
				Debug.Log("[Mod6RocketInteriors] NOSE-CANISTERS world=" + deck.WorldId + " retry " + attempt + ": canisters "
					+ laid + " x " + CanisterKg.ToString("F0") + " kg (" + note + ")");
				if (laid > 0)
				{
					LastLine += ", retry " + attempt + " canisters " + laid;
				}
				else if (attempt < CanisterRetries)
				{
					RetryCanisters(deck, nitrogen, attempt + 1);
				}
			});
		}

		/// <summary>Both gases' canisters; <paramref name="floorNote"/> is what the floor test saw, for the log.</summary>
		private static int LayCanisters(DeckInfo deck, Element nitrogen, out string floorNote)
		{
			int seed = Grid.XYToCell(deck.HatchX, deck.RoomBottom + 1);
			floorNote = "room " + Room(deck).Count + " floor " + Floor(deck).Count + " seed solid "
				+ (Grid.IsValidCell(seed) && Grid.Solid[seed]);
			int canisters = Canisters(deck, SimHashes.Oxygen, OxygenCanisters, 0);
			if (nitrogen != null)
			{
				canisters += Canisters(deck, nitrogen.id, NitrogenCanisters, canisters);
			}
			return canisters;
		}

		/// <summary>
		/// Lays <paramref name="count"/> canisters of a gas on the nose room's free floor, one to a cell, left to right
		/// and bottom up from the <paramref name="skip"/>th free cell (a free cell: in the room, off the shaft column,
		/// standing on solid, holding no building), stacking round the cells again if there are fewer. Returns how many
		/// were laid.
		/// </summary>
		private static int Canisters(DeckInfo deck, SimHashes gas, int count, int skip)
		{
			List<int> floor = Floor(deck);
			Element element = ElementLoader.FindElementByHash(gas);
			if (floor.Count == 0 || element == null || element.substance == null)
			{
				return 0;
			}
			for (int i = 0; i < count; i++)
			{
				Vector3 at = Grid.CellToPosCBC(floor[(skip + i) % floor.Count], Grid.SceneLayer.Ore);
				element.substance.SpawnResource(at, CanisterKg, SupplyTemperature, byte.MaxValue, 0, prevent_merge: true);
			}
			return count;
		}

		/// <summary>The room's free floor cells, bottom row first, left to right (see <see cref="Canisters"/>).</summary>
		private static List<int> Floor(DeckInfo deck)
		{
			var floor = new List<int>();
			foreach (int cell in Room(deck))
			{
				int below = Grid.CellBelow(cell);
				if (Grid.CellColumn(cell) != deck.HatchX && Grid.IsValidCell(below) && Grid.Solid[below]
					&& Grid.Objects[cell, (int)ObjectLayer.Building] == null)
				{
					floor.Add(cell);
				}
			}
			floor.Sort((a, b) => Grid.CellRow(a) != Grid.CellRow(b) ? Grid.CellRow(a) - Grid.CellRow(b)
				: Grid.CellColumn(a) - Grid.CellColumn(b));
			return floor;
		}

		/// <summary>
		/// The nose room's open cells: a flood through non-solid cells inside the deck from the cell above the floor
		/// hatch. The hull-wide deck rows also hold the shoulders beyond the cone's sloped walls (tips4: canisters at
		/// (261,49), (276,49), (262,50)), which the walls cut off from the room.
		/// </summary>
		private static List<int> Room(DeckInfo deck)
		{
			var room = new List<int>();
			int seed = Grid.XYToCell(deck.HatchX, deck.RoomBottom + 1);
			if (!Grid.IsValidCell(seed) || Grid.Solid[seed])
			{
				return room;
			}
			var seen = new HashSet<int> { seed };
			var queue = new Queue<int>();
			queue.Enqueue(seed);
			while (queue.Count > 0)
			{
				int cell = queue.Dequeue();
				room.Add(cell);
				foreach (int next in new[] { Grid.CellLeft(cell), Grid.CellRight(cell), Grid.CellAbove(cell), Grid.CellBelow(cell) })
				{
					if (Grid.IsValidCell(next) && !Grid.Solid[next] && deck.Cells.Contains(new Vector2Int(Grid.CellColumn(next), Grid.CellRow(next))) && seen.Add(next))
					{
						queue.Enqueue(next);
					}
				}
			}
			return room;
		}

		private static GameObject Sand(float kg, GameObject at)
		{
			return ElementLoader.FindElementByHash(SimHashes.Sand).substance.SpawnResource(at.transform.GetPosition(), kg,
				SupplyTemperature, byte.MaxValue, 0);
		}
	}
}
