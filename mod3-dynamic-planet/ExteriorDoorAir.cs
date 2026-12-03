using System.Collections.Generic;
using HarmonyLib;
using OniFramework;
using UnityEngine;

namespace Mod3DynamicPlanet
{
	/// <summary>
	/// THE ROCKET DOOR IS A REAL EXTERIOR DOOR.
	///
	/// A habitat module's door is not a door. <c>ClustercraftExteriorDoor.SetTarget</c> links two
	/// <c>NavTeleporter</c>s (ClustercraftExteriorDoor), the cabin is a world of its own,
	/// and no gas ever crosses: a duplicant steps out onto Mars and the cabin air never meets the
	/// planet. So every time a duplicant goes through, this does what an opened hatch would do:
	/// the gas in the cells just inside the hull door trades places with the gas in the module's
	/// own footprint in the world the rocket stands in. Outside is a reservoir, so the chamber ends
	/// up holding the planet's air at the planet's density and temperature, and the planet receives
	/// the chamber's. That is the infinite-outside limit of Stationeers' <c>AtmosphereHelper.Mix</c>
	/// (AtmosphereHelper), done as a swap because an ONI cell has no per-cell blend to
	/// write.
	///
	/// THE SWAP IS PER SPECIES AND GOES THROUGH THE SIM, so nothing is created or destroyed. For each
	/// species a source cell holds (its gas mixture and its vanilla PhaseEntry), a
	/// <c>SimMessages.ConsumeMass</c> takes it -- from the mixture for a promoted cell, from the
	/// PhaseEntry otherwise (custom SimDLL sim/emitters.h RemoveMassFromCell) -- and its callback
	/// hands the exact kilograms, at the temperature they left with, to <c>SimMessages.EmitMass</c>
	/// on the other side (simdll.cpp ApplyMassEmission mixes it into a promoted cell by heat
	/// capacity). Mars night cold arrives because the outside cell is cold; nothing is set by hand.
	///
	/// ONE MECHANISM FOR EVERY ROCKET. The registry is fed by one postfix on <c>SetTarget</c>, which
	/// every habitat module of either size runs on spawn and on load, and the crossing is caught at
	/// the one place a duplicant's teleport begins, <c>NavTeleportTransitionLayer.BeginTransition</c>
	/// (installed on duplicants only, BaseMinionConfig). In flight the link is broken
	/// (ClustercraftExteriorDoor.OnLaunch), so nobody crosses and nothing runs.
	///
	/// A SWAP IS ITS OWN INVERSE, so two duplicants one behind the other would put the cabin air
	/// straight back. One opening covers every crossing of that door within
	/// <see cref="OpenWindowSeconds"/>.
	/// </summary>
	public static class ExteriorDoorAir
	{
		/// <summary>How long one opening of the door lasts, in game seconds.</summary>
		public const float OpenWindowSeconds = 1.0f;

		/// <summary>The most cell pairs one opening trades (the lander's chamber is 2 x 4).</summary>
		public const int MaxPairs = 8;

		/// <summary>Openings that moved gas, since the game started. The LANDER rig reads it.</summary>
		public static int Openings { get; private set; }

		/// <summary>Kilograms sent from inside to outside and from outside to inside, all openings and
		/// every <see cref="LanderHatchMirror"/> mix.</summary>
		public static double KgOut { get; private set; }
		public static double KgIn { get; private set; }
		/// <summary>The same parcels as energy, kg x shc x the temperature they left with, in kJ.</summary>
		public static double KJOut { get; private set; }
		public static double KJIn { get; private set; }
		/// <summary>Kilograms a refused emission put back into the cell they were taken from.</summary>
		public static double KgRefunded { get; private set; }
		/// <summary>Emissions the sim refused (each one re-sent, never dropped).</summary>
		public static int Refusals { get; private set; }

		private static readonly HashSet<ClustercraftExteriorDoor> doors = new HashSet<ClustercraftExteriorDoor>();
		private static readonly Dictionary<ClustercraftExteriorDoor, float> lastOpen =
			new Dictionary<ClustercraftExteriorDoor, float>();

