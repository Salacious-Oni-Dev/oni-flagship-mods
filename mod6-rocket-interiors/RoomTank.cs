using System.Collections.Generic;
using HarmonyLib;
using OniFramework;
using UnityEngine;

namespace Mod6RocketInteriors
{
	/// <summary>
	/// The liquid fuel tank's deck IS the tank. The deck's room, walled off from the ladder shaft by deck plating at
	/// the shaft's two sides, holds the module's fuel as real liquid in real cells, and the engine burns it
	/// out of those cells.
	///
	/// One seam, not many sites: every reader of a rocket's fuel (Clustercraft.BurnFromTank:528,
	/// CraftModuleInterface.FuelRemaining:117 and FuelCapacity:193, ConditionProperlyFueled, the starmap)
	/// goes through <c>IFuelTank.Storage</c>, which FuelTank answers with its concrete Storage
	/// (FuelTank). <see cref="FuelTank_Storage"/> answers it with <see cref="RoomTankStorage"/>, which
	/// counts the concrete Storage plus the room. <c>FuelTank.AmountStored</c> (FuelTank) reads the
	/// Storage directly, so <see cref="FuelTank_AmountStored"/> answers it the same way.
	///
	/// The concrete Storage stays the inlet: the conduit and manual delivery fill it as before, and
	/// <see cref="Sim200ms"/> moves its liquid into the room through <c>SimMessages.AddRemoveSubstance</c>,
	/// taken out of the Storage first (Storage.ConsumeAndGetDisease), so the mass is moved and never copied.
	/// Burning takes from the Storage first, then from the room through <c>SimMessages.ConsumeMass</c>, whose
	/// flood stays inside the sealed room; the callback books what the sim really removed.
	///
	/// The room is insulated: deck plating carries an Insulator at conductivity 0 (RocketDeckTileConfig), and
	/// this sets the two hull columns beside the room to 0 the way Insulator does (Insulator.cs), since the
	/// hull is vanilla RocketWallTile. An insulation byte of 0 makes the pair conductivity
	/// min(0 * k_a, f_b * k_b) = 0 in the custom SimDLL's pair-conductance rule.
	///
	/// This is the room-tank component's one documented purpose: it writes and consumes mass ONLY in its
	/// deck's sealed room cells, never at the module's own building cells (container-mass-isolation check).
	///
	/// Mod: the liquid oxidiser deck is
	/// the same tank. RoomTank takes its inner Storage, fill target and meter from whichever of FuelTank / OxidizerTank the
	/// module carries (<see cref="OnPrefabInit"/>); Bind, Inlet, Draw and the insulation are this one copy. Vanilla
	/// OxidizerTank has no storage seam (OxidizerTank), so its readers are answered by the OxidizerTank_* patches
	/// below, and Clustercraft.BurnOxidizer's one Storage consume (Clustercraft) goes through
	/// <see cref="ConsumeOxidizer"/>.
	/// </summary>
	public sealed class RoomTank : KMonoBehaviour, ISim200ms
	{
		/// <summary>The consume flood's reach; a room side is at most 6 x 5 cells.</summary>
		private const byte ConsumeRadius = 16;

		private static readonly AccessTools.FieldRef<FuelTank, MeterController> FuelMeterOf =
			AccessTools.FieldRefAccess<FuelTank, MeterController>("meter");
		private static readonly AccessTools.FieldRef<OxidizerTank, MeterController> OxidizerMeterOf =
			AccessTools.FieldRefAccess<OxidizerTank, MeterController>("meter");

		[MyCmpGet] private FuelTank fuelTank;
		[MyCmpGet] private OxidizerTank oxidizerTank;
		[MyCmpReq] private RocketModuleCluster module;

		/// <summary>The three things the tank component gives: its inner Storage (the inlet), the player's target, its meter.</summary>
		private Storage inner;
		private System.Func<float> target;
		private System.Func<MeterController> meterOf;

		private RoomTankStorage view;

		/// <summary>The room's two halves, left and right of the shaft, each bottom row first.</summary>
		private readonly List<int>[] sides = { new List<int>(), new List<int>() };
		private readonly List<int> hull = new List<int>();
		private int boundBottom = int.MinValue;
		private int rows;

		/// <summary>Total moved from the Storage into the room, and total the sim reported consumed from it.</summary>
		public float LoadedKg { get; private set; }
		public float ConsumedKg { get; private set; }

		/// <summary>Sent to the sim and not yet landed, in and out.</summary>
		public float InFlightInKg { get; private set; }
		public float InFlightOutKg { get; private set; }

