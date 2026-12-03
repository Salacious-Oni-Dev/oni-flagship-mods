using System.Collections.Generic;
using HarmonyLib;
using KSerialization;
using OniFramework;
using STRINGS;
using UnityEngine;

namespace Mod6RocketInteriors
{
	/// <summary>
	/// A door that is its own suit checkpoint: a side-panel checkbox on the Rocket Hatch
	/// and on the habitat's 2-tall rocket door (<c>ClustercraftInteriorDoor</c>), off by default. Ticked, a
	/// duplicant leaving the habitat through it takes an Atmo Suit, and one coming back hands it in, from
	/// any Atmo Suit Dock in the habitat; no checkpoint building and no docks lined up beside the door.
	///
	/// It is the vanilla checkpoint's own machinery, not a copy of its rules. <see cref="SuitMarker"/>
	/// keeps its state in <c>Grid.SuitMarker</c> at one cell (Grid), and the pathfinder
	/// (MinionPathFinderAbilities) and <c>SuitWearer.ReserveSuits</c> (SuitWearer.cs) read only
	/// that cell, its flags and the static <c>SuitMarker.DoesTraversalDirectionRequireSuit</c>. This
	/// registers the door's cell there and fills it the way <c>SuitMarker.Update</c> does. Two things do
	/// not fit vanilla and are the whole of the difference:
	/// <list type="bullet">
	/// <item>DIRECTION. Vanilla compares columns only (SuitMarker.cs, the static
	/// <c>DoesTraversalDirectionRequireSuit</c>), so a floor or roof hatch, crossed vertically, would read
	/// as one fixed side. Unused <c>Grid.SuitMarker.Flags</c> bits mark this door's cell, and one prefix
	/// on that static (the single point every reader goes through) answers by row for a hatch and by
	/// world for the rocket door, whose way out is a teleport to the outside world.</item>
	/// <item>DOCKS. Vanilla takes docks lined up in the marker's row (<c>SuitMarker.GetAttachedLockers</c>);
	/// a hatch's row is deck plating. This takes every Atmo Suit Dock in the habitat's rows (the whole
	/// interior when the craft has no decks).</item>
	/// </list>
	/// The equip and unequip reactions are vanilla's (<c>SuitMarker.EquipSuitReactable</c>,
	/// <c>UnequipSuitReactable</c>): same chore type, same 2.8 s animation, same locker calls.
	/// </summary>
	[SerializationConfig(MemberSerialization.OptIn)]
	public sealed class SuitCheckpointDoor : KMonoBehaviour, ICheckboxControl, ISim1000ms
	{
		/// <summary>This cell is ours: the direction is decided by <see cref="RequiresSuit"/>.</summary>
		internal const Grid.SuitMarker.Flags Mine = (Grid.SuitMarker.Flags)0x20;
		/// <summary>With <see cref="Mine"/>: the suited side is above the cell.</summary>
		internal const Grid.SuitMarker.Flags SuitUp = (Grid.SuitMarker.Flags)0x40;
		/// <summary>With <see cref="Mine"/>: the suited side is below the cell.</summary>
		internal const Grid.SuitMarker.Flags SuitDown = (Grid.SuitMarker.Flags)0x80;
		// Mine with neither: the suited side is another world (the rocket door's teleport out).

		private const string SuitLockerId = "SuitLocker";
		private const string Prefix = "STRINGS.UI.UISIDESCREENS.MOD6SUITCHECKPOINT.";

		internal static void Install()
		{
			Strings.Add(Prefix + "TITLE", "Suit Checkpoint");
			Strings.Add(Prefix + "LABEL", "Suit checkpoint");
			Strings.Add(Prefix + "TOOLTIP",
				"Duplicants leaving the habitat through this door put on an Atmo Suit from any Atmo Suit Dock "
				+ "in the habitat, and take it off again on the way back in. Leave it off on the hatches "
				+ "between modules: a duplicant past the habitat is already suited.");
		}

		[Serialize] private bool enabled;

		/// <summary>The cell registered in Grid's suit markers, or -1.</summary>
		private int markerCell = -1;
		private Grid.SuitMarker.Flags flags;
		private Reactable equipReactable;
		private Reactable unequipReactable;
		private KAnimFile interactAnim;

		public bool IsCheckpoint => enabled;
		public int MarkerCell => markerCell;

		public string CheckboxTitleKey => Prefix + "TITLE";
		public string CheckboxLabel => Strings.Get(Prefix + "LABEL").String;
		public string CheckboxTooltip => Strings.Get(Prefix + "TOOLTIP").String;

