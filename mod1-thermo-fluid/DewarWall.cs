using STRINGS;
using TUNING;
using UnityEngine;

namespace Mod1ThermoFluid
{
    /// <summary>
    /// The Dewar Wall forms a sealed cryogenic store using ordinary liquid cells. It needs no
    /// component, tick or power. Insulator sets the wall's insulation from ThermalConductivity on spawn
    /// and restores it on cleanup. Zero conductivity makes the minimum pair conductance zero,
    /// preventing heat transfer across the wall. Pumps keep their normal self-heating. Incoming liquid,
    /// interior pipes and buildings can still warm the store; boil-off remains inside as gas with mass
    /// and latent heat conserved. The tile uses Steel and Insulite and is unlocked alongside the stock
    /// Insulated Tile.
    /// </summary>
    public class DewarWallConfig : IBuildingConfig
    {
        public const string Id = "Mod1DewarWall";

        /// <summary>: the Insulated Tile's node (the game's Database/Techs).</summary>
        internal const string TechId = "TemperatureModulation";

        private const string LogPrefix = "[Mod1ThermoFluid] DewarWall: ";

        internal static void Install()
        {
            string prefix = "STRINGS.BUILDINGS.PREFABS." + Id.ToUpperInvariant() + ".";
            Strings.Add(prefix + "NAME", UI.FormatAsLink("Dewar Wall", Id));
            Strings.Add(prefix + "DESC",
                "A steel shell around a vacuum jacket packed with Insulite. Build a sealed room of it "
                + "and the room keeps its cold.");
            Strings.Add(prefix + "EFFECT",
                "Conducts no heat at all, to or from anything on either side. A store walled in it "
                + "loses cold only through what is inside: the liquid's own temperature as it arrives, "
                + "pipes that run through it, and buildings inside it, including the heat a pump makes "
                + "while it runs. Liquid that boils stays inside as gas.");
            ModUtil.AddBuildingToPlanScreen(new HashedString("Base"), Id,
                TUNING.BUILDINGS.PlanSubcategoryName.tiles.ToString(), InsulationTileConfig.ID);
            OniFramework.GameEvents.DbInitialized += OnDbInitialized;
        }

        private static void OnDbInitialized()
        {
            Tech tech = Db.Get().Techs.TryGet(TechId);
            if (tech == null)
            {
                Debug.LogWarning(LogPrefix + "no tech " + TechId + "; the wall stays buildable from the start");
                return;
            }
            if (!tech.unlockedItemIDs.Contains(Id))
            {
                tech.unlockedItemIDs.Add(Id);
            }
        }

        public override BuildingDef CreateBuildingDef()
        {
            // The wall costs 100 kg of Steel and 100 kg of Insulite, making it more expensive than
            // an Insulated Tile. It currently uses the Insulated Tile atlas.
            BuildingDef def = BuildingTemplates.CreateBuildingDef(Id, 1, 1, "floor_insulated_kanim", 30, 60f,
                new float[] { 100f, 100f },
                new string[] { SimHashes.Steel.ToString(), SimHashes.SuperInsulator.ToString() },
                1600f, BuildLocationRule.Tile, noise: NOISE_POLLUTION.NONE,
                decor: TUNING.BUILDINGS.DECOR.PENALTY.TIER0);
            BuildingTemplates.CreateFoundationTileDef(def);
            // (design choice): 0 stops conduction outright, where the Insulated Tile's 0.01
            // only slows it (InsulationTileConfig.cs).
            def.ThermalConductivity = 0f;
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
    }
}
