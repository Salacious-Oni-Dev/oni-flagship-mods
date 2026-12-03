using KSerialization;
using OniFramework;
using TUNING;
using UnityEngine;

namespace Mod6RocketInteriors
{
	/// <summary>
	/// A tank chamber on a tank deck: a sealed glass front onto the module's own Storage. It holds no mass and moves none; it reads the module through
	/// <see cref="ITankContentsSource"/>, so its level falls exactly as the engine burns
	/// (Clustercraft.BurnFromTank / BurnOxidizer take from that same Storage). wears the liquid
	/// reservoir's art and meter (Reservoir); the tank-chamber kanim is 's.
	/// </summary>
	public class RocketTankViewConfig : IBuildingConfig
	{
		public const string Id = "Mod6RocketTankView";

		internal static void Install()
		{
			string prefix = "STRINGS.BUILDINGS.PREFABS." + Id.ToUpperInvariant() + ".";
			Strings.Add(prefix + "NAME", "Tank Chamber");
			Strings.Add(prefix + "DESC", "A window onto the contents of this deck's tank module.");
			Strings.Add(prefix + "EFFECT", "Shows how full the module's tank is. It empties as the rocket burns.");
		}

		public override string[] GetRequiredDlcIds()
		{
			return DlcManager.EXPANSION1;
		}

		public override BuildingDef CreateBuildingDef()
		{
			BuildingDef def = BuildingTemplates.CreateBuildingDef(Id, 2, 3, "liquidreservoir_kanim", 1000, 60f,
				BUILDINGS.CONSTRUCTION_MASS_KG.TIER4, MATERIALS.ALL_METALS, 800f, BuildLocationRule.OnFloor,
				BUILDINGS.DECOR.NONE, NOISE_POLLUTION.NONE);
			def.Floodable = false;
			def.Entombable = false;
			def.Overheatable = false;
			def.Invincible = true;
			def.Replaceable = false;
			def.ShowInBuildMenu = false;
			def.AudioCategory = "Metal";
			return def;
		}

		public override void DoPostConfigureComplete(GameObject go)
		{
			go.AddOrGet<RocketTankView>();
			go.AddOrGet<Deconstructable>().allowDeconstruction = false;
			go.AddTag(GameTags.NoRocketRefund);
		}
	}

	[SerializationConfig(MemberSerialization.OptIn)]
	public sealed class RocketTankView : KMonoBehaviour, ISim1000ms
	{
		[Serialize] private Ref<KPrefabID> module = new Ref<KPrefabID>();

		private MeterController meter;

		/// <summary>The fill fraction last shown, for the rig.</summary>
		public float Fraction { get; private set; }
		public float MassKg { get; private set; }

		/// <summary>OnDeckStamped: every tank view in the deck's cells reads that deck's module.</summary>
		internal static void BindDeck(DeckInfo deck)
		{
			if (deck == null || deck.Module == null)
			{
				return;
			}
			KPrefabID target = deck.Module.GetComponent<KPrefabID>();
			int bound = 0;
			for (int y = deck.Cells.yMin; y < deck.Cells.yMax; y++)
			{
				for (int x = deck.Cells.xMin; x < deck.Cells.xMax; x++)
				{
					GameObject go = Grid.Objects[Grid.XYToCell(x, y), (int)ObjectLayer.Building];
					RocketTankView view = go == null ? null : go.GetComponent<RocketTankView>();
					if (view != null && view.module.Get() != target)
					{
						view.module.Set(target);
						view.Sim1000ms(0f);
						bound++;
					}
				}
			}
			Debug.Log("[Mod6RocketInteriors] DECK world=" + deck.WorldId + " module=" + deck.PrefabId + " side=" + deck.Side
				+ " rows=" + deck.Cells.yMin + ".." + (deck.Cells.yMax - 1) + " views=" + bound);
		}

		protected override void OnSpawn()
		{
			base.OnSpawn();
			meter = new MeterController(GetComponent<KBatchedAnimController>(), "meter_target", "meter",
				Meter.Offset.Infront, Grid.SceneLayer.NoLayer, "meter_fill", "meter_OL");
			Sim1000ms(0f);
		}

		public void Sim1000ms(float dt)
		{
			KPrefabID m = module.Get();
			ITankContentsSource source = m == null ? null : RocketInteriors.ContentsOf(m.gameObject);
			MassKg = source == null ? 0f : source.MassKg;
			float cap = source == null ? 0f : source.CapacityKg;
			Fraction = cap > 0f ? Mathf.Clamp01(MassKg / cap) : 0f;
			if (meter == null)
			{
				return;
			}
			meter.SetPositionPercent(Fraction);
			if (source != null && source.Element != SimHashes.Vacuum)
			{
				Element e = ElementLoader.FindElementByHash(source.Element);
				if (e != null)
				{
					meter.SetSymbolTint(new KAnimHashedString("meter_fill"), e.substance.colour);
				}
			}
		}
	}
}
