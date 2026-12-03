using HarmonyLib;
using UnityEngine;

namespace Mod3DynamicPlanet
{
	/// <summary>
	/// On Mars a Compost works Regolith into its pile: 1 kg of
	/// Compostable and <see cref="RegolithPerKg"/> kg of Regolith give 1 + N kg of Dirt. Mass is conserved, so nothing
	/// is made from nothing. Mars has no other renewable Dirt, and Dirt feeds both the farm tiles and the Research Station.
	///
	/// THE RECIPE IS TWO ARRAYS. Vanilla sets <c>ElementConverter.consumedElements</c> (Compostable 0.1 kg/s) and
	/// <c>outputElements</c> (Dirt 0.1 kg/s, stored) in CompostConfig.ConfigureBuildingTemplate (CompostConfig).
	/// The prefab is shared by every save, so the Mars gate is per building: one frame after spawn, on a cluster with a
	/// Mars world (MarsCrew.OnMars), this building gets its own arrays with Regolith added and the Dirt rate raised to
	/// match. Each ConsumedElement carries an accumulator made in ElementConverter.OnSpawn (ElementConverter)
	/// and removed from the live arrays in OnCleanUp, so the old Compostable and Dirt accumulators move into
	/// the new arrays and only the Regolith one is added. The converter will not start until both inputs are stored
	/// (HasEnoughMassToStartConverting).
	///
	/// REGOLITH IS DELIVERED BY A SECOND ManualDeliveryKG, added to the prefab paused (its <c>paused</c> field is a
	/// SerializeField, so every instance starts paused; ManualDeliveryKG) and resumed on Mars. Off
	/// Mars it never makes a fetch, and the recipe stays vanilla.
	///
	/// HEAT: on Mars the Dirt has NO output floor. Vanilla's 348.15 K
	/// minimum (CompostConfig) would heat nine parts of cold Regolith from nothing; with minOutputTemperature 0
	/// and useEntityTemperature false, ElementConverter takes the inputs' mass-weighted temperature instead.
	/// Cold Dirt suits Sleet Wheat (218-278 K, ColdWheatConfig). Off Mars the vanilla floor stays.
	/// </summary>
	public class CompostRegolith : KMonoBehaviour
	{
		/// <summary>kg of Regolith per kg of Compostable. N = 9 gives 11 kg Dirt/cycle from the toilet loop alone (gap list -A).</summary>
		internal const float RegolithPerKg = 9f;

		private const float RegolithCapacityKg = 1500f;
		private const float RegolithRefillKg = 300f;

		[MyCmpGet]
		private ElementConverter converter;

		private bool active;

		internal bool Active
		{
			get { return active; }
		}

		protected override void OnSpawn()
		{
			base.OnSpawn();
			GameScheduler.Instance.ScheduleNextFrame("Mod3CompostRegolith", _ =>
			{
				if (this == null || !MarsCrew.OnMars())
				{
					return;
				}
				Amend();
			});
		}

		private void Amend()
		{
			if (active || converter == null || converter.consumedElements.Length != 1 || converter.outputElements.Length != 1)
			{
				return;
			}
			ElementConverter.ConsumedElement organics = converter.consumedElements[0];
			ElementConverter.ConsumedElement regolith = new ElementConverter.ConsumedElement(
				SimHashes.Regolith.CreateTag(), organics.MassConsumptionRate * RegolithPerKg);
			regolith.Accumulator = Game.Instance.accumulators.Add("ElementsConsumed", converter);
			ElementConverter.OutputElement dirt = converter.outputElements[0];
			dirt.massGenerationRate = organics.MassConsumptionRate * (1f + RegolithPerKg);
			// No output floor on Mars: the Dirt leaves at the inputs' mass-weighted temperature.
			dirt.minOutputTemperature = 0f;
			converter.consumedElements = new[] { organics, regolith };
			converter.outputElements = new[] { dirt };
			active = true;
			foreach (ManualDeliveryKG delivery in GetComponents<ManualDeliveryKG>())
			{
				if (delivery.RequestedItemTag == regolith.Tag)
				{
					delivery.Pause(false, "Mars compost");
				}
			}
		}

		internal static void Install(Harmony harmony)
		{
			// Handles BuildingConfigEvents TemplateConfigured. Previously used ConfigureBuildingTemplate postfix.
			OniFramework.BuildingConfigEvents.For(CompostConfig.ID).TemplateConfigured += (go, def) => ConfigPostfix(go);
		}

		private static void ConfigPostfix(GameObject go)
		{
			go.AddOrGet<CompostRegolith>();
			Storage storage = go.GetComponent<Storage>();
			ManualDeliveryKG delivery = go.AddComponent<ManualDeliveryKG>();
			delivery.SetStorage(storage);
			delivery.RequestedItemTag = SimHashes.Regolith.CreateTag();
			delivery.capacity = RegolithCapacityKg;
			delivery.refillMass = RegolithRefillKg;
			delivery.MinimumMass = 1f;
			delivery.choreTypeIDHash = Db.Get().ChoreTypes.FarmFetch.IdHash;
			// Vanilla's own delivery already holds the Prioritizable ref (CompostConfig).
			delivery.handlePrioritizable = false;
			delivery.Pause(true, "not Mars");
		}
	}
}
