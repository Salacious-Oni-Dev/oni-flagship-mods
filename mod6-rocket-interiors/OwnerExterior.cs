using System.Collections.Generic;
using OniFramework;
using TemplateClasses;
using UnityEngine;

namespace Mod6RocketInteriors
{
	/// <summary>
	/// The ship's exterior inside the interior box: the nose fairing
	/// above the top deck and the thruster below the bottom one. They lie outside every DeckInfo.Cells, so they are not
	/// DeckFixtures; each is stamped when its anchor deck lands, the nose's ceiling row (DeckInfo.Cells top,
	/// RocketInteriors.cs Info:1126) for <see cref="OwnerDeckLayout.ExteriorTop"/> and the engine's floor row (Cells
	/// bottom) for <see cref="OwnerDeckLayout.ExteriorBottom"/>; a nose is always a stack's top module and an engine its
	/// bottom one. Neither deck carries a cap: their specs omit the far hatch. A cell off the
	/// grid, in another world, or already holding a tile is skipped, so a restamped deck never doubles its exterior.
	/// The tiles are look only. Once they stand, the fog and the first view
	/// are fitted again: they lie outside the hull the Library fitted at the deck's
	/// stamp, and the 2 tiles of space run from the ship's outside, fairing and thruster included.
	/// </summary>
	internal static class OwnerExterior
	{
		internal static int LastWorld = -1;
		internal static int LastPlaced = -1;

		internal static void DeckStamped(DeckInfo deck)
		{
			if (deck == null)
			{
				return;
			}
			DeckFixture[] tiles;
			int anchor;
			if (deck.Kind == DeckKind.Nose)
			{
				tiles = OwnerDeckLayout.ExteriorTop;
				anchor = deck.Cells.yMax - 1;
			}
			else if (deck.Kind == DeckKind.Engine)
			{
				tiles = OwnerDeckLayout.ExteriorBottom;
				anchor = deck.Cells.yMin;
			}
			else
			{
				return;
			}
			var buildings = new List<Prefab>();
			int skipped = 0;
			foreach (DeckFixture f in tiles)
			{
				int cell = Grid.XYToCell(deck.HatchX + f.X, anchor + f.Y);
				if (!Grid.IsValidCell(cell) || Grid.WorldIdx[cell] != deck.WorldId
					|| Grid.Objects[cell, (int)ObjectLayer.FoundationTile] != null)
				{
					skipped++;
					continue;
				}
				buildings.Add(new Prefab(f.PrefabId, Prefab.Type.Building, f.X, f.Y, f.Element, _rotation: f.Rotation,
					_connections: f.Connections));
			}
			int placed = buildings.Count;
			var t = new TemplateContainer();
			t.Init(new List<Cell>(), buildings, new List<Prefab>(), new List<Prefab>(), new List<Prefab>());
			t.name = "mod6::exterior";
			t.info = new Info
			{
				size = new Vector2f(1, 1),
				min = new Vector2f(0, 0),
				area = 1,
				tags = new Tag[0],
				discover_tags = new Tag[0],
			};
			// ActiveStamp calls its callback unguarded (TemplateLoader).
			TemplateLoader.Stamp(t, new Vector2(deck.HatchX, anchor), () =>
			{
				LastWorld = deck.WorldId;
				LastPlaced = placed;
				Debug.Log("[Mod6RocketInteriors] EXTERIOR world=" + deck.WorldId + " " + deck.Kind + " anchor row " + anchor
					+ ": " + placed + " tile(s), " + skipped + " skipped");
				InteriorZone.FitView(ClusterManager.Instance.GetWorld(deck.WorldId));
			});
		}
	}
}
