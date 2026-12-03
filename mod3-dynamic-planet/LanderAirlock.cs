using System.Collections.Generic;
using OniFramework;
using UnityEngine;

namespace Mod3DynamicPlanet
{
	/// <summary>
	/// Wires the lander's airlock console once the cabin has been stamped.
	///
	/// The template places the parts in templates/interiors/marsLanderInterior.yaml, but it cannot carry
	/// what joins them: the console's board is text and its links are instance ids minted at the
	/// stamp (TemplateLoader.PlaceBuilding applies only amounts and three numeric other_values keys,
	/// TemplateLoader). So this runs from <see cref="LandedRocketSpec.InteriorReady"/> and
	/// sets them through <see cref="BuildingSettings"/>, which Mod 5 answers for its console ("board",
	/// "link"). Mod 3 references no other mod's assembly. Without Mod 5 or Mod 1 the parts never stamp
	/// and the log line says so.
	/// </summary>
	internal static class LanderAirlock
	{
		// Template coordinates, as in make-lander-interior.py -- keep both in step. The hatch
		// (LanderAirlockHatch, which carries ClustercraftInteriorDoor) is the anchor: it is the one
		// entity whose template position is known from the world it stands in. It is also the
		// airlock's outer door.
		private static readonly Vector2I HullDoor = new Vector2I(-7, -4);
		internal static readonly Vector2I ExteriorDoor = HullDoor;
		internal static readonly Vector2I InteriorDoor = new Vector2I(-4, -4);
		/// <summary>The interior vent: drains the chamber into the store and fills it back (Mod3 0.5.98,
		/// make-lander-interior.py THE ADVANCED AIRLOCK).</summary>
		private static readonly Vector2I Vent = new Vector2I(-6, -4);
		/// <summary>The airlock vent cell, for MarsAirlockProbe.</summary>
		internal static Vector2I VentAt => Vent;
		/// <summary>The exterior vent: empties the chamber's outside air to the wall port (LanderAirlockPort).</summary>
		internal static readonly Vector2I ExteriorVent = new Vector2I(-6, -3);
		internal static readonly Vector2I Sensor = new Vector2I(-5, -3);
		/// <summary>The chamber's six gas cells, between the two doors and under the floor row y=-1
		/// (the layout: the step tile at (-4, -2) closes the inner door's side).</summary>
		internal static readonly Vector2I[] Chamber =
		{
			new Vector2I(-6, -4), new Vector2I(-5, -4), new Vector2I(-6, -3), new Vector2I(-5, -3),
			new Vector2I(-6, -2), new Vector2I(-5, -2),
		};
		/// <summary>In the chamber's top cell, above the sensor.</summary>
		private static readonly Vector2I Console = new Vector2I(-5, -2);
		/// <summary>The console cell, for MarsAirlockProbe.</summary>
		internal static Vector2I ConsoleAt => Console;

		// Mod 5's console settings (Ic10ConsoleSettings: "board" takes a board id, "link" a building).
		private const string BoardKey = "board";
		private const string LinkKey = "link";
		private const string PressureInternalKey = "pressureinternal";
		private const string PressureExternalKey = "pressureexternal";
		/// <summary>Stationeers' Advanced Airlock.
		/// The one-vent Airlock board refilled the chamber to one atmosphere from a store it had drained cabin air
		/// into at 200 kPa, so each trip moved half a chamber of the reserve into the store until the drain hit its
		/// ceiling and the crew was locked out.</summary>
		private const string AirlockBoard = "AdvancedAirlock";

		/// <summary>The cabin's pressure, kPa: the lander chip's RETURNKPA, so the
		/// chamber refills to what it drained and the store is the same after every trip.</summary>
		internal const double InsideKPa = 120;

		/// <summary>The outside target, kPa. The exterior vent's pipe only lets out (the wall port), so it has nothing to
		/// fill with: at 0 the PressurizingExternal fill ends at once and the outer door opens on the drained chamber,
		/// whose step to Mars' ~0.6 kPa is what the hatch mirror evens out. A setting, as Stationeers' screen button
		/// sets it; same behavior.</summary>
		internal const double OutsideKPa = 0;

