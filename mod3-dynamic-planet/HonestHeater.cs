using OniFramework;
using UnityEngine;

namespace Mod3DynamicPlanet
{
	/// <summary>
	/// THE SPACE HEATER MAKES THE HEAT IT DRAWS, NO MORE.
	///
	/// Vanilla's heater draws 120-240 W and adds up to 32 kW to its own body plus 4 kW exhausted into the air
	/// (SpaceHeaterConfig; SpaceHeater scale both by the same power slider), heat from nothing. And
	/// fw PowerHeat already adds the draw itself on top (ratio 1, PowerHeat). Here the self heat goes to 0, the
	/// exhaust becomes the draw (maxPower W at the top of the slider, minPower at the bottom, linear in between, so 1:1
	/// everywhere), and PowerHeat exempts the prefab so the draw is not counted twice. The heat leaves through vanilla's
	/// own exhaust into the air around it (StructureTemperatureComponents.ExhaustHeat, SpaceHeater), into the room
	/// gas as Stationeers' heater does, and the status line reads the true figure (SpaceHeater).
	///
	/// The prefab's fields are set once the buildings are in; every heater built is a copy of the prefab.
	/// </summary>
	internal static class HonestHeater
	{
		internal const string Id = "SpaceHeater";

		internal static void Hook() => GameEvents.BuildingsLoaded += Run;

		/// <summary>
		/// The lander cabin's Thermo Sensor switches the cabin heater on below this. Vanilla's sensor defaults to 280 K (LogicTemperatureSensor), green below it
		/// (activateOnWarmerThan false:141); the lander's variant prefab carries this one, so the stamped sensor spawns with it.
		/// </summary>
		internal const float CabinThermostatK = 293.15f;

		private static void Run()
		{
			// The lander's welded copy (LanderGating.Variants) is a second prefab built from the same config, with
			// vanilla's 32 kW; LanderGating's handler is hooked first (Mod.cs), so the copy exists by now.
			Honest(Id);
			Honest(LanderGating.VariantId(Id));
			GameObject sensor = Assets.GetPrefab(LanderGating.VariantId("LogicTemperatureSensor"));
			LogicTemperatureSensor s = sensor != null ? sensor.GetComponent<LogicTemperatureSensor>() : null;
			if (s != null)
			{
				s.thresholdTemperature = CabinThermostatK;
				s.activateOnWarmerThan = false;
			}
		}

		private static void Honest(string id)
		{
			GameObject prefab = Assets.GetPrefab(id);
			SpaceHeater heater = prefab != null ? prefab.GetComponent<SpaceHeater>() : null;
			if (heater == null || !heater.produceHeat || heater.maxPower <= 0f)
			{
				Debug.LogWarning("[Mod3DynamicPlanet] honest heater: no " + id + " prefab with a heat slider; left vanilla");
				return;
			}
			float vanillaKW = heater.maxSelfHeatKWs + heater.maxExhaustedKWs;
			heater.maxSelfHeatKWs = 0f;
			heater.maxExhaustedKWs = heater.maxPower / 1000f;
			PowerHeat.Exempt(id, "Mod 3 honest heater: its exhaust is its draw, 1:1 (heat scope D1), so the rule would count it twice");
			Debug.Log("[Mod3DynamicPlanet] honest heater: " + id + " " + heater.minPower + "-" + heater.maxPower
				+ " W now exhausts " + heater.maxExhaustedKWs * heater.minPower / heater.maxPower + "-" + heater.maxExhaustedKWs
				+ " kW (was up to " + vanillaKW + " kW + the draw)");
		}
	}
}