		private static readonly ushort[] species = new ushort[GasMixtureFacade.MaxSpeciesPerCell];
		private static readonly float[] speciesKg = new float[GasMixtureFacade.MaxSpeciesPerCell];

		internal static void Register(ClustercraftExteriorDoor door)
		{
			doors.Add(door);
		}

		internal static void Unregister(ClustercraftExteriorDoor door)
		{
			doors.Remove(door);
			lastOpen.Remove(door);
		}

		/// <summary>True when <paramref name="cell"/> is either end of a registered rocket hatch.</summary>
		internal static bool IsHatchCell(int cell)
		{
			foreach (ClustercraftExteriorDoor door in doors)
			{
				if (door != null && door.HasTargetWorld()
					&& (cell == door.GetComponent<NavTeleporter>().GetCell() || cell == door.TargetCell()))
				{
					return true;
				}
			}
			return false;
		}

		internal static void OnTeleportBegins(int sourceCell)
		{
			foreach (ClustercraftExteriorDoor door in doors)
			{
				if (door == null || !door.HasTargetWorld())
				{
					continue;
				}
				int outside = door.GetComponent<NavTeleporter>().GetCell();
				int inside = door.TargetCell();
				if (sourceCell != outside && sourceCell != inside)
				{
					continue;
				}
				// A hatch that is a real door (LanderAirlockHatch) carries the gas itself when it opens,
				// onto cells that hold the surface's air (LanderHatchMirror); a swap here
				// would trade the same air twice.
				if (IsDoorHatch(inside))
				{
					return;
				}
				float now = GameClock.Instance.GetTime();
				if (lastOpen.TryGetValue(door, out float last) && now - last < OpenWindowSeconds)
				{
					return;
				}
				// Recorded only for an opening that moved gas. A shut door on the far side reads as
				// solid, so its crossing attempt trades nothing and must not start the window.
				if (Open(door, inside, outside))
				{
					lastOpen[door] = now;
				}
				return;
			}
		}

		/// <summary>The landed, linked rocket door whose cabin end is <paramref name="hatchCell"/>, or null.</summary>
		internal static ClustercraftExteriorDoor DoorFor(int hatchCell)
		{
			foreach (ClustercraftExteriorDoor door in doors)
			{
				if (door != null && door.HasTargetWorld() && door.TargetCell() == hatchCell)
				{
					return door;
				}
			}
			return null;
		}

		/// <summary>The landed, linked rocket door whose target is the interior world <paramref name="worldId"/>, or
		/// null (in flight, or no landed door).</summary>
		internal static ClustercraftExteriorDoor DoorIntoWorld(int worldId)
		{
			foreach (ClustercraftExteriorDoor door in doors)
			{
				if (door != null && door.HasTargetWorld() && door.GetTargetWorld() != null
					&& door.GetTargetWorld().id == worldId)
				{
					return door;
				}
			}
			return null;
		}

		private static bool IsDoorHatch(int cell)
		{
			GameObject go = Grid.Objects[cell, (int)ObjectLayer.Building];
			return go != null && go.GetComponent<Door>() != null && go.GetComponent<ClustercraftInteriorDoor>() != null;
		}

		private static bool Open(ClustercraftExteriorDoor door, int insideStart, int outsideStart)
		{
			List<int> inside = InsideCells(insideStart);
			List<int> outside = OutsideCells(door, outsideStart);
			int pairs = Mathf.Min(inside.Count, outside.Count);
			if (pairs == 0)
			{
				Debug.Log("[Mod3DynamicPlanet] DOOR-AIR door=" + door.GetMyWorldId() + " pairs=0 inside="
					+ inside.Count + " outside=" + outside.Count);
				return false;
			}
			int sent = 0;
			for (int i = 0; i < pairs; i++)
			{
				sent += SendAll(inside[i], outside[i], true);
				sent += SendAll(outside[i], inside[i], false);
			}
			Openings++;
			Debug.Log("[Mod3DynamicPlanet] DOOR-AIR door=" + door.GetMyWorldId() + " opening=" + Openings
				+ " pairs=" + pairs + " consumes=" + sent + " outside0=" + outside[0] + " "
				+ Grid.Element[outside[0]].id + " " + Grid.Mass[outside[0]].ToString("0.###") + "kg "
				+ Grid.Temperature[outside[0]].ToString("0.0") + "K");
			return true;
		}