		public bool GetCheckboxValue()
		{
			return enabled;
		}

		public void SetCheckboxValue(bool value)
		{
			enabled = value;
			Refresh();
		}

		protected override void OnSpawn()
		{
			base.OnSpawn();
			interactAnim = Assets.GetAnim("anim_equip_clothing_kanim");
			Refresh();
		}

		protected override void OnCleanUp()
		{
			Unregister();
			base.OnCleanUp();
		}

		/// <summary>
		/// Registers or drops the cell to match the checkbox. A hatch needs the deck layout to know which
		/// side is outside; without one it stays a plain hatch.
		/// </summary>
		private void Refresh()
		{
			Unregister();
			if (!enabled || !TryResolve(out int cell, out Grid.SuitMarker.Flags side))
			{
				return;
			}
			if (Grid.HasSuitMarker[cell])
			{
				FrameworkLog.Warn("Mod6RocketInteriors: suit checkpoint at cell " + cell + " already has a suit marker; not registering.");
				return;
			}
			markerCell = cell;
			flags = Grid.SuitMarker.Flags.Operational | Mine | side;
			Grid.RegisterSuitMarker(cell);
			equipReactable = new EquipReactable(this);
			unequipReactable = new UnequipReactable(this);
			UpdateCounts();
		}

		private void Unregister()
		{
			equipReactable?.Cleanup();
			unequipReactable?.Cleanup();
			equipReactable = null;
			unequipReactable = null;
			if (markerCell >= 0 && Grid.HasSuitMarker[markerCell])
			{
				Grid.UnregisterSuitMarker(markerCell);
			}
			markerCell = -1;
		}

		/// <summary>
		/// The rocket door's cell is its teleporter's (ClustercraftInteriorDoorConfig, one cell in from
		/// the hull), where the path leaves the world. A hatch's is its own; outside is away from the habitat.
		/// </summary>
		private bool TryResolve(out int cell, out Grid.SuitMarker.Flags side)
		{
			side = 0;
			NavTeleporter teleporter = GetComponent<NavTeleporter>();
			if (teleporter != null)
			{
				cell = teleporter.GetCell();
				return Grid.IsValidCell(cell);
			}
			cell = Grid.PosToCell(this);
			RocketDeckLayout layout = Layout();
			if (layout == null || !layout.Initialised)
			{
				return false;
			}
			int row = Grid.CellRow(cell);
			if (row >= layout.HabitatTop)
			{
				side = SuitUp;
				return true;
			}
			if (row <= layout.HabitatBottom)
			{
				side = SuitDown;
				return true;
			}
			return false;
		}

		private RocketDeckLayout Layout()
		{
			WorldContainer world = ClusterManager.Instance.GetWorld(this.GetMyWorldId());
			return world == null ? null : world.GetComponent<RocketDeckLayout>();
		}

		/// <summary>The suited side of a marker cell this mod registered. Called from the pathfinder threads.</summary>
		internal static bool RequiresSuit(int source_cell, int dest_cell, Grid.SuitMarker.Flags f)
		{
			if ((f & SuitUp) != 0)
			{
				return Grid.CellRow(dest_cell) > Grid.CellRow(source_cell);
			}
			if ((f & SuitDown) != 0)
			{
				return Grid.CellRow(dest_cell) < Grid.CellRow(source_cell);
			}
			return Grid.WorldIdx[dest_cell] != Grid.WorldIdx[source_cell];
		}

		public void Sim1000ms(float dt)
		{
			if (markerCell >= 0)
			{
				UpdateCounts();
			}
		}

		/// <summary>Every enabled Atmo Suit Dock in the habitat's rows of this world, each once. A dock is the vanilla
		/// SuitLocker or a registered copy of it: Mod 3's lander gating stamps the cabin's docks as Mod3LanderSuitLocker
		/// (<see cref="PrefabAliases"/>), and an exact id match found none.</summary>
		private void GatherLockers(List<SuitLocker> into)
		{
			WorldContainer world = ClusterManager.Instance.GetWorld(this.GetMyWorldId());
			if (world == null)
			{
				return;
			}
			int x0 = world.WorldOffset.x;
			int x1 = x0 + world.Width - 1;
			int y0 = world.WorldOffset.y;
			int y1 = y0 + world.Height - 1;
			RocketDeckLayout layout = world.GetComponent<RocketDeckLayout>();
			if (layout != null && layout.Initialised)
			{
				y0 = layout.HabitatBottom;
				y1 = layout.HabitatTop;
			}
			for (int y = y0; y <= y1; y++)
			{
				for (int x = x0; x <= x1; x++)
				{
					GameObject go = Grid.Objects[Grid.XYToCell(x, y), (int)ObjectLayer.Building];
					if (go == null)
					{
						continue;
					}
					KPrefabID pid = go.GetComponent<KPrefabID>();
					SuitLocker locker = go.GetComponent<SuitLocker>();
					if (pid == null || locker == null || !IsSuitLocker(pid.PrefabTag.Name) || into.Contains(locker))
					{
						continue;
					}
					Operational op = go.GetComponent<Operational>();
					if (op == null || op.GetFlag(BuildingEnabledButton.EnabledFlag))
					{
						into.Add(locker);
					}
				}
			}
		}