		/// <summary>Asked of the room and not found there.</summary>
		public float ShortfallKg { get; private set; }

		public int RoomCells => sides[0].Count + sides[1].Count;
		public bool Bound => RoomCells > 0;
		public IList<int> HullCells => hull;

		/// <summary>The liquid the room holds: the element with the most mass in it, or Vacuum.</summary>
		public SimHashes Element { get; private set; } = SimHashes.Vacuum;

		internal IStorage View => view ?? (view = new RoomTankStorage(this, inner));

		/// <summary>The fill target the player set on the module (FuelTank / OxidizerTank.UserMaxCapacity).</summary>
		public float TargetKg => target();

		/// <summary>Fuel in the room's cells, counting what is in flight.</summary>
		public float RoomKg => Mathf.Max(0f, CellsKg() + InFlightInKg - InFlightOutKg);

		public float StorageKg => inner.MassStored();

		public IEnumerable<int> Cells()
		{
			foreach (List<int> side in sides)
			{
				foreach (int c in side)
				{
					yield return c;
				}
			}
		}

		public bool IsRoomCell(int cell)
		{
			return sides[0].Contains(cell) || sides[1].Contains(cell);
		}

		internal float RoomKgOf(Tag tag)
		{
			Element e = Element == SimHashes.Vacuum ? null : ElementLoader.FindElementByHash(Element);
			return e != null && e.tag == tag ? RoomKg : 0f;
		}

		/// <summary>
		/// Clustercraft.BurnOxidizer's consume (Clustercraft, swapped in by <see cref="Clustercraft_BurnOxidizer"/>): a
		/// module with a bound room tank burns through <see cref="RoomTankStorage"/>, the Storage first and then the room
		/// (as the fuel does through IFuelTank.Storage); any other module straight from its Storage, as vanilla.
		/// </summary>
		internal static void ConsumeOxidizer(Storage storage, Tag tag, float amount)
		{
			RoomTank tank = storage.GetComponent<RoomTank>();
			if (tank != null && tank.Bound)
			{
				tank.View.ConsumeIgnoringDisease(tag, amount);
				return;
			}
			storage.ConsumeIgnoringDisease(tag, amount);
		}

		protected override void OnPrefabInit()
		{
			base.OnPrefabInit();
			if (fuelTank != null)
			{
				inner = fuelTank.storage;
				target = () => fuelTank.targetFillMass;
				meterOf = () => FuelMeterOf(fuelTank);
			}
			else
			{
				inner = oxidizerTank.storage;
				target = () => oxidizerTank.targetFillMass;
				meterOf = () => OxidizerMeterOf(oxidizerTank);
			}
		}

		protected override void OnSpawn()
		{
			base.OnSpawn();
			Sim200ms(0f);
		}

		protected override void OnCleanUp()
		{
			Unbind();
			base.OnCleanUp();
		}

		public void Sim200ms(float dt)
		{
			Bind();
			if (!Bound)
			{
				return;
			}
			UpdateElement();
			Inlet();
			float room = RoomKg;
			// The conduit and manual delivery see only the concrete Storage (ConduitConsumer.space_remaining_kg):
			// cap it at what the room has left, so the two together stop at the player's target.
			inner.capacityKg = Mathf.Max(0f, TargetKg - room);
			MeterController meter = meterOf();
			if (meter != null && TargetKg > 0f)
			{
				meter.SetPositionPercent(Mathf.Clamp01((room + StorageKg) / TargetKg));
			}
		}

