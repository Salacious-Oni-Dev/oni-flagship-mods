using System.Collections.Generic;
using OniFramework.Logistics;
using UnityEngine;

namespace Mod4PlanetaryLogistics
{
	/// <summary>
	/// The player's way to choose a craft's trade. Select a rocket on the starmap and
	/// its details panel lists "No trade" and every barter row of every partner in this game.
	/// Picking a row is <see cref="Exchanges.Bind"/>, and "No trade" is <see cref="Exchanges.Unbind"/>.
	///
	/// The screen is vanilla's FewOptionSideScreen, the one IceMachine and WaterCooler use, so this
	/// adds no UI of its own. The choice is the binding, which the Logistics blob already saves, so
	/// this component serializes nothing.
	///
	/// The choice is locked while the craft's exchange is Requested or InTransit. An exchange copies
	/// its PartnerId at launch but reads the binding's terms live at arrival (fw
	/// LogisticsExchanges vs:748), so a change mid-flight would send one partner the terms of
	/// another.
	/// </summary>
	public sealed class TradeSelect : KMonoBehaviour, FewOptionSideScreen.IFewOptionSideScreen
	{
		private static readonly Tag NoTrade = new Tag("Mod4Trade:none");

		// Resolved in OnSpawn, as Ic10HousingBuilding does: a [MyCmpGet] field raises CS0649.
		private Clustercraft craft;

		protected override void OnSpawn()
		{
			base.OnSpawn();
			craft = GetComponent<Clustercraft>();
		}

		public FewOptionSideScreen.IFewOptionSideScreen.Option[] GetOptions()
		{
			bool locked = Locked();
			var options = new List<FewOptionSideScreen.IFewOptionSideScreen.Option>
			{
				new FewOptionSideScreen.IFewOptionSideScreen.Option(NoTrade, "No trade",
					Def.GetUISprite(SimHashes.Vacuum.CreateTag()), Lock(locked, "The rocket trades with no partner."))
			};
			foreach (ILedgerPartner partner in LogisticsNodes.All)
			{
				if (partner.Barter == null)
				{
					continue;
				}
				IReadOnlyList<BarterRow> rows = partner.Barter.Rows;
				for (int i = 0; i < rows.Count; i++)
				{
					BarterRow row = rows[i];
					string label = string.Format("{0}: {1} for {2}", partner.DisplayName,
						row.PartnerReceives.Id.ProperName(), row.PartnerGives.Id.ProperName());
					string tip = string.Format("Gives {0:0.###} {1} of {2} per {3} of {4}; a lot is at least {5:0.###} {3}.\nTrades when the rocket's destination is {6}.",
						row.Ratio, Unit(row.PartnerGives), row.PartnerGives.Id.ProperName(),
						Unit(row.PartnerReceives), row.PartnerReceives.Id.ProperName(), row.MinLotKg, partner.DisplayName);
					options.Add(new FewOptionSideScreen.IFewOptionSideScreen.Option(RowTag(partner.Id, i), label,
						Def.GetUISprite(row.PartnerGives.Id), Lock(locked, tip)));
				}
			}
			return options.ToArray();
		}

		public void OnOptionSelected(FewOptionSideScreen.IFewOptionSideScreen.Option option)
		{
			if (craft == null || Locked())
			{
				return;
			}
			if (option.tag == NoTrade)
			{
				Exchanges.Unbind(craft);
				return;
			}
			foreach (ILedgerPartner partner in LogisticsNodes.All)
			{
				if (partner.Barter == null)
				{
					continue;
				}
				IReadOnlyList<BarterRow> rows = partner.Barter.Rows;
				for (int i = 0; i < rows.Count; i++)
				{
					if (RowTag(partner.Id, i) == option.tag)
					{
						Exchanges.Bind(craft, new StandingExchange
						{
							PartnerId = partner.Id,
							PartnerReceives = rows[i].PartnerReceives,
							PartnerGives = rows[i].PartnerGives,
						});
						return;
					}
				}
			}
		}

		public Tag GetSelectedOption()
		{
			StandingExchange terms = craft != null ? Exchanges.TermsFor(CraftId()) : null;
			if (terms == null)
			{
				return NoTrade;
			}
			ILedgerPartner partner = LogisticsNodes.Get(terms.PartnerId);
			if (partner == null || partner.Barter == null)
			{
				return NoTrade;
			}
			IReadOnlyList<BarterRow> rows = partner.Barter.Rows;
			for (int i = 0; i < rows.Count; i++)
			{
				if (rows[i].PartnerReceives.Equals(terms.PartnerReceives) && rows[i].PartnerGives.Equals(terms.PartnerGives))
				{
					return RowTag(partner.Id, i);
				}
			}
			return NoTrade;
		}

		private bool Locked()
		{
			if (craft == null)
			{
				return false;
			}
			foreach (Exchange x in Exchanges.ForCraft(CraftId()))
			{
				if (x.State == ExchangeState.Requested || x.State == ExchangeState.InTransit)
				{
					return true;
				}
			}
			return false;
		}

		private int CraftId()
		{
			KPrefabID id = craft.GetComponent<KPrefabID>();
			return id != null ? id.InstanceID : KPrefabID.InvalidInstanceID;
		}

		private static string Lock(bool locked, string tip)
		{
			return locked ? tip + "\nLocked until the rocket's trade flight ends." : tip;
		}

		private static string Unit(CargoKey key)
		{
			return key.IsElement ? "kg" : "unit(s)";
		}

		private static Tag RowTag(string partnerId, int row)
		{
			return new Tag("Mod4Trade:" + partnerId + ":" + row);
		}
	}
}