		private static bool IsSuitLocker(string prefabId)
		{
			return prefabId == SuitLockerId || (PrefabAliases.TryGetBase(prefabId, out string baseId) && baseId == SuitLockerId);
		}

		/// <summary><c>SuitMarker.Update</c>'s counts (SuitMarker.cs), from the habitat's docks.</summary>
		private void UpdateCounts()
		{
			var lockers = new List<SuitLocker>();
			GatherLockers(lockers);
			int empty = 0;
			int charged = 0;
			foreach (SuitLocker l in lockers)
			{
				if (l.CanDropOffSuit())
				{
					empty++;
				}
				if (l.GetPartiallyChargedOutfit() != null)
				{
					charged++;
				}
			}
			Grid.UpdateSuitMarker(markerCell, charged, empty, flags, PathFinder.PotentialPath.Flags.HasAtmoSuit);
		}

		/// <summary>Whether a transition starting now leaves for the suited side.</summary>
		private bool Outbound(GameObject reactor, Navigator.ActiveTransition t)
		{
			if (Grid.PosToCell(reactor) != markerCell)
			{
				return false;
			}
			if ((flags & SuitUp) != 0)
			{
				return t.navGridTransition.y > 0;
			}
			if ((flags & SuitDown) != 0)
			{
				return t.navGridTransition.y < 0;
			}
			return t.start == NavType.Teleport || t.end == NavType.Teleport;
		}

		private bool Inbound(GameObject reactor, Navigator.ActiveTransition t)
		{
			if (Grid.PosToCell(reactor) != markerCell)
			{
				return false;
			}
			if ((flags & SuitUp) != 0)
			{
				return t.navGridTransition.y < 0;
			}
			if ((flags & SuitDown) != 0)
			{
				return t.navGridTransition.y > 0;
			}
			return t.start != NavType.Teleport && t.end != NavType.Teleport;
		}

		/// <summary>SuitMarker.SuitMarkerReactable: the shared 2.8 s animation and chore-type gate.</summary>
		private abstract class CheckpointReactable : Reactable
		{
			protected readonly SuitCheckpointDoor door;
			private float startTime;

			protected CheckpointReactable(string id, SuitCheckpointDoor door)
				: base(door.gameObject, id, Db.Get().ChoreTypes.SuitMarker, 3, 1)
			{
				this.door = door;
			}

			public override bool InternalCanBegin(GameObject new_reactor, Navigator.ActiveTransition transition)
			{
				if (reactor != null)
				{
					return false;
				}
				if (door == null || door.markerCell < 0)
				{
					Cleanup();
					return false;
				}
				return Wants(new_reactor, transition);
			}

			protected abstract bool Wants(GameObject reactor, Navigator.ActiveTransition transition);
			protected abstract void Run();
			protected abstract void Renew();

			protected override void InternalBegin()
			{
				startTime = Time.time;
				KBatchedAnimController anim = reactor.GetComponent<KBatchedAnimController>();
				anim.AddAnimOverrides(door.interactAnim, 1f);
				anim.Play("working_pre");
				anim.Queue("working_loop");
				anim.Queue("working_pst");
				Renew();
			}

			public override void Update(float dt)
			{
				if (Time.time - startTime > 2.8f)
				{
					if (reactor != null && door != null)
					{
						reactor.GetComponent<KBatchedAnimController>().RemoveAnimOverrides(door.interactAnim);
						Run();
					}
					Cleanup();
				}
			}

			protected override void InternalEnd()
			{
				if (reactor != null && door != null)
				{
					reactor.GetComponent<KBatchedAnimController>().RemoveAnimOverrides(door.interactAnim);
				}
			}

			protected override void InternalCleanup()
			{
			}
		}