		/// <summary>Finds this module's deck and, if its room is sealed, takes its cells.</summary>
		private void Bind()
		{
			Clustercraft craft = module.CraftInterface == null ? null : module.CraftInterface.GetComponent<Clustercraft>();
			DeckInfo deck = null;
			foreach (DeckInfo d in RocketInteriors.GetDecks(craft))
			{
				if (d.Module == module)
				{
					deck = d;
					break;
				}
			}
			if (deck == null)
			{
				if (Bound)
				{
					Debug.LogWarning("[Mod6RocketInteriors] ROOMTANK " + module.name + " lost its deck holding " + RoomKg + " kg");
					Unbind();
				}
				return;
			}
			if (deck.RoomBottom == boundBottom)
			{
				return;
			}
			if (Bound)
			{
				Debug.LogWarning("[Mod6RocketInteriors] ROOMTANK " + module.name + " deck moved from row " + boundBottom
					+ " to " + deck.RoomBottom + " holding " + RoomKg + " kg");
				Unbind();
			}
			int left = deck.Cells.xMin, right = deck.Cells.xMax - 1;
			int top = deck.RoomBottom + deck.RoomRows - 1;
			// Sealed: the plating walls the spec puts at the shaft's two sides stand in every room row.
			for (int y = deck.RoomBottom; y <= top; y++)
			{
				foreach (int x in new[] { deck.HatchX - 1, deck.HatchX + 1 })
				{
					if (!Grid.Solid[Grid.XYToCell(x, y)])
					{
						return;
					}
				}
			}
			for (int y = deck.RoomBottom; y <= top; y++)
			{
				for (int x = deck.HatchX - 2; x > left; x--)
				{
					sides[0].Add(Grid.XYToCell(x, y));
				}
				for (int x = deck.HatchX + 2; x < right; x++)
				{
					sides[1].Add(Grid.XYToCell(x, y));
				}
				hull.Add(Grid.XYToCell(left, y));
				hull.Add(Grid.XYToCell(right, y));
			}
			if (sides[0].Count == 0 || sides[1].Count == 0)
			{
				sides[0].Clear();
				sides[1].Clear();
				hull.Clear();
				return;
			}
			foreach (int c in hull)
			{
				SimMessages.SetInsulation(c, 0f);
			}
			boundBottom = deck.RoomBottom;
			rows = deck.RoomRows;
			UpdateElement();
			Debug.Log("[Mod6RocketInteriors] ROOMTANK bound " + module.name + " world=" + deck.WorldId + " rows="
				+ deck.RoomBottom + ".." + top + " cells=" + sides[0].Count + "+" + sides[1].Count + " hull=" + hull.Count
				+ " room=" + Element + " " + CellsKg() + " kg");
		}

		private void Unbind()
		{
			foreach (int c in hull)
			{
				SimMessages.SetInsulation(c, 1f);
			}
			sides[0].Clear();
			sides[1].Clear();
			hull.Clear();
			boundBottom = int.MinValue;
			if (inner != null)
			{
				inner.capacityKg = TargetKg;
			}
		}

		private void UpdateElement()
		{
			var mass = new Dictionary<SimHashes, float>();
			foreach (int c in Cells())
			{
				Element e = Grid.Element[c];
				if (e.IsLiquid)
				{
					mass.TryGetValue(e.id, out float m);
					mass[e.id] = m + Grid.Mass[c];
				}
			}
			SimHashes best = SimHashes.Vacuum;
			float most = 0f;
			foreach (KeyValuePair<SimHashes, float> kv in mass)
			{
				if (kv.Value > most)
				{
					most = kv.Value;
					best = kv.Key;
				}
			}
			// A load still in flight keeps the element it is bringing.
			if (best != SimHashes.Vacuum || InFlightInKg <= 0f)
			{
				Element = best;
			}
		}

		private float CellsKg()
		{
			return SideKg(0) + SideKg(1);
		}

		private float SideKg(int s)
		{
			float kg = 0f;
			foreach (int c in sides[s])
			{
				if (Grid.Element[c].id == Element)
				{
					kg += Grid.Mass[c];
				}
			}
			return kg;
		}

		/// <summary>Moves the Storage's liquid into the room, one element (the room's), up to the target.</summary>
		private void Inlet()
		{
			Storage storage = inner;
			foreach (GameObject item in storage.items.ToArray())
			{
				PrimaryElement pe = item == null ? null : item.GetComponent<PrimaryElement>();
				if (pe == null || !pe.Element.IsLiquid || pe.Mass <= 0f)
				{
					continue;
				}
				if (Element != SimHashes.Vacuum && pe.ElementID != Element)
				{
					continue;
				}
				float room = TargetKg - RoomKg;
				if (room <= 0f)
				{
					return;
				}
				SimHashes id = pe.ElementID;
				storage.ConsumeAndGetDisease(pe.Element.tag, Mathf.Min(pe.Mass, room), out float moved,
					out Klei.SimUtil.DiseaseInfo disease, out float kelvin);
				if (moved <= 0f)
				{
					continue;
				}
				// The emptier half, at its bottom row's hull end; the liquid settles from there.
				int s = SideKg(0) / sides[0].Count <= SideKg(1) / sides[1].Count ? 0 : 1;
				int cell = sides[s][sides[s].Count / rows - 1];
				Element = id;
				InFlightInKg += moved;
				LoadedKg += moved;
				int cb = Game.Instance.callbackManager.Add(new Game.CallbackInfo(() => InFlightInKg -= moved)).index;
				SimMessages.AddRemoveSubstance(cell, id, CellEventLogger.Instance.ElementEmitted, moved, kelvin,
					disease.idx, disease.count, callbackIdx: cb);
			}
		}

