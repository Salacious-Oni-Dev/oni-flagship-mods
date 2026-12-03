using HarmonyLib;
using KSerialization;
using UnityEngine;

namespace Mod3DynamicPlanet
{
	/// <summary>
	/// A Wall Toilet takes piped water OR hand-delivered water.
	///
	/// THE GATE IS ONE SITE. <c>FlushToilet.SMInstance.HasValidConnections</c> (FlushToilet) answers
	/// true only with a liquid pipe at the input cell, and without it the toilet never leaves <c>disconnected</c>. Everything after the gate reads the stored Water (<c>UpdateFullnessState</c>:63-77), so water
	/// from any source fills it. With the checkbox ticked the gate answers true, a <c>ManualDeliveryKG</c> as the
	/// Water Cooler has (WaterCoolerConfig) fetches Water, and the pipe is held off, because
	/// <c>UpdateFullnessState</c> re-enables the conduit consumer every time it runs.
	///
	/// A new toilet starts ticked when nothing is piped to its input cell. That is decided one frame after
	/// spawn, once every conduit of a loaded save has registered, and saved, so an old save's piped toilets
	/// stay piped.
	///
	/// THE WASTE (-3 A). A Wall Toilet drops through the wall it hangs on (dropOffset (-2, 0),
	/// WallToiletConfig). In the lander that cell is beyond the hull ring, in the interior world's
	/// outer void (zone Space, WorldContainer), where nobody can reach it. In a module interior with
	/// a landed, linked door, a drop into that void lands instead on the surface cell a duplicant steps out
	/// onto (the door's teleporter cell). In flight there is no linked door and the drop is vanilla.
	///
	/// THE WASTE PORT. The toilet gains a liquid output at (0,1), the cell above its
	/// water input. While the cabin is landed (a linked door, <see cref="ExteriorDoorAir.DoorIntoWorld"/>) and a
	/// pipe is at that port, the waste goes down the pipe and the wall drop is held off
	/// (<c>AutoStorageDropper.Instance.AllowedToDrop</c>, AutoStorageDropper); otherwise the drop is as
	/// above. The port is optional: the pump here is this component's, not a vanilla <c>ConduitDispenser</c>,
	/// whose every conduit tick sets a Functional flag to "pipe connected" (ConduitDispenser), and the
	/// <c>RequireOutputs</c> any output port brings (BuildingLoader) is ignored, so an unpiped Wall Toilet
	/// works as before. The lander's pipe runs to the nose's Water Sieve (Mod 6 NosePlumbing).
	/// </summary>
	[SerializationConfig(MemberSerialization.OptIn)]
	public class ToiletWaterSource : KMonoBehaviour, ICheckboxControl, ISim1000ms
	{
		/// <summary>The waste port, relative to the toilet's origin (FlipH mirrors x only, so it stays put).</summary>
		internal static readonly CellOffset WastePortOffset = new CellOffset(0, 1);

		internal const float DeliveryCapacityKg = 5f;
		internal const float DeliveryRefillKg = 2.5f;

		private const string StringsRoot = "STRINGS.UI.UISIDESCREENS.MOD3_TOILET_WATER.";

		[Serialize]
		private bool handDelivered;

		[Serialize]
		private bool decided;

		[MyCmpGet]
		private ManualDeliveryKG delivery;

		[MyCmpGet]
		private ConduitConsumer consumer;

		[MyCmpGet]
		private Building building;

		[MyCmpGet]
		private Storage storage;

		/// <summary>Landed with a linked door, refreshed each second (<see cref="ISim1000ms"/>).</summary>
		private bool landed;

		/// <summary>How much waste the port has sent down a pipe, all toilets, for the LANDER rig.</summary>
		internal static float WastePipedKg;

		internal bool HandDelivered
		{
			get { return handDelivered; }
		}

		string ICheckboxControl.CheckboxTitleKey
		{
			get { return StringsRoot + "TITLE"; }
		}

		string ICheckboxControl.CheckboxLabel
		{
			get { return Strings.Get(StringsRoot + "LABEL"); }
		}

		string ICheckboxControl.CheckboxTooltip
		{
			get { return Strings.Get(StringsRoot + "TOOLTIP"); }
		}

		bool ICheckboxControl.GetCheckboxValue()
		{
			return handDelivered;
		}

		void ICheckboxControl.SetCheckboxValue(bool value)
		{
			Set(value);
		}

