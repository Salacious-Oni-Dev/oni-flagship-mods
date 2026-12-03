using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace Mod3DynamicPlanet
{
	/// <summary>
	/// Allow Storage Tiles to hold non-perishable food, including Field Ration, forage, Pemmican and
	/// Fruitcake, while continuing to reject gases and liquids. Store the lander's rations in its
	/// mess-hall Storage Tile.
	///
	/// Both filter registration and resource discovery must change. Storage.storageFilters contains
	/// category tags, and TreeFilterable retains an accepted item only when DiscoveredResources lists
	/// it under one of those categories. Adding Edible directly would also admit perishable food.
	/// Instead, add Category and file every non-perishable food discovered under Edible into it
	/// through DiscoveredResources.DiscoverCategory. Populate the category again from Edible when
	/// DiscoveredResources spawns so existing saves gain the same entries.
	/// </summary>
	internal static class StorageTileFood
	{
		internal static readonly Tag Category = new Tag("Mod3NonPerishableFood");

		private static readonly System.Action<DiscoveredResources, Tag, Tag> discoverCategory =
			AccessTools.MethodDelegate<System.Action<DiscoveredResources, Tag, Tag>>(
				AccessTools.Method(typeof(DiscoveredResources), "DiscoverCategory"));

		internal static void Install(Harmony harmony)
		{
			Strings.Add("STRINGS.MISC.TAGS." + Category.Name.ToUpperInvariant(), "Non-Perishable Food");
			// Handles BuildingConfigEvents TemplateConfigured. Previously used ConfigureBuildingTemplate postfix.
			OniFramework.BuildingConfigEvents.For(StorageTileConfig.ID).TemplateConfigured += (go, def) => TilePostfix(go);
			// step: declared in the patch table under Klei's id for this mod; was harmony.Patch.
			OniFramework.PatchTable.Declare(harmony.Id, typeof(DiscoveredResources), "DiscoverCategory", null, OniFramework.PatchKind.Postfix,
				typeof(StorageTileFood), nameof(DiscoverPostfix));
			OniFramework.PatchTable.Declare(harmony.Id, typeof(DiscoveredResources), "OnSpawn", null, OniFramework.PatchKind.Postfix,
				typeof(StorageTileFood), nameof(SpawnPostfix));
		}

		internal static bool NonPerishable(Tag item)
		{
			EdiblesManager.FoodInfo info = EdiblesManager.GetFoodInfo(item.Name);
			return info != null && !info.CanRot;
		}

		private static void TilePostfix(GameObject go)
		{
			Storage storage = go.GetComponent<Storage>();
			if (storage != null && !storage.storageFilters.Contains(Category))
			{
				storage.storageFilters = new List<Tag>(storage.storageFilters) { Category };
			}
		}

		private static void DiscoverPostfix(DiscoveredResources __instance, Tag category_tag, Tag item_tag)
		{
			if (category_tag == GameTags.Edible && NonPerishable(item_tag))
			{
				discoverCategory(__instance, Category, item_tag);
			}
		}

		private static void SpawnPostfix(DiscoveredResources __instance)
		{
			foreach (Tag food in new List<Tag>(__instance.GetDiscoveredResourcesFromTag(GameTags.Edible)))
			{
				if (NonPerishable(food))
				{
					discoverCategory(__instance, Category, food);
				}
			}
		}
	}
}
