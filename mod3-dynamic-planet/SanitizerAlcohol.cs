using HarmonyLib;
using UnityEngine;

namespace Mod3DynamicPlanet
{
	/// <summary>
	/// On Mars a Hand Sanitizer runs on a real alcohol.
	///
	/// THE CHEMICAL IS ONE FIELD. Vanilla sets <c>HandSanitizer.consumedElement</c> to Bleach Stone in
	/// HandSanitizerConfig.ConfigureBuildingTemplate, and every later read takes it from there: the readiness
	/// test (<c>SMInstance.HasSufficientMass</c>, HandSanitizer) and the work tick (:191:219). A prefab
	/// is shared by every save, so the Mars gate is per building: one frame after spawn, on a cluster with a Mars
	/// world (MarsCrew.OnMars), the delivery asks for Ethanol, and before every readiness test the field is set to
	/// whichever alcohol the storage holds more of. Isopropanol has no Mars source, so only what a player or a
	/// template puts in is ever used.
	///
	/// WHERE THE USED ALCOHOL GOES: nowhere, as in vanilla. <c>Work.OnWorkTick</c> calls ConsumeAndGetDisease and
	/// adds a product only when outputElement is not Vacuum.: the used amount disappears
	/// for now. The falling drop of - lost mass whenever it landed in a small gas pocket the sim could
	/// not displace, so its books never closed; parked to come back to.
	/// </summary>
	public class SanitizerAlcohol : KMonoBehaviour
	{
		private const string IsopropanolId = "Isopropanol";

		[MyCmpGet]
		private HandSanitizer sanitizer;

		[MyCmpGet]
		private Storage storage;

		[MyCmpGet]
		private ManualDeliveryKG delivery;

		private bool active;

		internal bool Active
		{
			get { return active; }
		}

		protected override void OnSpawn()
		{
			base.OnSpawn();
			GameScheduler.Instance.ScheduleNextFrame("Mod3SanitizerAlcohol", _ =>
			{
				if (this == null || !MarsCrew.OnMars())
				{
					return;
				}
				active = true;
				// The setter aborts the pending Bleach Stone fetch (ManualDeliveryKG).
				delivery.RequestedItemTag = ElementLoader.FindElementByHash(SimHashes.Ethanol).tag;
				Pick();
			});
		}

		/// <summary>The alcohol the storage holds more of; Ethanol when it holds neither.</summary>
		private void Pick()
		{
			SimHashes chosen = SimHashes.Ethanol;
			Element iso = ElementLoader.FindElementByName(IsopropanolId);
			if (iso != null && storage.GetMassAvailable(iso.id) > storage.GetMassAvailable(SimHashes.Ethanol))
			{
				chosen = iso.id;
			}
			sanitizer.consumedElement = chosen;
		}

		internal static void Install(Harmony harmony)
		{
			// Handles BuildingConfigEvents TemplateConfigured. Previously used ConfigureBuildingTemplate postfix.
			OniFramework.BuildingConfigEvents.For(HandSanitizerConfig.ID).TemplateConfigured += (go, def) => ConfigPostfix(go);
			// step: declared in the patch table under Klei's id for this mod; was harmony.Patch.
			OniFramework.PatchTable.Declare(harmony.Id, typeof(HandSanitizer.SMInstance), "HasSufficientMass", null, OniFramework.PatchKind.Prefix,
				typeof(SanitizerAlcohol), nameof(ReadyPrefix));
		}

		private static void ConfigPostfix(GameObject go)
		{
			go.AddOrGet<SanitizerAlcohol>();
		}

		private static void ReadyPrefix(HandSanitizer.SMInstance __instance)
		{
			SanitizerAlcohol alcohol = __instance.GetComponent<SanitizerAlcohol>();
			if (alcohol != null && alcohol.active)
			{
				alcohol.Pick();
			}
		}
	}
}