		internal void Set(bool value)
		{
			handDelivered = value;
			decided = true;
			Apply();
		}

		protected override void OnSpawn()
		{
			base.OnSpawn();
			landed = LinkedDoor(gameObject) != null;
			Game.Instance.liquidConduitFlow.AddConduitUpdater(PipeWaste, ConduitFlowPriority.Dispense);
			if (decided)
			{
				Apply();
				return;
			}
			delivery.Pause(true, "Deciding the water source");
			GameScheduler.Instance.ScheduleNextFrame("Mod3ToiletWaterSource", _ =>
			{
				if (this == null || decided)
				{
					return;
				}
				Set(!Game.Instance.liquidConduitFlow.HasConduit(building.GetUtilityInputCell()));
			});
		}

		protected override void OnCleanUp()
		{
			if (Game.Instance != null)
			{
				Game.Instance.liquidConduitFlow.RemoveConduitUpdater(PipeWaste);
			}
			base.OnCleanUp();
		}

		void ISim1000ms.Sim1000ms(float dt)
		{
			landed = LinkedDoor(gameObject) != null;
		}

		/// <summary>True while the waste goes down the pipe: landed, and a pipe at the port.</summary>
		internal bool PipeActive
		{
			get { return landed && Game.Instance.liquidConduitFlow.HasConduit(building.GetUtilityOutputCell()); }
		}

		/// <summary>
		/// ConduitDispenser.Dispense (ConduitDispenser) for every stored liquid but Water, without its
		/// operational gate and flag, and only while <see cref="PipeActive"/>.
		/// </summary>
		private void PipeWaste(float dt)
		{
			if (storage == null || !PipeActive)
			{
				return;
			}
			int cell = building.GetUtilityOutputCell();
			ConduitFlow flow = Game.Instance.liquidConduitFlow;
			for (int i = 0; i < storage.items.Count; i++)
			{
				GameObject item = storage.items[i];
				PrimaryElement pe = item == null ? null : item.GetComponent<PrimaryElement>();
				if (pe == null || pe.Mass <= 0f || !pe.Element.IsLiquid || pe.ElementID == SimHashes.Water)
				{
					continue;
				}
				pe.KeepZeroMassObject = true;
				float sent = flow.AddElement(cell, pe.ElementID, pe.Mass, pe.Temperature, pe.DiseaseIdx, pe.DiseaseCount);
				if (sent > 0f)
				{
					int germs = (int)(sent / pe.Mass * pe.DiseaseCount);
					pe.ModifyDiseaseCount(-germs, "ToiletWaterSource.PipeWaste");
					pe.Mass -= sent;
					WastePipedKg += sent;
					storage.Trigger((int)GameHashes.OnStorageChange, item);
				}
				return;
			}
		}

		private static ClustercraftExteriorDoor LinkedDoor(GameObject go)
		{
			WorldContainer world = go.GetMyWorld();
			return world == null || !world.IsModuleInterior ? null : ExteriorDoorAir.DoorIntoWorld(world.id);
		}

		private void Apply()
		{
			delivery.Pause(!handDelivered, "Piped water");
			if (handDelivered && consumer != null)
			{
				consumer.enabled = false;
			}
			// The toilet's state machine leaves and enters `disconnected` only on this event (FlushToilet,
			// :188:197:214), the one FlushToilet.OnConduitsRebuilt raises.
			Trigger((int)GameHashes.ConduitConnectionChanged, BoxedBools.False);
		}

		internal static void Install(Harmony harmony)
		{
			Strings.Add(StringsRoot + "TITLE", "Water Source");
			Strings.Add(StringsRoot + "LABEL", "Hand-delivered water");
			Strings.Add(StringsRoot + "TOOLTIP", "Ticked: a duplicant brings water to this toilet and its pipe is "
				+ "ignored. Unticked: the toilet takes its water from the pipe, as usual.");
			// Handles BuildingConfigEvents TemplateConfigured. Previously used ConfigureBuildingTemplate postfix.
			OniFramework.BuildingConfigEvents.For(WallToiletConfig.ID).DefCreated += DefPostfix;
			OniFramework.BuildingConfigEvents.For(WallToiletConfig.ID).TemplateConfigured += (go, def) => ConfigPostfix(go, def.Tag);
			OniFramework.BuildingConfigEvents.For(WallToiletConfig.ID).CompleteConfigured += (go, def) => CompletePostfix(go);
			// step: declared in the patch table under Klei's id for this mod; was harmony.Patch.
			OniFramework.PatchTable.Declare(harmony.Id, typeof(FlushToilet.SMInstance), "HasValidConnections", null, OniFramework.PatchKind.Postfix,
				typeof(ToiletWaterSource), nameof(GatePostfix));
			OniFramework.PatchTable.Declare(harmony.Id, typeof(FlushToilet.SMInstance), "UpdateFullnessState", null, OniFramework.PatchKind.Postfix,
				typeof(ToiletWaterSource), nameof(FullnessPostfix));
			OniFramework.PatchTable.Declare(harmony.Id, typeof(AutoStorageDropper.Instance), "GetDropPosition", null, OniFramework.PatchKind.Postfix,
				typeof(ToiletWaterSource), nameof(DropPostfix));
			OniFramework.PatchTable.Declare(harmony.Id, typeof(AutoStorageDropper.Instance), "AllowedToDrop", null, OniFramework.PatchKind.Postfix,
				typeof(ToiletWaterSource), nameof(AllowedPostfix));
		}