		/// <summary>Takes <paramref name="kg"/> out of the room, split over its two halves by what each holds.</summary>
		internal void Draw(float kg)
		{
			float a = SideKg(0), b = SideKg(1);
			float total = a + b;
			if (total <= 0f || kg <= 0f)
			{
				ShortfallKg += Mathf.Max(0f, kg);
				return;
			}
			for (int s = 0; s < 2; s++)
			{
				float share = kg * (s == 0 ? a : b) / total;
				if (share <= 0f)
				{
					continue;
				}
				int cell = Fullest(s);
				InFlightOutKg += share;
				int cb = Game.Instance.massConsumedCallbackManager.Add(OnConsumed, new Draft(this, share), "RoomTank").index;
				SimMessages.ConsumeMass(cell, Element, share, ConsumeRadius, cb);
			}
		}

		private int Fullest(int s)
		{
			int best = sides[s][0];
			float most = -1f;
			foreach (int c in sides[s])
			{
				float m = Grid.Element[c].id == Element ? Grid.Mass[c] : 0f;
				if (m > most)
				{
					most = m;
					best = c;
				}
			}
			return best;
		}

		private sealed class Draft
		{
			public readonly RoomTank Tank;
			public readonly float Kg;

			public Draft(RoomTank tank, float kg)
			{
				Tank = tank;
				Kg = kg;
			}
		}

		private static void OnConsumed(Sim.MassConsumedCallback info, object data)
		{
			var d = (Draft)data;
			if (d.Tank == null)
			{
				return;
			}
			d.Tank.InFlightOutKg -= d.Kg;
			d.Tank.ConsumedKg += info.mass;
			if (info.mass < d.Kg - 1e-4f)
			{
				d.Tank.ShortfallKg += d.Kg - info.mass;
			}
		}
	}

	/// <summary>
	/// What <c>IFuelTank.Storage</c> hands the game for a room tank: the concrete Storage plus the room. Items,
	/// dropping and UI are the concrete Storage's; amounts and consuming count both, the Storage first.
	/// </summary>
	internal sealed class RoomTankStorage : IStorage
	{
		private readonly RoomTank tank;
		private readonly Storage inner;

		public RoomTankStorage(RoomTank tank, Storage inner)
		{
			this.tank = tank;
			this.inner = inner;
		}

		public bool allowUIItemRemoval
		{
			get => inner.allowUIItemRemoval;
			set => inner.allowUIItemRemoval = value;
		}

		public bool ShouldShowInUI() => inner.ShouldShowInUI();

		public GameObject Drop(GameObject go, bool do_disease_transfer = true) => inner.Drop(go, do_disease_transfer);

		public List<GameObject> GetItems() => inner.GetItems();

		public bool IsFull() => RemainingCapacity() <= 0f;

		public bool IsEmpty() => inner.IsEmpty() && tank.RoomKg <= 0f;

		public float Capacity() => tank.TargetKg;

		public float RemainingCapacity() => Mathf.Max(0f, tank.TargetKg - inner.MassStored() - tank.RoomKg);

		public float GetAmountAvailable(Tag tag) => inner.GetAmountAvailable(tag) + tank.RoomKgOf(tag);

		public void ConsumeIgnoringDisease(Tag tag, float amount)
		{
			float fromStorage = Mathf.Min(amount, inner.GetAmountAvailable(tag));
			if (fromStorage > 0f)
			{
				inner.ConsumeIgnoringDisease(tag, fromStorage);
			}
			float rest = Mathf.Min(amount - fromStorage, tank.RoomKgOf(tag));
			if (rest > 0f)
			{
				tank.Draw(rest);
			}
		}
	}

	/// <summary>The one seam every fuel reader goes through (FuelTank).</summary>
	[HarmonyPatch(typeof(FuelTank), nameof(FuelTank.Storage), MethodType.Getter)]
	internal static class FuelTank_Storage
	{
		private static void Postfix(FuelTank __instance, ref IStorage __result)
		{
			RoomTank tank = __instance.GetComponent<RoomTank>();
			if (tank != null && tank.Bound)
			{
				__result = tank.View;
			}
		}
	}

