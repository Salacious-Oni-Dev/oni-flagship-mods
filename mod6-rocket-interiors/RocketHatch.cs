using TUNING;
using UnityEngine;

namespace Mod6RocketInteriors
{
	/// <summary>
	/// The Rocket Hatch is a one-cell horizontal Mechanized Airlock based on PressureDoorConfig. It
	/// occupies the ladder column in a deck floor or ceiling. The existing 1x2 airlock art overhangs
	/// the cell.
	///
	/// The deck composer places each hatch, which has no build-menu entry and cannot be deconstructed
	/// separately from its module. One hatch separates each deck boundary; crew beyond the habitat are
	/// already suited. Opening and closing draw 120 W, and unpowered operation runs at 0.65 times
	/// normal speed. Mod 5 exposes the same Logic interface as other doors.
	///
	/// Door marks the rotated door cell as FakeFloor, allowing duplicants to stand on a closed hatch.
	/// With a ladder below, the hatch becomes a Floor navigation cell that duplicants can climb
	/// through.
	/// </summary>
	public class RocketHatchConfig : IBuildingConfig
	{
		public const string Id = "Mod6RocketHatch";

		internal static void Install()
		{
			string prefix = "STRINGS.BUILDINGS.PREFABS." + Id.ToUpperInvariant() + ".";
			Strings.Add(prefix + "NAME", "Rocket Hatch");
			Strings.Add(prefix + "DESC", "A sealing hatch between two of a rocket's decks.");
			Strings.Add(prefix + "EFFECT",
				"A horizontal airlock in a deck's floor or ceiling. Duplicants climb through it; gas does not, "
				+ "while it is shut. The habitat's floor and roof are two-hatch airlocks; past them one hatch seals each deck boundary.");
		}

		public override string[] GetRequiredDlcIds()
		{
			return DlcManager.EXPANSION1;
		}

		public override BuildingDef CreateBuildingDef()
		{
			BuildingDef def = BuildingTemplates.CreateBuildingDef(Id, 1, 1, "door_external_kanim", 30, 60f,
				BUILDINGS.CONSTRUCTION_MASS_KG.TIER4, MATERIALS.ALL_METALS, 1600f, BuildLocationRule.Tile,
				noise: NOISE_POLLUTION.NONE, decor: BUILDINGS.DECOR.PENALTY.TIER1, temperature_modification_mass_scale: 1f);
			def.Overheatable = false;
			def.RequiresPowerInput = true;
			def.EnergyConsumptionWhenActive = 120f;
			def.Floodable = false;
			def.Entombable = false;
			def.IsFoundation = true;
			def.ViewMode = OverlayModes.Power.ID;
			def.TileLayer = ObjectLayer.FoundationTile;
			def.AudioCategory = "Metal";
			def.PermittedRotations = PermittedRotations.R90;
			def.SceneLayer = Grid.SceneLayer.TileMain;
			def.ForegroundLayer = Grid.SceneLayer.InteriorWall;
			def.LogicInputPorts = DoorConfig.CreateSingleInputPortList(new CellOffset(0, 0));
			def.ShowInBuildMenu = false;
			def.Invincible = true;
			def.Replaceable = false;
			return def;
		}

		public override void DoPostConfigureComplete(GameObject go)
		{
			Door door = go.AddOrGet<Door>();
			door.hasComplexUserControls = true;
			door.unpoweredAnimSpeed = 0.65f;
			door.poweredAnimSpeed = 5f;
			door.doorClosingSoundEventName = "MechanizedAirlock_closing";
			door.doorOpeningSoundEventName = "MechanizedAirlock_opening";
			go.AddOrGet<ZoneTile>();
			go.AddOrGet<AccessControl>();
			go.AddOrGet<KBoxCollider2D>();
			Prioritizable.AddRef(go);
			go.AddOrGet<CopyBuildingSettings>().copyGroupTag = GameTags.Door;
			go.AddOrGet<Workable>().workTime = 5f;
			Object.DestroyImmediate(go.GetComponent<BuildingEnabledButton>());
			go.GetComponent<AccessControl>().controlEnabled = true;
			go.GetComponent<KBatchedAnimController>().initialAnim = "closed";
			go.AddOrGet<Deconstructable>().allowDeconstruction = false;
			go.AddTag(GameTags.NoRocketRefund);
			// The side-panel "Suit checkpoint" box, off by default.
			go.AddOrGet<SuitCheckpointDoor>();
		}
	}
}
