using System.Collections.Generic;
using UnityEngine;

namespace Mod3DynamicPlanet
{
	/// <summary>
	/// Draws Mars carbon dioxide into the grounded habitat module's gas input storage to feed the cabin's CO2
	/// Splitter. The stock RocketConduitSender transfers that storage to the interior
	/// RocketInteriorGasOutputPort; no exterior supply pipe is required. An ElementConsumer samples a radius of
	/// two cells at the port and runs only while storage has room and suitable gas is present. Consume CO2
	/// only: trace gases would enter the stock ConduitConsumer as wrong-element packets and damage the
	/// splitter. The target rate is 0.3 kg/s; the planetary boundary replenishes each sky-open tile at about 94
	/// g/s, so actual supply depends on exposed area. Do not consume gas during crash descent, while airborne
	/// or without a cabin partner. This complements HullExhaust.
	/// </summary>
	internal sealed class HullIntake : KMonoBehaviour, ISim1000ms
	{
		/// <summary>CO2SplitterConfig.CO2KgPerSecond: the one splitter it feeds.</summary>
		internal const float KgPerSecond = CO2SplitterConfig.CO2KgPerSecond;

		/// <summary>GasPumpConfig.</summary>
		private const byte Radius = 2;

		private RocketConduitSender sender;
		private ElementConsumer consumer;
		private readonly Dictionary<SimHashes, float> drawn = new Dictionary<SimHashes, float>();
		private string state = "NotSpawned";
		private bool logged;

		/// <summary>Kilograms of one element drawn in since load, for the rig's ledger.</summary>
		internal float GetDrawnMass(SimHashes element)
		{
			return drawn.TryGetValue(element, out float kg) ? kg : 0f;
		}

		/// <summary>Kilograms of every element drawn in since load, for the rig's log (MarsScrubProbe.Port).</summary>
		internal float DrawnTotalKg()
		{
			float kg = 0f;
			foreach (float v in drawn.Values) kg += v;
			return kg;
		}

		/// <summary>Why the intake is or is not drawing, for the rig's log.</summary>
		internal string State => state;

		internal int PortCell => sender != null
			? Grid.OffsetCell(Grid.PosToCell(this), sender.conduitPortInfo.offset) : Grid.InvalidCell;

		/// <summary>The module's gas sender, or null: the one this intake fills.</summary>
		internal static RocketConduitSender GasSender(GameObject module)
		{
			foreach (RocketConduitSender tx in module.GetComponents<RocketConduitSender>())
			{
				if (tx.conduitPortInfo.conduitType == ConduitType.Gas && tx.conduitStorage != null) return tx;
			}
			return null;
		}

		protected override void OnSpawn()
		{
			base.OnSpawn();
			sender = GasSender(gameObject);
			if (sender == null)
			{
				state = "NoSender";
				return;
			}
			consumer = gameObject.AddComponent<ElementConsumer>();
			consumer.configuration = ElementConsumer.Configuration.Element;
			consumer.elementToConsume = SimHashes.CarbonDioxide;
			consumer.consumptionRate = KgPerSecond;
			consumer.consumptionRadius = Radius;
			consumer.storeOnConsume = true;
			consumer.storage = sender.conduitStorage;
			consumer.showInStatusPanel = false;
			consumer.showDescriptor = false;
			consumer.isRequired = false;
			consumer.ignoreActiveChanged = true;
			consumer.sampleCellOffset = new Vector3(sender.conduitPortInfo.offset.x, sender.conduitPortInfo.offset.y, 0f);
			consumer.EnableConsumption(false);
			consumer.OnElementConsumedStored += OnStored;
			state = "Spawned";
		}

		protected override void OnCleanUp()
		{
			if (consumer != null) consumer.OnElementConsumedStored -= OnStored;
			base.OnCleanUp();
		}

		public void Sim1000ms(float dt)
		{
			if (consumer == null) return;
			state = Blocked() ?? "Drawing";
			consumer.EnableConsumption(state == "Drawing");
		}

		/// <summary>Null when the intake may draw, else the reason.</summary>
		private string Blocked()
		{
			if (this.HasTag(MarsDescent.CrashTag)) return "Descending";
			RocketModuleCluster module = GetComponent<RocketModuleCluster>();
			Clustercraft craft = module != null && module.CraftInterface != null
				? module.CraftInterface.GetComponent<Clustercraft>() : null;
			if (craft == null || craft.Status != Clustercraft.CraftStatus.Grounded) return "NotGrounded";
			if (!HasPartner()) return "NoPartner";
			int origin = Grid.PosToCell(this);
			int cell = PortCell;
			if (!Grid.IsValidCell(cell) || Grid.WorldIdx[cell] != Grid.WorldIdx[origin]) return "OutOfWorld";
			if (sender.conduitStorage.IsFull()) return "Full";
			if (!GasNear(cell)) return "NoGas";
			return null;
		}

		/// <summary>A receiver in the cabin holds this sender's Storage (RocketConduitReceiver.FindPartner :141-160).</summary>
		private bool HasPartner()
		{
			foreach (RocketConduitReceiver rx in Components.RocketConduitReceivers.Items)
			{
				if (rx != null && rx.senderConduitStorage == sender.conduitStorage) return true;
			}
			return false;
		}

		/// <summary>Pump.IsPumpable (:112-130): any gas cell in the radius around the port.</summary>
		private static bool GasNear(int cell)
		{
			Grid.CellToXY(cell, out int cx, out int cy);
			for (int dy = -Radius; dy <= Radius; dy++)
			{
				for (int dx = -Radius; dx <= Radius; dx++)
				{
					int c = Grid.XYToCell(cx + dx, cy + dy);
					if (Grid.IsValidCell(c) && Grid.WorldIdx[c] == Grid.WorldIdx[cell]
						&& Grid.Element[c].id == SimHashes.CarbonDioxide && Grid.Mass[c] > 0f) return true;
				}
			}
			return false;
		}

		private void OnStored(Sim.ConsumedMassInfo info)
		{
			Element element = ElementLoader.elements[info.removedElemIdx];
			drawn[element.id] = GetDrawnMass(element.id) + info.mass;
			if (!logged && info.mass > 0f)
			{
				logged = true;
				Debug.Log("[Mod3DynamicPlanet] HULL-INTAKE first draw: " + info.mass.ToString("F4") + " kg " + element.id
					+ " at " + info.temperature.ToString("F1") + " K through the gas hull port, cell " + PortCell);
			}
		}
	}
}
