using System.Collections.Generic;

namespace Mod3DynamicPlanet
{
	/// <summary>
	/// ("lets just make the dups able to reach 4 tiles high"): a Duplicant builds and digs one cell
	/// higher than vanilla. Vanilla's reach tables (OffsetGroups InvertedStandardTable:227
	/// InvertedStandardTableWithCorners) are offsets from the target to the cell a worker may stand in; the highest is
	/// (0,-3), standing three below with (0,-2),(0,-1) open. This adds (0,-4) and (+-1,-4), each with its open path, to
	/// both tables. They are public static fields read when a Constructable spawns (Constructable) and by
	/// every other user at its own spawn, so setting them once at load reaches every site (fewest modifications).
	/// </summary>
	internal static class DupeReach
	{
		internal static void Install()
		{
			OffsetGroups.InvertedStandardTable = AddFourUp(OffsetGroups.InvertedStandardTable);
			OffsetGroups.InvertedStandardTableWithCorners = AddFourUp(OffsetGroups.InvertedStandardTableWithCorners);
		}

		private static CellOffset[][] AddFourUp(CellOffset[][] table)
		{
			var list = new List<CellOffset[]>(table);
			list.Add(new[] { new CellOffset(0, -4), new CellOffset(0, -3), new CellOffset(0, -2), new CellOffset(0, -1) });
			for (int x = -1; x <= 1; x += 2)
			{
				list.Add(new[] { new CellOffset(x, -4), new CellOffset(x, -3), new CellOffset(x, -2), new CellOffset(x, -1) });
				list.Add(new[] { new CellOffset(x, -4), new CellOffset(0, -3), new CellOffset(0, -2), new CellOffset(0, -1) });
			}
			return list.ToArray();
		}
	}
}
