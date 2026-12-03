using System.Collections.Generic;
using OniFramework;
using UnityEngine;

namespace Mod6RocketInteriors
{
	/// <summary>
	/// THE TOILET'S WASTE LINE, NOSE SIDE. Hand-written, so it stays out of the GENERATED
	/// <see cref="OwnerDeckLayout"/>.
	///
	/// The cabin's Wall Toilet (Mod 3 marsLanderInterior.yaml, template (8,3)) pumps its waste from (8,4) up through
	/// the roof at (8,6) in Mod 3's templates/interiors/marsLanderInterior.yaml. In nose coordinates that column is X 7
	/// (X = template x - LanderHatchX) and the roof is Y -4 (the first deck above starts at the habitat's top + 1,
	/// RocketInteriors, its rooms at + 3, RoomBottomOf:170; the gas leg at X 7 Y -3, OwnerDeckLayout
	/// NoseFurnish, already meets the cabin's (8,6) this way). The line climbs X 7 to Y -2, runs left along Y -2 under
	/// the Water Sieve (X 3..6, Y -3..-1, its row Y -1 holds the sieve's out pipe at X 6) to X 3, and joins the
	/// sieve's input X 3 Y -1 (WaterPurifierConfig (-1,2)) from below.
	///
	/// RESERVOIR AFTER THE SIEVE.
	/// The layout ran a loop: the Liquid Reservoir's output
	/// (X 5 Y 1, LiquidReservoirConfig (0,0)) fed the sieve's input down X 3..5 Y 0, and the sieve's output
	/// (X 6 Y -1) climbs X 6 to the reservoir's input (X 6 Y 3, LiquidReservoirConfig (1,2)). The sieve takes any
	/// water to 20 kg (WaterPurifierConfig) but converts only Polluted Water, so the reservoir's clean Water
	/// parked in it and held all 14 cells of the input line full; no cell ever emptied for the toilet's waste
	/// (ConduitFlow). The feed pipes are dropped here, so the reservoir is filled by the sieve and the waste
	/// line has the sieve's input to itself.
	/// </summary>
	internal static class NosePlumbing
	{
		private const string Pipe = "Mod3LanderLiquidConduit";

		// UtilityConnections bits (RocketInteriors.cs DeckFixture.Connections): Left 1, Right 2, Up 4, Down 8.
		private static readonly DeckFixture[] WasteLine =
		{
			Fixture(7, -3, 4 | 8),
			Fixture(7, -2, 1 | 8),
			Fixture(6, -2, 1 | 2),
			Fixture(5, -2, 1 | 2),
			Fixture(4, -2, 1 | 2),
			Fixture(3, -2, 2 | 4),
		};

		/// <summary>The sieve's input cell: captured joined Up only, now Down only, to the
		/// waste line.</summary>
		private const int SieveInX = 3, SieveInY = -1, SieveInConnections = 8;

		/// <summary>The reservoir's feed to the sieve: X 3 Y 0, X 4 Y 0, X 5 Y 0 and the
		/// reservoir's output cell X 5 Y 1. Dropped.</summary>
		private static readonly int[,] ReservoirFeed = { { 3, 0 }, { 4, 0 }, { 5, 0 }, { 5, 1 } };

		private static bool IsReservoirFeed(DeckFixture f)
		{
			if (f.PrefabId != Pipe) return false;
			for (int i = 0; i < ReservoirFeed.GetLength(0); i++)
			{
				if (f.X == ReservoirFeed[i, 0] && f.Y == ReservoirFeed[i, 1]) return true;
			}
			return false;
		}

		internal static List<DeckFixture> Apply(IEnumerable<DeckFixture> furnish)
		{
			var list = new List<DeckFixture>();
			bool joined = false;
			int dropped = 0;
			foreach (DeckFixture f in furnish)
			{
				if (IsReservoirFeed(f))
				{
					dropped++;
					continue;
				}
				if (f.PrefabId == Pipe && f.X == SieveInX && f.Y == SieveInY)
				{
					list.Add(new DeckFixture
					{
						PrefabId = f.PrefabId, X = f.X, Y = f.Y, Rotation = f.Rotation, Element = f.Element,
						Connections = SieveInConnections,
					});
					joined = true;
					continue;
				}
				list.Add(f);
			}
			if (!joined)
			{
				Debug.LogWarning("[Mod6RocketInteriors] NosePlumbing: no " + Pipe + " at the sieve input ("
					+ SieveInX + "," + SieveInY + "); the toilet's waste line is not laid");
				return list;
			}
			if (dropped != ReservoirFeed.GetLength(0))
			{
				Debug.LogWarning("[Mod6RocketInteriors] NosePlumbing: dropped " + dropped + " of "
					+ ReservoirFeed.GetLength(0) + " reservoir-to-sieve feed pipes");
			}
			list.AddRange(WasteLine);
			return list;
		}

		private static DeckFixture Fixture(int x, int y, int connections)
		{
			return new DeckFixture
			{
				PrefabId = Pipe, X = x, Y = y, Element = (SimHashes)Hash.SDBMLower("LanderAlloy"), Connections = connections,
			};
		}
	}
}