		/// <summary>How many settings the airlock takes: the board, its two targets, then five links.</summary>
		internal const int SettingCount = 8;

		/// <summary>The last wiring's world and count, for the LANDER rig; -1 before any.</summary>
		internal static int LastWorld = -1;
		internal static int LastWired = -1;

		internal static void Wire(WorldContainer interior)
		{
			int origin = Origin(interior);
			LastWorld = interior == null ? -1 : interior.id;
			LastWired = 0;
			if (origin < 0)
			{
				Debug.Log("[Mod3DynamicPlanet] LANDER-AIRLOCK wired=0/" + SettingCount + " no hull door in world "
					+ (interior == null ? -1 : interior.id));
				return;
			}
			GameObject console = At(origin, Console);
			var missing = new List<string>();
			int wired = 0;
			wired += Set(console, BoardKey, AirlockBoard, missing);
			wired += Set(console, PressureInternalKey, InsideKPa.ToString(System.Globalization.CultureInfo.InvariantCulture), missing);
			wired += Set(console, PressureExternalKey, OutsideKPa.ToString(System.Globalization.CultureInfo.InvariantCulture), missing);
			// The board gives roles by arrival (AdvancedAirlockControl): the first door linked is
			// the exterior, so the hatch goes first, and the first vent is the exterior vent.
			wired += Link(console, "exterior", At(origin, ExteriorDoor), missing);
			wired += Link(console, "interior", At(origin, InteriorDoor), missing);
			wired += Link(console, "exteriorvent", At(origin, ExteriorVent), missing);
			wired += Link(console, "vent", At(origin, Vent), missing);
			wired += Link(console, "sensor", At(origin, Sensor), missing);
			LastWired = wired;
			Debug.Log("[Mod3DynamicPlanet] LANDER-AIRLOCK wired=" + wired + "/" + SettingCount + " world=" + interior.id
				+ (missing.Count > 0 ? " missing=" + string.Join(",", missing.ToArray()) : ""));
		}

		/// <summary>
		/// Where the crew stands on arrival: the
		/// suit room's floor just inside the inner door, the next two at the docks beside it
		/// (OniFramework LandedRocketSpec.ArrivalCell puts each next colonist one cell right).
		/// </summary>
		private static readonly Vector2I Arrival = new Vector2I(-3, -4);

		/// <summary>The crew's arrival cell in this interior, or -1 until its hull door exists.</summary>
		internal static int ArrivalCell(WorldContainer interior)
		{
			int origin = Origin(interior);
			return origin < 0 ? -1 : Grid.OffsetCell(origin, Arrival.x, Arrival.y);
		}

		/// <summary>The cell of template (0, 0), found from the hull door, or -1.</summary>
		internal static int Origin(WorldContainer interior)
		{
			if (interior == null)
			{
				return -1;
			}
			foreach (ClustercraftInteriorDoor door in Components.ClusterCraftInteriorDoors.Items)
			{
				if (door != null && door.GetMyWorldId() == interior.id)
				{
					return Grid.OffsetCell(Grid.PosToCell(door), -HullDoor.x, -HullDoor.y);
				}
			}
			return -1;
		}

		internal static GameObject At(int origin, Vector2I offset)
		{
			int cell = Grid.OffsetCell(origin, offset.x, offset.y);
			return Grid.IsValidCell(cell) ? Grid.Objects[cell, (int)ObjectLayer.Building] : null;
		}

		private static int Link(GameObject console, string what, GameObject target, List<string> missing)
		{
			if (console != null && target != null && BuildingSettings.Link(console, LinkKey, target))
			{
				return 1;
			}
			missing.Add(what);
			return 0;
		}

		private static int Set(GameObject building, string key, string value, List<string> missing)
		{
			if (building != null && BuildingSettings.Apply(building, key, value))
			{
				return 1;
			}
			missing.Add(key == BuildingSettings.NameKey ? "name:" + value : key);
			return 0;
		}
	}
}
