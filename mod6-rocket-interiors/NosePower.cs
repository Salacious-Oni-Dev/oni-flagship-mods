using System.Collections.Generic;
using HarmonyLib;
using KSerialization;
using OniFramework;
using UnityEngine;

namespace Mod6RocketInteriors
{
	/// <summary>
	/// On a craft: whether its nose battery has had the landing charge. Serialized with the craft, so a nose
	/// rebuilt later stamps a new battery that starts empty, as any battery the player builds.
	/// </summary>
	[SerializationConfig(MemberSerialization.OptIn)]
	public sealed class NoseBatteryCharge : KMonoBehaviour
	{
		[Serialize]
		public bool Filled;
	}

	/// <summary>
	/// The nose fixtures include a 40000 J Large Battery and a 10000 J small Battery connected to the
	/// shaft wire. Fill both when the deck is stamped. Set stored joules directly because
	/// Battery.AddEnergy also counts the amount as charging power for the current tick.
	/// </summary>
	internal static class NosePower
	{
		/// <summary>The last fill's world and joules, for the deck rig; -1 before any.</summary>
		internal static int LastFilledWorld = -1;
		internal static float LastFilledJoules = -1f;

		private static readonly AccessTools.FieldRef<Battery, float> Joules =
			AccessTools.FieldRefAccess<Battery, float>("joulesAvailable");

		/// <summary>RocketInteriors.OnDeckStamped: fill the craft's Large Battery (and the small one beside it) in the deck
		/// that holds it, once per craft. Mod6: both stand in the left bay under
		/// the habitat (RocketInteriors.BayFurnish, part of the first deck below), no longer in the nose.</summary>
		internal static void DeckStamped(DeckInfo deck)
		{
			if (deck == null || deck.Module == null || deck.Module.CraftInterface == null)
			{
				return;
			}
			Battery battery = BatteryIn(deck);
			if (battery == null && deck.Kind != DeckKind.Nose)
			{
				return;
			}
			NoseBatteryCharge charge = deck.Module.CraftInterface.GetComponent<NoseBatteryCharge>();
			if (battery == null || charge == null)
			{
				Debug.Log("[Mod6RocketInteriors] NOSE-BATTERY world=" + deck.WorldId + " "
					+ (battery == null ? "no battery in the deck" : "no NoseBatteryCharge on the craft"));
				return;
			}
			if (charge.Filled)
			{
				Debug.Log("[Mod6RocketInteriors] NOSE-BATTERY world=" + deck.WorldId + " restamped, starts at "
					+ battery.JoulesAvailable.ToString("F0") + " J (the landing charge was given once)");
				return;
			}
			Joules(battery) = battery.Capacity;
			Battery small = BatteryIn(deck, BatteryConfig.ID);
			if (small != null)
			{
				Joules(small) = small.Capacity;
			}
			charge.Filled = true;
			LastFilledWorld = deck.WorldId;
			LastFilledJoules = battery.JoulesAvailable;
			Debug.Log("[Mod6RocketInteriors] NOSE-BATTERY world=" + deck.WorldId + " filled "
				+ battery.JoulesAvailable.ToString("F0") + "/" + battery.Capacity.ToString("F0") + " J at landing; small "
				+ (small == null ? "none in the deck" : small.JoulesAvailable.ToString("F0") + "/" + small.Capacity.ToString("F0") + " J"));
		}

		/// <summary>The first Large Battery in a deck's cells, or null.</summary>
		internal static Battery BatteryIn(DeckInfo deck)
		{
			return BatteryIn(deck, BatteryMediumConfig.ID);
		}

		/// <summary>The first battery of a prefab (or its copy) in any of the decks, or null: the bays under the habitat
		/// since 0.4.87, the nose before.</summary>
		internal static Battery BatteryIn(IEnumerable<DeckInfo> decks, string prefabId = BatteryMediumConfig.ID)
		{
			foreach (DeckInfo d in decks)
			{
				Battery b = BatteryIn(d, prefabId);
				if (b != null)
				{
					return b;
				}
			}
			return null;
		}

