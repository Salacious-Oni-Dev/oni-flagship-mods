using TUNING;
using UnityEngine;

namespace Mod6RocketInteriors
{
	/// <summary>
	/// Exterior tiles remain solid but draw no visible tile art. A clear texture copied from the
	/// vanilla atlas preserves the entries BlockTileRenderer requires, while null decor information
	/// suppresses tile tops. ExteriorArt draws the module behind these cells. OwnerExterior stamps the
	/// tiles; they are absent from the build menu.
	/// </summary>
	internal static class OwnerTileArt
	{
		internal static BuildingDef Def(string id, string anim, string atlas, string decor, string decorPlace)
		{
			BuildingDef def = BuildingTemplates.CreateBuildingDef(id, 1, 1, anim, 1000, 60f,
				BUILDINGS.CONSTRUCTION_MASS_KG.TIER2, new[] { SimHashes.Steel.ToString() }, 800f, BuildLocationRule.Tile,
				noise: NOISE_POLLUTION.NONE, decor: BUILDINGS.DECOR.BONUS.TIER0);
			def.DebugOnly = true;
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
			def.BlockTileAtlas = Blank(atlas);
			def.BlockTilePlaceAtlas = Assets.GetTextureAtlas(atlas + "_place");
			def.BlockTileMaterial = Assets.GetMaterial("tiles_solid");
			def.DecorBlockTileInfo = null;
			def.DecorPlaceBlockTileInfo = Assets.GetBlockTileDecorInfo(decorPlace);
			def.ConstructionOffsetFilter = BuildingDef.ConstructionOffsetFilter_OneDown;
			def.ShowInBuildMenu = false;
			return def;
		}

		/// <summary>The vanilla atlas's layout (items, scale, padding, tile size) on a clear texture: every variant the
		/// renderer picks samples transparent pixels. A missing vanilla atlas is returned as is.</summary>
		internal static TextureAtlas Blank(string vanilla)
		{
			TextureAtlas baseAtlas = Assets.GetTextureAtlas(vanilla);
			if (baseAtlas == null || baseAtlas.texture == null)
			{
				return baseAtlas;
			}
			var texture = new Texture2D(4, 4, TextureFormat.RGBA32, false);
			var clear = new Color32[16];
			texture.SetPixels32(clear);
			texture.Apply(false, true);
			texture.name = vanilla + "_mod6_blank";
			TextureAtlas atlas = ScriptableObject.CreateInstance<TextureAtlas>();
			atlas.name = texture.name;
			atlas.texture = texture;
			atlas.items = baseAtlas.items;
			atlas.scaleFactor = baseAtlas.scaleFactor;
			atlas.mipPaddingPixels = baseAtlas.mipPaddingPixels;
			atlas.tileDimension = baseAtlas.tileDimension;
			return atlas;
		}

		internal static void Configure(GameObject go, Tag prefab_tag, string connector)
		{
			GeneratedBuildings.MakeBuildingAlwaysOperational(go);
			BuildingConfigManager.Instance.IgnoreDefaultKComponent(typeof(RequiresFoundation), prefab_tag);
			SimCellOccupier occupier = go.AddOrGet<SimCellOccupier>();
			occupier.strengthMultiplier = 10f;
			occupier.notifyOnMelt = true;
			go.AddOrGet<TileTemperature>();
			go.AddOrGet<KAnimGridTileVisualizer>().blockTileConnectorID = Hash.SDBMLower(connector);
			go.AddOrGet<BuildingHP>().destroyOnDamaged = true;
		}

		internal static void PostConfigure(GameObject go)
		{
			GeneratedBuildings.RemoveLoopingSounds(go);
			KPrefabID id = go.GetComponent<KPrefabID>();
			id.AddTag(GameTags.Bunker);
			id.AddTag(GameTags.NoRocketRefund);
			go.GetComponent<Deconstructable>().allowDeconstruction = false;
		}

		internal static void Strings(string id, string name, string desc)
		{
			string prefix = "STRINGS.BUILDINGS.PREFABS." + id.ToUpperInvariant() + ".";
			global::Strings.Add(prefix + "NAME", name);
			global::Strings.Add(prefix + "DESC", desc);
			global::Strings.Add(prefix + "EFFECT", "Part of the rocket's outer shell. It does nothing.");
		}
	}

	public class NoseFairingTileConfig : IBuildingConfig
	{
		public const string Id = "Mod6NoseFairingTile";

		internal static void Install()
		{
			OwnerTileArt.Strings(Id, "Nose Fairing", "The streamlined shell over a rocket's nose.");
		}

		public override string[] GetRequiredDlcIds()
		{
			return DlcManager.EXPANSION1;
		}

		public override BuildingDef CreateBuildingDef()
		{
			return OwnerTileArt.Def(Id, "floor_mesh_kanim", "tiles_mesh", "tiles_mesh_tops_decor_info",
				"tiles_mesh_tops_decor_place_info");
		}

		public override void ConfigureBuildingTemplate(GameObject go, Tag prefab_tag)
		{
			OwnerTileArt.Configure(go, prefab_tag, "tiles_mod6_fairing_tops");
		}

		public override void DoPostConfigureComplete(GameObject go)
		{
			OwnerTileArt.PostConfigure(go);
		}

		public override void DoPostConfigureUnderConstruction(GameObject go)
		{
			base.DoPostConfigureUnderConstruction(go);
			go.AddOrGet<KAnimGridTileVisualizer>();
		}
	}

	public class ThrusterTileConfig : IBuildingConfig
	{
		public const string Id = "Mod6ThrusterTile";

		internal static void Install()
		{
			OwnerTileArt.Strings(Id, "Thruster Housing", "The plating around a rocket's thrusters. They do not fire.");
		}

		public override string[] GetRequiredDlcIds()
		{
			return DlcManager.EXPANSION1;
		}

		public override BuildingDef CreateBuildingDef()
		{
			return OwnerTileArt.Def(Id, "floor_insulated_kanim", "tiles_insulated", "tiles_solid_tops_info",
				"tiles_solid_tops_place_info");
		}

		public override void ConfigureBuildingTemplate(GameObject go, Tag prefab_tag)
		{
			OwnerTileArt.Configure(go, prefab_tag, "tiles_mod6_thruster_tops");
		}

		public override void DoPostConfigureComplete(GameObject go)
		{
			OwnerTileArt.PostConfigure(go);
		}

		public override void DoPostConfigureUnderConstruction(GameObject go)
		{
			base.DoPostConfigureUnderConstruction(go);
			go.AddOrGet<KAnimGridTileVisualizer>();
		}
	}
}