	/// <summary>
	/// The other amount a fuel tank reports. <c>IUserControlledCapacity.AmountStored</c> is the concrete
	/// Storage's mass (FuelTank) and does not go through <see cref="FuelTank_Storage"/>. Mod 5's IC10
	/// Quantity reads it, and so does any third-party IUserControlledCapacity
	/// reader. A room tank answers with the Storage plus the room, as its View counts them.
	/// </summary>
	[HarmonyPatch(typeof(FuelTank), nameof(FuelTank.AmountStored), MethodType.Getter)]
	internal static class FuelTank_AmountStored
	{
		private static void Postfix(FuelTank __instance, ref float __result)
		{
			RoomTank tank = __instance.GetComponent<RoomTank>();
			if (tank != null && tank.Bound)
			{
				__result = tank.StorageKg + tank.RoomKg;
			}
		}
	}

	/// <summary>The module's own meter reads the concrete Storage (FuelTank); a room tank sets it itself.</summary>
	[HarmonyPatch(typeof(FuelTank), "OnStorageChange")]
	internal static class FuelTank_OnStorageChange
	{
		private static bool Prefix(FuelTank __instance)
		{
			RoomTank tank = __instance.GetComponent<RoomTank>();
			return tank == null || !tank.Bound;
		}
	}

	// Handles BuildingConfigEvents.For(LiquidFuelTankClusterConfig.ID).CompleteConfigured, was a
	// LiquidFuelTankClusterConfig.DoPostConfigureComplete postfix.
	internal static class LiquidFuelTankClusterConfig_DoPostConfigureComplete
	{
		internal static void Hook() => BuildingConfigEvents.For(LiquidFuelTankClusterConfig.ID).CompleteConfigured += (go, def) => Run(go);

		private static void Run(GameObject go)
		{
			go.AddOrGet<RoomTank>();
		}
	}

	/// <summary>
	/// Treat only liquid oxidiser decks as room tanks. Solid oxidiser cannot fill cells as a liquid,
	/// so OxidizerTankCluster and SmallOxidizerTank retain vanilla behavior. Register through
	/// BuildingConfigEvents.For(OxidizerTankLiquidClusterConfig.ID).CompleteConfigured.
	/// </summary>
	internal static class OxidizerTankLiquidClusterConfig_DoPostConfigureComplete
	{
		internal static void Hook() => BuildingConfigEvents.For(OxidizerTankLiquidClusterConfig.ID).CompleteConfigured += (go, def) => Run(go);

		private static void Run(GameObject go)
		{
			go.AddOrGet<RoomTank>();
		}
	}

	/// <summary>
	/// The oxidiser's six readers. Vanilla OxidizerTank reads its Storage field at each
	/// of them (OxidizerTank), with no seam like IFuelTank.Storage; each patch below answers for the room only while the
	/// tank is bound, and falls through to vanilla otherwise.
	/// </summary>
	internal static class OxidizerRoom
	{
		internal static RoomTank Bound(OxidizerTank tank)
		{
			RoomTank room = tank.GetComponent<RoomTank>();
			return room != null && room.Bound ? room : null;
		}
	}

	/// <summary>CraftModuleInterface.OxidizerPowerRemaining (:146-149), so Clustercraft.HasResourcesToMove (:474) and BurnFromTank (:501).</summary>
	[HarmonyPatch(typeof(OxidizerTank), nameof(OxidizerTank.TotalOxidizerPower), MethodType.Getter)]
	internal static class OxidizerTank_TotalOxidizerPower
	{
		private static void Postfix(OxidizerTank __instance, ref float __result)
		{
			RoomTank room = OxidizerRoom.Bound(__instance);
			Element e = room == null || room.Element == SimHashes.Vacuum ? null : ElementLoader.FindElementByHash(room.Element);
			if (e != null && Clustercraft.dlc1OxidizerEfficiencies.TryGetValue(e.tag, out float efficiency))
			{
				__result += room.RoomKg * efficiency;
			}
		}
	}

	/// <summary>Clustercraft.BurnOxidizer (:552), StarmapScreen (:1150), RocketStats (:154).</summary>
	[HarmonyPatch(typeof(OxidizerTank), nameof(OxidizerTank.GetOxidizersAvailable))]
	internal static class OxidizerTank_GetOxidizersAvailable
	{
		private static void Postfix(OxidizerTank __instance, Dictionary<Tag, float> __result)
		{
			RoomTank room = OxidizerRoom.Bound(__instance);
			if (room == null)
			{
				return;
			}
			foreach (Tag tag in new List<Tag>(__result.Keys))
			{
				__result[tag] += room.RoomKgOf(tag);
			}
		}
	}

