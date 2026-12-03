using STRINGS;
using TUNING;
using UnityEngine;

namespace Mod3DynamicPlanet
{
	/// <summary>
	/// A prefab shell panel for the Mars habitat's roof, walls and floor.
	/// Plain Tiles conduct too much heat for a 120 W heater to maintain a warm room against the Martian
	/// atmosphere. Stock Insulated Tiles take 30 s and 400 kg each to build and still conduct some heat.
	/// The Hab Panel uses the Tile's 3 s build time and 200 kg mass with zero thermal conductivity.
	/// The simulation stores insulation byte zero, so both cell-pair and building-cell conductance are
	/// zero. Heat cannot cross the panel; no energy is removed. Stock Insulated Tiles are unchanged.
	/// Stationeers also gives its ordinary walls no atmospheric heat-transfer path. Its wall build time
	/// and mass are prefab properties, so the panel uses ONI's Tile values rather than assuming a match.
	/// </summary>
	public class HabPanelConfig : IBuildingConfig
	{
		internal const string Id = "Mod3HabPanel";

		/// <summary>Insulation byte 0: see the class summary.</summary>
		internal const float Conductivity = 0f;

		public override BuildingDef CreateBuildingDef()
		{
			BuildingDef def = BuildingTemplates.CreateBuildingDef(Id, 1, 1, "floor_insulated_kanim", 30, 3f,
				TUNING.BUILDINGS.CONSTRUCTION_MASS_KG.TIER3, MATERIALS.RAW_MINERALS, 1600f, BuildLocationRule.Tile,
				noise: NOISE_POLLUTION.NONE, decor: TUNING.BUILDINGS.DECOR.PENALTY.TIER0);
			BuildingTemplates.CreateFoundationTileDef(def);
			def.ThermalConductivity = Conductivity;
			def.Floodable = false;
			def.Overheatable = false;
			def.Entombable = false;
			def.UseStructureTemperature = false;
			def.AudioCategory = "Metal";
			def.AudioSize = "small";
			def.BaseTimeUntilRepair = -1f;
			def.SceneLayer = Grid.SceneLayer.TileMain;
			def.isKAnimTile = true;
			def.BlockTileAtlas = Assets.GetTextureAtlas("tiles_insulated");
			def.BlockTilePlaceAtlas = Assets.GetTextureAtlas("tiles_insulated_place");
			def.BlockTileMaterial = Assets.GetMaterial("tiles_solid");
			def.DecorBlockTileInfo = Assets.GetBlockTileDecorInfo("tiles_solid_tops_info");
			def.DecorPlaceBlockTileInfo = Assets.GetBlockTileDecorInfo("tiles_solid_tops_place_info");
			def.AddSearchTerms(SEARCH_TERMS.TILE);
			return def;
		}

		public override void ConfigureBuildingTemplate(GameObject go, Tag prefab_tag)
		{
			GeneratedBuildings.MakeBuildingAlwaysOperational(go);
			BuildingConfigManager.Instance.IgnoreDefaultKComponent(typeof(RequiresFoundation), prefab_tag);
			SimCellOccupier occupier = go.AddOrGet<SimCellOccupier>();
			occupier.doReplaceElement = true;
			occupier.notifyOnMelt = true;
			go.AddOrGet<Insulator>();
			go.AddOrGet<TileTemperature>();
			go.AddOrGet<KAnimGridTileVisualizer>().blockTileConnectorID = TileConfig.BlockTileConnectorID;
			go.AddOrGet<BuildingHP>().destroyOnDamaged = true;
		}

		public override void DoPostConfigureComplete(GameObject go)
		{
			go.GetComponent<KPrefabID>().AddTag(GameTags.FloorTiles);
		}

		public override void DoPostConfigureUnderConstruction(GameObject go)
		{
			base.DoPostConfigureUnderConstruction(go);
			go.AddOrGet<KAnimGridTileVisualizer>();
		}

		/// <summary>Strings and the build menu; called from Mod 3's OnLoad.</summary>
		internal static void Install()
		{
			string prefix = "STRINGS.BUILDINGS.PREFABS." + Id.ToUpperInvariant() + ".";
			Strings.Add(prefix + "NAME", "Hab Panel");
			Strings.Add(prefix + "DESC", "A prefab shell panel from the hab kit, sealed and fully insulated.");
			Strings.Add(prefix + "EFFECT",
				"Builds as fast as a Tile from one carry of the kit's alloy. No heat crosses it, so a room walled, roofed and "
				+ "floored with it keeps the heat it has; heat leaves only through its doors.");
			ModUtil.AddBuildingToPlanScreen(new HashedString("Base"), Id);
		}
	}
}