		/// <summary>The cabin cells nearest the hull door, breadth first, never through a solid
		/// cell (a closed Mechanized Airlock is solid, so a closed inner door bounds the chamber).</summary>
		private static List<int> InsideCells(int start)
		{
			var cells = new List<int>(MaxPairs);
			if (!OpenGas(start))
			{
				return cells;
			}
			var seen = new HashSet<int> { start };
			var queue = new Queue<int>();
			queue.Enqueue(start);
			while (queue.Count > 0 && cells.Count < MaxPairs)
			{
				int cell = queue.Dequeue();
				cells.Add(cell);
				foreach (int next in new[] { Grid.CellAbove(cell), Grid.CellBelow(cell), Grid.CellLeft(cell), Grid.CellRight(cell) })
				{
					if (Grid.IsValidCell(next) && Grid.WorldIdx[next] == Grid.WorldIdx[start]
						&& seen.Add(next) && OpenGas(next))
					{
						queue.Enqueue(next);
					}
				}
			}
			return cells;
		}

		/// <summary>
		/// Find gas cells within the habitat module footprint in its exterior world, ordered by distance
		/// to the door's teleporter cell. Compute the footprint from offsets rather than
		/// GetOccupiedGridCells. That array is populated by UpdateOccupiedArea, which returns early when
		/// OccupyArea has no object layers, as habitat modules do. These are the same cells
		/// UpdateOccupiedArea would otherwise store.
		/// </summary>
		internal static List<int> OutsideCells(ClustercraftExteriorDoor door, int start)
		{
			var cells = new List<int>();
			OccupyArea area = door.GetComponent<OccupyArea>();
			if (area == null)
			{
				return cells;
			}
			int origin = Grid.PosToCell(door);
			foreach (CellOffset offset in area.OccupiedCellsOffsets)
			{
				int cell = Grid.OffsetCell(origin, offset);
				if (OpenGas(cell))
				{
					cells.Add(cell);
				}
			}
			Grid.CellToXY(start, out int sx, out int sy);
			cells.Sort((a, b) =>
			{
				Grid.CellToXY(a, out int ax, out int ay);
				Grid.CellToXY(b, out int bx, out int by);
				int da = (ax - sx) * (ax - sx) + (ay - sy) * (ay - sy);
				int db = (bx - sx) * (bx - sx) + (by - sy) * (by - sy);
				return da != db ? da.CompareTo(db) : a.CompareTo(b);
			});
			if (cells.Count > MaxPairs)
			{
				cells.RemoveRange(MaxPairs, cells.Count - MaxPairs);
			}
			return cells;
		}

		/// <summary>Not solid and not liquid: gas, a promoted mixture cell (reads Vacuum) or vacuum.
		/// Liquids stay where they are for now.</summary>
		internal static bool OpenGas(int cell)
		{
			return Grid.IsValidCell(cell) && !Grid.Solid[cell] && !Grid.Element[cell].IsLiquid
				&& !Grid.Element[cell].IsSolid;
		}

		/// <summary>Asks the sim to take every gas species out of <paramref name="from"/> and give
		/// it to <paramref name="to"/>. Returns how many consumes were sent.</summary>
		private static int SendAll(int from, int to, bool outward)
		{
			int sent = 0;
			int n = GasMixtureFacade.ReadComposition(from, species, speciesKg);
			for (int i = 0; i < n; i++)
			{
				if (speciesKg[i] > 0f && species[i] < ElementLoader.elements.Count)
				{
					Consume(from, to, ElementLoader.elements[species[i]].id, speciesKg[i], outward);
					sent++;
				}
			}
			Element vanilla = Grid.Element[from];
			if (vanilla.IsGas && Grid.Mass[from] > 0f)
			{
				Consume(from, to, vanilla.id, Grid.Mass[from], outward);
				sent++;
			}
			return sent;
		}

