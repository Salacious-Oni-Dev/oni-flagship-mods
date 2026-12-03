using Klei;
using System.Collections.Generic;
using UnityEngine;

namespace Mod3DynamicPlanet
{
	/// <summary>
	/// THE HULL EXHAUST. The landing template no longer stamps a pipe and a vent beside each of
	/// the habitat's two hull ports, so the lander's own habitat module lets the port's contents out itself, into the
	/// world cell at the port (HabitatModuleMediumConfig: gas (2, 0), liquid (2, 3) from the module's origin).
	///
	/// What it replaces, part for part:
	/// - RocketConduitReceiver's ConduitDispenser (RocketConduitReceiver) took from the cabin port's Storage
	/// (<see cref="RocketConduitReceiver.senderConduitStorage"/>) into the outside pipe; with no pipe there it moves
	/// nothing, and this component takes from the same Storage instead, at the pipe's own rate.
	/// - The stock vent let that out when its cell was not solid and held less than its overpressure mass (Vent;
	/// GasVentConfig 2 kg, LiquidVentConfig 1000 kg). The same test stands here, so with the outside over
	/// the limit, or the port buried, the Storage stays full and the cabin line backs up exactly as before.
	/// - Gas goes out by Exhaust's own call (Exhaust, SimMessages.AddRemoveSubstance), liquid by its particle
	/// (Exhaust, FallingWater.AddParticle): mass, temperature and germs are the Storage's, nothing is deleted.
	///
	/// Nothing leaves while the craft is not grounded or is still on its crash descent (the module's cell is then not
	/// where the ship is); the Storage holds it (RocketConduitReceiver did the same by leaving the network).
	/// Added to a welded lander module that has a receiver (LanderGating.WeldModules and its on-load postfix), so a
	/// rocket the player builds keeps vanilla's piped ports.
	/// </summary>
	internal sealed class HullExhaust : KMonoBehaviour, ISim1000ms
	{
		/// <summary>Vent.overpressureMass of the stock Gas Vent and Liquid Vent.</summary>
		private const float GasLimitKg = 2f, LiquidLimitKg = 1000f;

		/// <summary>One pipe's flow: ConduitFlow.MAX_GAS_MASS and MAX_LIQUID_MASS per second.</summary>
		private const float GasKgPerSecond = 1f, LiquidKgPerSecond = 10f;

		private readonly Dictionary<SimHashes, float> vented = new Dictionary<SimHashes, float>();
		private bool logged;

		/// <summary>Kilograms of one element let out since load (the rig's ledger, as Vent.GetVentedMass was).</summary>
		internal float GetVentedMass(SimHashes element)
		{
			return vented.TryGetValue(element, out float kg) ? kg : 0f;
		}

		/// <summary>Why a port is or is not letting out, for the rig's log.</summary>
		internal string State(ConduitType type)
		{
			foreach (RocketConduitReceiver rx in GetComponents<RocketConduitReceiver>())
			{
				if (rx.conduitPortInfo.conduitType == type) return Blocked(rx, out int _) ?? "Ready";
			}
			return "no receiver";
		}

		internal int PortCell(ConduitType type)
		{
			foreach (RocketConduitReceiver rx in GetComponents<RocketConduitReceiver>())
			{
				if (rx.conduitPortInfo.conduitType == type) return Grid.OffsetCell(Grid.PosToCell(this), rx.conduitPortInfo.offset);
			}
			return Grid.InvalidCell;
		}

		public void Sim1000ms(float dt)
		{
			foreach (RocketConduitReceiver rx in GetComponents<RocketConduitReceiver>())
			{
				if (Blocked(rx, out int cell) == null) Release(rx, cell, dt);
			}
		}

		/// <summary>Null when the port may let out into <paramref name="cell"/>, else the reason.</summary>
		private string Blocked(RocketConduitReceiver rx, out int cell)
		{
			cell = Grid.InvalidCell;
			if (rx.senderConduitStorage == null) return "NoPartner";
			if (this.HasTag(MarsDescent.CrashTag)) return "Descending";
			RocketModuleCluster module = GetComponent<RocketModuleCluster>();
			Clustercraft craft = module != null && module.CraftInterface != null
				? module.CraftInterface.GetComponent<Clustercraft>() : null;
			if (craft == null || craft.Status != Clustercraft.CraftStatus.Grounded) return "NotGrounded";
			int origin = Grid.PosToCell(this);
			cell = Grid.OffsetCell(origin, rx.conduitPortInfo.offset);
			if (!Grid.IsValidCell(cell) || Grid.WorldIdx[cell] != Grid.WorldIdx[origin]) return "OutOfWorld";
			if (Grid.Solid[cell]) return "Blocked";
			bool gas = rx.conduitPortInfo.conduitType == ConduitType.Gas;
			return Grid.Mass[cell] < (gas ? GasLimitKg : LiquidLimitKg) ? null : "OverPressure";
		}

		private void Release(RocketConduitReceiver rx, int cell, float dt)
		{
			Storage storage = rx.senderConduitStorage;
			bool gas = rx.conduitPortInfo.conduitType == ConduitType.Gas;
			float budget = (gas ? GasKgPerSecond : LiquidKgPerSecond) * dt;
			for (int i = storage.items.Count - 1; i >= 0 && budget > 0f; i--)
			{
				GameObject item = storage.items[i];
				PrimaryElement pe = item != null ? item.GetComponent<PrimaryElement>() : null;
				if (pe == null || pe.Mass <= 0f || (gas ? !pe.Element.IsGas : !pe.Element.IsLiquid)) continue;
				SimHashes id = pe.ElementID;
				ushort idx = pe.Element.idx;
				storage.ConsumeAndGetDisease(pe.Element.tag, Mathf.Min(budget, pe.Mass), out float kg,
					out SimUtil.DiseaseInfo germs, out float kelvin);
				if (!(kg > 0f)) continue;
				if (gas)
				{
					SimMessages.AddRemoveSubstance(cell, id, CellEventLogger.Instance.ExhaustSimUpdate, kg, kelvin, germs.idx,
						germs.count);
				}
				else
				{
					FallingWater.instance.AddParticle(cell, idx, kg, kelvin, germs.idx, germs.count, skip_sound: true,
						skip_decor: false, debug_track: true);
				}
				budget -= kg;
				vented[id] = GetVentedMass(id) + kg;
				if (!logged)
				{
					logged = true;
					Debug.Log("[Mod3DynamicPlanet] HULL-EXHAUST first release: " + kg.ToString("F4") + " kg " + id + " at "
						+ kelvin.ToString("F1") + " K through the " + (gas ? "gas" : "liquid") + " hull port, cell " + cell);
				}
			}
		}
	}
}