		/// <summary>
		/// Mod6: the nose's two
		/// batteries leave the nose and stand in the left bay under the habitat, same prefab ids and element, with a
		/// Conductive Wire lead along the bay floor to the shaft. Bay row 0 is the bay's floor row; the Large Battery (2 x 2) takes X -3..-2, the small one
		/// (1 x 2) X -5, each port at its origin cell (BaseBatteryConfig, no offset). X -1 stays clear beside the ladder.
		/// </summary>
		internal static List<DeckFixture> MoveBatteriesToBay(List<DeckFixture> noseFurnish)
		{
			// By name: the ids are Mod 3's lander copies (Mod3LanderBattery...), whose aliases are not registered yet at load.
			DeckFixture large = noseFurnish.Find(f => f.PrefabId.EndsWith(BatteryMediumConfig.ID));
			DeckFixture small = noseFurnish.Find(f => f.PrefabId.EndsWith(BatteryConfig.ID));
			DeckFixture wire = noseFurnish.Find(f => f.PrefabId.EndsWith(WireRefinedConfig.ID));
			RocketInteriors.BayFurnish.Clear();
			if (large == null || small == null || wire == null)
			{
				Debug.Log("[Mod6RocketInteriors] BAY-POWER nose furnish lacks " + (large == null ? "BatteryMedium " : "")
					+ (small == null ? "Battery " : "") + (wire == null ? "WireRefined" : "") + ": batteries stay in the nose");
				return noseFurnish;
			}
			var kept = noseFurnish.FindAll(f => f != large && f != small);
			RocketInteriors.BayFurnish.Add(new DeckFixture { PrefabId = large.PrefabId, X = -3, Y = 0, Element = large.Element });
			RocketInteriors.BayFurnish.Add(new DeckFixture { PrefabId = small.PrefabId, X = -5, Y = 0, Element = small.Element });
			// Mod6 ( "Code places it (Recommended)", RTG design ): the welded RTG Dock, which lands
			// with its cell (RtgGenerator.StartsLoaded), stands at the bay's outer end, X -7..-6 (2 x 2, its power port at its
			// origin cell, RtgHolders.Def), beside the batteries it charges. The nose has had no free 2 x 2 since the batteries'
			// old room moved here; X -8 is the hull wall. The lead now starts under it.
			RocketInteriors.BayFurnish.Add(new DeckFixture { PrefabId = RtgDockConfig.Id, X = -7, Y = 0, Element = large.Element });
			const int L = (int)UtilityConnections.Left, R = (int)UtilityConnections.Right;
			for (int x = -7; x <= -1; x++)
			{
				RocketInteriors.BayFurnish.Add(new DeckFixture { PrefabId = wire.PrefabId, X = x, Y = 0, Element = wire.Element,
					Connections = x == -7 ? R : L | R });
			}
			Debug.Log("[Mod6RocketInteriors] BAY-POWER " + large.PrefabId + " and " + small.PrefabId + " move from the nose to the left bay, "
				+ RtgDockConfig.Id + " beside them; " + RocketInteriors.BayFurnish.Count + " bay fixtures");
			return kept;
		}

		/// <summary>The first battery of a prefab (or its Lander Alloy copy) in a deck's cells, or null.</summary>
		internal static Battery BatteryIn(DeckInfo deck, string prefabId)
		{
			for (int y = deck.Cells.yMin; y < deck.Cells.yMax; y++)
			{
				for (int x = deck.Cells.xMin; x < deck.Cells.xMax; x++)
				{
					int cell = Grid.XYToCell(x, y);
					GameObject go = Grid.IsValidCell(cell) ? Grid.Objects[cell, (int)ObjectLayer.Building] : null;
					if (go != null && NoseFurnish.IsOrCopies(go.PrefabID().Name, prefabId))
					{
						return go.GetComponent<Battery>();
					}
				}
			}
			return null;
		}
	}

	// Handles RocketInteriors.ClustercraftPrefabCreated, was a
	// ClustercraftConfig.CreatePrefab postfix.
	internal static class ClustercraftConfig_CreatePrefab_NoseCharge
	{
		internal static void Hook() => RocketInteriors.ClustercraftPrefabCreated += Run;

		private static void Run(GameObject __result)
		{
			if (__result != null)
			{
				__result.AddOrGet<NoseBatteryCharge>();
			}
		}
	}
}