		internal static void Consume(int from, int to, SimHashes element, float kg, bool outward)
		{
			var handle = Game.Instance.massConsumedCallbackManager.Add(OnConsumed, new Transfer(from, to, outward),
				"Mod3ExteriorDoorAir");
			SimMessages.ConsumeMass(from, element, kg, 1, 1, handle.index);
		}

		private static void OnConsumed(Sim.MassConsumedCallback info, object data)
		{
			if (!(info.mass > 0f))
			{
				return;
			}
			var transfer = (Transfer)data;
			Emit(new Parcel(transfer.From, transfer.To, transfer.Outward, info.elemIdx, info.mass, info.temperature,
				info.diseaseIdx, info.diseaseCount));
		}

		/// <summary>Emits a parcel with a callback. With callbackIdx -1 the sim dropped a refused emission
		/// (custom SimDLL simdll.cpp ApplyMassEmission: the !ok branch returns without placing the mass
		/// when DisplaceGasFromDrain, cellmod.h:344, cannot clear a cell holding another gas), so the
		/// swap deleted gas (O2 into the CO2 cell 13195, 0.0708 + 0.0478 + 0.0261 kg).</summary>
		private static void Emit(Parcel parcel)
		{
			parcel.Handle = Game.Instance.massEmitCallbackManager.Add(OnEmitted, parcel, "Mod3ExteriorDoorAir");
			SimMessages.EmitMass(parcel.Target, parcel.ElemIdx, parcel.Kg, parcel.TemperatureK, parcel.DiseaseIdx,
				parcel.DiseaseCount, parcel.Handle.index);
		}

		/// <summary>The sim does not release emit callbacks (Game reads them with GetItem), so
		/// each parcel releases its own. A refused parcel goes back to the cell it was taken from; a refused
		/// refund tries the far side again, one try per sim frame, until a cell takes it. Nothing is
		/// dropped.</summary>
		private static void OnEmitted(Sim.MassEmittedCallback info, object data)
		{
			var parcel = (Parcel)data;
			Game.Instance.massEmitCallbackManager.Release(parcel.Handle, "Mod3ExteriorDoorAir");
			if (info.suceeded != 0)
			{
				if (parcel.Target == parcel.To)
				{
					double kj = (double)parcel.Kg * ElementLoader.elements[parcel.ElemIdx].specificHeatCapacity * parcel.TemperatureK;
					if (parcel.Outward)
					{
						KgOut += parcel.Kg;
						KJOut += kj;
					}
					else
					{
						KgIn += parcel.Kg;
						KJIn += kj;
					}
				}
				else
				{
					KgRefunded += parcel.Kg;
				}
				return;
			}
			Refusals++;
			parcel.Target = parcel.Target == parcel.To ? parcel.From : parcel.To;
			Emit(parcel);
		}

		private sealed class Parcel
		{
			public readonly int From;
			public readonly int To;
			public readonly bool Outward;
			public readonly ushort ElemIdx;
			public readonly float Kg;
			public readonly float TemperatureK;
			public readonly byte DiseaseIdx;
			public readonly int DiseaseCount;
			public int Target;
			public HandleVector<Game.ComplexCallbackInfo<Sim.MassEmittedCallback>>.Handle Handle;

			public Parcel(int from, int to, bool outward, ushort elemIdx, float kg, float temperatureK, byte diseaseIdx,
				int diseaseCount)
			{
				From = from;
				To = to;
				Outward = outward;
				ElemIdx = elemIdx;
				Kg = kg;
				TemperatureK = temperatureK;
				DiseaseIdx = diseaseIdx;
				DiseaseCount = diseaseCount;
				Target = to;
			}
		}

		private sealed class Transfer
		{
			public readonly int From;
			public readonly int To;
			public readonly bool Outward;

			public Transfer(int from, int to, bool outward)
			{
				From = from;
				To = to;
				Outward = outward;
			}
		}
	}