		private static void DefPostfix(BuildingDef def)
		{
			// The vanilla (-2,0) is no port (no OutputConduitType); the drop reads the dropper's own dropOffset
			// (WallToiletConfig), not this.
			def.OutputConduitType = ConduitType.Liquid;
			def.UtilityOutputOffset = WastePortOffset;
		}

		private static void CompletePostfix(GameObject go)
		{
			// The water output is optional and must not add output-connection or pipe-capacity requirements.
			// BuildingLoader adds RequireOutputs as a plain component for an output conduit; IgnoreDefaultKComponent
			// filters only component managers and cannot prevent it. Remove RequireOutputs directly so the source
			// can operate without an attached pipe.
			RequireOutputs req = go.GetComponent<RequireOutputs>();
			if (req != null) Object.DestroyImmediate(req, true);
		}

		private static void ConfigPostfix(GameObject go, Tag prefabTag)
		{
			Storage storage = go.GetComponent<Storage>();
			ManualDeliveryKG md = go.AddOrGet<ManualDeliveryKG>();
			md.SetStorage(storage);
			md.RequestedItemTag = ElementLoader.FindElementByHash(SimHashes.Water).tag;
			md.capacity = DeliveryCapacityKg;
			md.refillMass = DeliveryRefillKg;
			md.MinimumMass = 1f;
			md.choreTypeIDHash = Db.Get().ChoreTypes.MachineFetch.IdHash;
			go.AddOrGet<ToiletWaterSource>();
		}

		private static void GatePostfix(FlushToilet.SMInstance __instance, ref bool __result)
		{
			if (!__result)
			{
				ToiletWaterSource source = __instance.GetComponent<ToiletWaterSource>();
				__result = source != null && source.handDelivered;
			}
		}

		private static void FullnessPostfix(FlushToilet.SMInstance __instance)
		{
			ToiletWaterSource source = __instance.GetComponent<ToiletWaterSource>();
			if (source != null && source.handDelivered && source.consumer != null)
			{
				source.consumer.enabled = false;
			}
		}

		private static void AllowedPostfix(AutoStorageDropper.Instance __instance, ref bool __result)
		{
			if (__result)
			{
				ToiletWaterSource source = __instance.GetComponent<ToiletWaterSource>();
				if (source != null && source.PipeActive)
				{
					__result = false;
				}
			}
		}

		private static void DropPostfix(AutoStorageDropper.Instance __instance, ref Vector3 __result)
		{
			if (__instance.GetComponent<ToiletWaterSource>() == null)
			{
				return;
			}
			int cell = Grid.PosToCell(__result);
			if (!Grid.IsValidCell(cell) || World.Instance.zoneRenderData.GetSubWorldZoneType(cell) != ProcGen.SubWorld.ZoneType.Space)
			{
				return;
			}
			ClustercraftExteriorDoor door = LinkedDoor(__instance.gameObject);
			NavTeleporter teleporter = door == null ? null : door.GetComponent<NavTeleporter>();
			if (teleporter == null)
			{
				return;
			}
			LastSurfaceDrops++;
			__result = Grid.CellToPosCBC(teleporter.GetCell(), Grid.SceneLayer.Ore);
		}

		/// <summary>How many drop positions were moved from the cabin's void to the surface (each drop reads it more
		/// than once: the blocked test, the dump, the effect), for the LANDER rig.</summary>
		internal static int LastSurfaceDrops;
	}
}
