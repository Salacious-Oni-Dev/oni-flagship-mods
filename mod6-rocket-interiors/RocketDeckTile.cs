using TUNING;
using UnityEngine;

namespace Mod6RocketInteriors
{
	/// <summary>
	/// The floor between two decks: <c>RocketWallTileConfig</c> copied with a new id. The copy exists for
	/// one reason. <c>PlaceInteriorTemplate</c> draws the interior's zone from the positions of every tile
	/// whose id is exactly "RocketWallTile", sorted by angle around the middle (WorldContainer),
	/// so an inner floor made of RocketWallTile would fold that outline inward. Only the hull's outer ring
	/// is RocketWallTile; every floor, chamber wall and cap inside it is this.
	/// </summary>
	public class RocketDeckTileConfig : IBuildingConfig
	{
		public const string Id = "Mod6RocketDeckTile";

		internal static void Install()
		{
			string prefix = "STRINGS.BUILDINGS.PREFABS." + Id.ToUpperInvariant() + ".";
			Strings.Add(prefix + "NAME", "Deck Plating");
			Strings.Add(prefix + "DESC", "The floor between two of a rocket's decks.");
			Strings.Add(prefix + "EFFECT", "Part of the rocket's structure.");
		}

		public override string[] GetRequiredDlcIds()
		{
			return DlcManager.EXPANSION1;
		}

		public override BuildingDef CreateBuildingDef()
		{
			BuildingDef def = BuildingTemplates.CreateBuildingDef(Id, 1, 1, "floor_rocket_kanim", 1000, 60f,
				BUILDINGS.CONSTRUCTION_MASS_KG.TIER2, new[] { SimHashes.Steel.ToString() }, 800f, BuildLocationRule.Tile,
				noise: NOISE_POLLUTION.NONE, decor: BUILDINGS.DECOR.BONUS.TIER0);
			def.DebugOnly = true;
			// Insulated: the Insulator below sets each plating cell to this, and 0 stops conduction outright
			// (custom SimDLL simulation implementation). Every deck's plating, not only the fuel room's ( choice).
			def.ThermalConductivity = 0f;
			BuildingTemplates.CreateFoundationTileDef(def);
			def.Floodable = false;
			def.Entombable = false;
			def.Overheatable = false;
			def.UseStructureTemperature = false;
			def.Replaceable = false;
			def.Invincible = true;
			def.AudioCategory = "Metal";
			def.AudioSize = "small";
			def.BaseTimeUntilRepair = -1f;
			def.SceneLayer = Grid.SceneLayer.TileMain;
			def.isKAnimTile = true;
			def.BlockTileAtlas = Assets.GetTextureAtlas("tiles_rocket_wall_int");
			def.BlockTilePlaceAtlas = Assets.GetTextureAtlas("tiles_rocket_wall_int_place");
			def.BlockTileMaterial = Assets.GetMaterial("tiles_solid");
			def.DecorBlockTileInfo = Assets.GetBlockTileDecorInfo("tiles_rocket_wall_ext_decor_info");
			def.DecorPlaceBlockTileInfo = Assets.GetBlockTileDecorInfo("tiles_rocket_wall_ext_place_decor_info");
			def.ConstructionOffsetFilter = BuildingDef.ConstructionOffsetFilter_OneDown;
			def.ShowInBuildMenu = false;
			return def;
		}

		public override void ConfigureBuildingTemplate(GameObject go, Tag prefab_tag)
		{
			GeneratedBuildings.MakeBuildingAlwaysOperational(go);
			BuildingConfigManager.Instance.IgnoreDefaultKComponent(typeof(RequiresFoundation), prefab_tag);
			SimCellOccupier occupier = go.AddOrGet<SimCellOccupier>();
			occupier.strengthMultiplier = 10f;
			occupier.notifyOnMelt = true;
			go.AddOrGet<TileTemperature>();
			go.AddOrGet<Insulator>();
			// The hull's own connector id, so plating and hull wall draw as one surface.
			go.AddOrGet<KAnimGridTileVisualizer>().blockTileConnectorID = RocketWallTileConfig.BlockTileConnectorID;
			go.AddOrGet<BuildingHP>().destroyOnDamaged = true;
		}

		public override void DoPostConfigureComplete(GameObject go)
		{
			GeneratedBuildings.RemoveLoopingSounds(go);
			KPrefabID id = go.GetComponent<KPrefabID>();
			id.AddTag(GameTags.Bunker);
			id.AddTag(GameTags.FloorTiles);
			// Lets the player build against plating as against hull (BuildingDef).
			id.AddTag(GameTags.RocketEnvelopeTile);
			id.AddTag(GameTags.NoRocketRefund);
			go.GetComponent<Deconstructable>().allowDeconstruction = false;
			// Redraws the painted exterior when a deck stamps, loads or is cleared (ExteriorArt).
			go.AddOrGet<ExteriorArtAnchor>();
		}

		public override void DoPostConfigureUnderConstruction(GameObject go)
		{
			base.DoPostConfigureUnderConstruction(go);
			go.AddOrGet<KAnimGridTileVisualizer>();
		}
	}
}