	/// <summary>RocketStats (:128).</summary>
	[HarmonyPatch(typeof(OxidizerTank), nameof(OxidizerTank.GetTotalOxidizerAvailable))]
	internal static class OxidizerTank_GetTotalOxidizerAvailable
	{
		private static readonly AccessTools.FieldRef<OxidizerTank, Tag[]> TypesOf =
			AccessTools.FieldRefAccess<OxidizerTank, Tag[]>("oxidizerTypes");

		private static void Postfix(OxidizerTank __instance, ref float __result)
		{
			RoomTank room = OxidizerRoom.Bound(__instance);
			if (room == null)
			{
				return;
			}
			foreach (Tag tag in TypesOf(__instance))
			{
				__result += room.RoomKgOf(tag);
			}
		}
	}

	/// <summary>IUserControlledCapacity.AmountStored: the sidescreen, DropToUserCapacity, Mod 5's IC10 Quantity.</summary>
	[HarmonyPatch(typeof(OxidizerTank), nameof(OxidizerTank.AmountStored), MethodType.Getter)]
	internal static class OxidizerTank_AmountStored
	{
		private static void Postfix(OxidizerTank __instance, ref float __result)
		{
			RoomTank room = OxidizerRoom.Bound(__instance);
			if (room != null)
			{
				__result = room.StorageKg + room.RoomKg;
			}
		}
	}

	/// <summary>The module's meter reads the Storage (:191); a room tank sets it itself (RoomTank.Sim200ms).</summary>
	[HarmonyPatch(typeof(OxidizerTank), "RefreshMeter")]
	internal static class OxidizerTank_RefreshMeter
	{
		private static bool Prefix(OxidizerTank __instance)
		{
			return OxidizerRoom.Bound(__instance) == null;
		}
	}

	/// <summary>
	/// The burn. Clustercraft.BurnOxidizer (:545-565) consumes from <c>component.storage</c> directly (:558). This swaps that one
	/// call for <see cref="RoomTank.ConsumeOxidizer"/> rather than patching Storage.ConsumeIgnoringDisease, which every building
	/// calls, or copying the 21 lines of the method, which would not follow a game update.
	/// </summary>
	[HarmonyPatch(typeof(Clustercraft), "BurnOxidizer")]
	internal static class Clustercraft_BurnOxidizer
	{
		private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
		{
			var consume = AccessTools.Method(typeof(Storage), nameof(Storage.ConsumeIgnoringDisease), new[] { typeof(Tag), typeof(float) });
			var helper = AccessTools.Method(typeof(RoomTank), nameof(RoomTank.ConsumeOxidizer));
			int swapped = 0;
			foreach (CodeInstruction ins in instructions)
			{
				if (ins.Calls(consume))
				{
					swapped++;
					yield return new CodeInstruction(System.Reflection.Emit.OpCodes.Call, helper).MoveLabelsFrom(ins).MoveBlocksFrom(ins);
					continue;
				}
				yield return ins;
			}
			if (swapped != 1)
			{
				Debug.LogWarning("[Mod6RocketInteriors] ROOMTANK Clustercraft.BurnOxidizer: swapped " + swapped
					+ " Storage.ConsumeIgnoringDisease call(s), want 1; the oxidiser room is not burned from");
			}
		}
	}

	/// <summary>
	/// Prevent DropToUserCapacity from creating an EmptyStorage chore while a room tank is bound. The
	/// normal chore checks AmountStored against UserMaxCapacity but empties only Storage items, so
	/// room liquid can leave it unable to make progress. Lowering the target does not drain a bound
	/// room tank. Cancel an existing emptying chore in the same way as the vanilla else branch. The
	/// repeating-chore scenario has not been verified in-game.
	/// </summary>
	[HarmonyPatch(typeof(DropToUserCapacity), nameof(DropToUserCapacity.UpdateChore))]
	internal static class DropToUserCapacity_UpdateChore
	{
		private static bool Prefix(DropToUserCapacity __instance, ref Chore ___chore, StatusItem ___workerStatusItem)
		{
			RoomTank tank = __instance.GetComponent<RoomTank>();
			if (tank == null || !tank.Bound)
			{
				return true;
			}
			if (___chore != null)
			{
				___chore.Cancel("Cancelled emptying");
				___chore = null;
				__instance.GetComponent<KSelectable>().RemoveStatusItem(___workerStatusItem);
				__instance.ShowProgressBar(show: false);
			}
			return false;
		}
	}
}