	[HarmonyPatch(typeof(ClustercraftExteriorDoor), nameof(ClustercraftExteriorDoor.SetTarget))]
	internal static class ClustercraftExteriorDoor_SetTarget
	{
		private static void Postfix(ClustercraftExteriorDoor __instance)
		{
			ExteriorDoorAir.Register(__instance);
		}
	}

	[HarmonyPatch(typeof(ClustercraftExteriorDoor), "OnCleanUp")]
	internal static class ClustercraftExteriorDoor_OnCleanUp
	{
		private static void Prefix(ClustercraftExteriorDoor __instance)
		{
			ExteriorDoorAir.Unregister(__instance);
		}
	}

	/// <summary>
	/// A DOOR ON THE FAR SIDE OF THE HATCH IS WAITED FOR, AS IT IS ON FOOT. The lander's airlock puts
	/// its exterior Mechanized Airlock on the cell the hull teleporter lands on. Walking, a duplicant
	/// waits at a shut door because <c>DoorTransitionLayer.BeginTransition</c> looks for doors in the
	/// cell the step ends in, <c>PosToCell + (transition.x, transition.y)</c>. A teleport step's
	/// offset is still (0, 0) at that point -- the door layer runs before
	/// <c>NavTeleportTransitionLayer</c> (BaseMinionConfig vs:407), which is what fills it
	/// in -- so a duplicant coming home from Mars landed inside a shut door without waiting.
	///
	/// The prefix fills the offset in first, exactly as the teleport layer will
	/// (NavTeleportTransitionLayer), so the door layer sees the real destination: the door
	/// opens or, in Mod 5's Logic mode, takes the press and holds the duplicant until the program
	/// opens it. Only for rocket hatches in the registry; every other step is untouched.
	///
	/// While the door layer holds a duplicant it sets the waiting step's start back to the
	/// original's, Teleport, and the teleport layer after it would then move the duplicant through
	/// the shut door anyway. So the postfix makes a held teleport an idle step in place (start and
	/// end the duplicant's own nav type, no offset). The original step is restored by the door layer
	/// when the door opens (TransitionDriver.InterruptOverrideLayer.UpdateTransition).
	/// </summary>
	[HarmonyPatch(typeof(DoorTransitionLayer), nameof(DoorTransitionLayer.BeginTransition))]
	internal static class DoorTransitionLayer_BeginTransition
	{
		private static readonly AccessTools.FieldRef<TransitionDriver.InterruptOverrideLayer, Navigator.ActiveTransition>
			original = AccessTools.FieldRefAccess<TransitionDriver.InterruptOverrideLayer, Navigator.ActiveTransition>(
				"originalTransition");

		private static void Prefix(DoorTransitionLayer __instance, Navigator navigator,
			Navigator.ActiveTransition transition, out bool __state)
		{
			__state = false;
			if (transition.start != NavType.Teleport || original(__instance) != null)
			{
				return;
			}
			int cell = Grid.PosToCell(navigator);
			if (!ExteriorDoorAir.IsHatchCell(cell)
				|| !navigator.NavGrid.teleportTransitions.TryGetValue(cell, out int target))
			{
				return;
			}
			Grid.CellToXY(cell, out int x, out int y);
			Grid.CellToXY(target, out int tx, out int ty);
			transition.x = tx - x;
			transition.y = ty - y;
			__state = true;
		}

		private static void Postfix(DoorTransitionLayer __instance, Navigator navigator,
			Navigator.ActiveTransition transition, bool __state)
		{
			if (__state && original(__instance) != null)
			{
				transition.start = navigator.CurrentNavType;
				transition.end = navigator.CurrentNavType;
				transition.x = 0;
				transition.y = 0;
			}
		}
	}

	[HarmonyPatch(typeof(NavTeleportTransitionLayer), nameof(NavTeleportTransitionLayer.BeginTransition))]
	internal static class NavTeleportTransitionLayer_BeginTransition
	{
		private static void Postfix(Navigator navigator, Navigator.ActiveTransition transition)
		{
			if (transition.start == NavType.Teleport)
			{
				ExteriorDoorAir.OnTeleportBegins(Grid.PosToCell(navigator));
			}
		}
	}
}