		/// <summary>SuitMarker.EquipSuitReactable, with the dock list from the habitat.</summary>
		private sealed class EquipReactable : CheckpointReactable
		{
			public EquipReactable(SuitCheckpointDoor door)
				: base("Mod6EquipSuitReactable", door)
			{
			}

			protected override bool Wants(GameObject r, Navigator.ActiveTransition t)
			{
				return !r.GetComponent<MinionIdentity>().GetEquipment().IsSlotOccupied(Db.Get().AssignableSlots.Suit)
					&& door.Outbound(r, t);
			}

			protected override void Renew()
			{
				door.equipReactable = new EquipReactable(door);
			}

			protected override void Run()
			{
				var lockers = new List<SuitLocker>();
				door.GatherLockers(lockers);
				SuitLocker best = null;
				foreach (SuitLocker l in lockers)
				{
					float score = l.GetSuitScore();
					if (score >= 1f)
					{
						best = l;
						break;
					}
					if (best == null || score > best.GetSuitScore())
					{
						best = l;
					}
				}
				if (best != null)
				{
					best.EquipTo(reactor.GetComponent<MinionIdentity>().GetEquipment());
					reactor.GetSMI<SuitWearer.Instance>()?.UnreserveSuits();
					door.UpdateCounts();
				}
			}
		}

		/// <summary>SuitMarker.UnequipSuitReactable: hand the suit to an empty dock, or drop it as vanilla does.</summary>
		private sealed class UnequipReactable : CheckpointReactable
		{
			public UnequipReactable(SuitCheckpointDoor door)
				: base("Mod6UnequipSuitReactable", door)
			{
			}

			protected override bool Wants(GameObject r, Navigator.ActiveTransition t)
			{
				Navigator nav = r.GetComponent<Navigator>();
				return r.GetComponent<MinionIdentity>().GetEquipment().IsSlotOccupied(Db.Get().AssignableSlots.Suit)
					&& nav != null && (nav.flags & PathFinder.PotentialPath.Flags.HasAtmoSuit) != 0
					&& door.Inbound(r, t);
			}

			protected override void Renew()
			{
				door.unequipReactable = new UnequipReactable(door);
			}

			protected override void Run()
			{
				Navigator nav = reactor.GetComponent<Navigator>();
				Equipment equipment = reactor.GetComponent<MinionIdentity>().GetEquipment();
				if (nav != null && (nav.flags & PathFinder.PotentialPath.Flags.HasAtmoSuit) != 0)
				{
					var lockers = new List<SuitLocker>();
					door.GatherLockers(lockers);
					SuitLocker free = lockers.Find(l => l.CanDropOffSuit());
					if (free != null)
					{
						free.UnequipFrom(equipment);
						nav.GetSMI<SuitWearer.Instance>()?.UnreserveSuits();
						door.UpdateCounts();
						return;
					}
				}
				Assignable suit = equipment.GetAssignable(Db.Get().AssignableSlots.Suit);
				if (suit != null)
				{
					suit.Unassign();
					var note = new Notification(MISC.NOTIFICATIONS.SUIT_DROPPED.NAME, NotificationType.BadMinor,
						(notes, data) => MISC.NOTIFICATIONS.SUIT_DROPPED.TOOLTIP);
					suit.GetComponent<Notifier>().Add(note);
				}
			}
		}
	}

	/// <summary>The one upstream point: every suit-direction question (pathfinder, reservations) asks this static.</summary>
	[HarmonyPatch(typeof(SuitMarker), nameof(SuitMarker.DoesTraversalDirectionRequireSuit),
		new[] { typeof(int), typeof(int), typeof(Grid.SuitMarker.Flags) })]
	internal static class SuitMarker_DoesTraversalDirectionRequireSuit
	{
		private static bool Prefix(int source_cell, int dest_cell, Grid.SuitMarker.Flags flags, ref bool __result)
		{
			if ((flags & SuitCheckpointDoor.Mine) == 0)
			{
				return true;
			}
			__result = SuitCheckpointDoor.RequiresSuit(source_cell, dest_cell, flags);
			return false;
		}
	}

	/// <summary>The habitat's 2-tall rocket door gets the checkbox too.</summary>
	[HarmonyPatch(typeof(ClustercraftInteriorDoorConfig), nameof(ClustercraftInteriorDoorConfig.CreatePrefab))]
	internal static class ClustercraftInteriorDoorConfig_CreatePrefab
	{
		private static void Postfix(GameObject __result)
		{
			__result.AddOrGet<SuitCheckpointDoor>();
		}
	}
}
