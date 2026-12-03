using System.Collections.Generic;
using Database;
using HarmonyLib;
using KSerialization;
using UnityEngine;

namespace Mod3DynamicPlanet
{
	/// <summary>
	/// Earth, "home": the Mars arc's one destination and its end. No new world is generated: Earth is a space POI that
	/// worldgen/clusters/MarsCluster.yaml places like any other, and a craft that reaches it is taken home the way
	/// the Temporal Tear takes one, then Mod 3's own victory plays.
	///
	/// One upstream point each:
	/// <list type="bullet">
	/// <item>The prefab. The cluster yaml can only name a registered prefab (ClusterPOIManager instantiates
	/// Assets.GetPrefab(id)), and space POI prefabs come from code (ArtifactPOIConfig.GenerateConfigs:96-108). So
	/// a postfix on ArtifactPOIConfig.CreatePrefabs adds one more, built by the vanilla
	/// ArtifactPOIConfig.CreateArtifactPOI with its own ArtifactPOIType (which registers itself,
	/// ArtifactPOIConfigurator), plus this component. The art is a vanilla station's until Earth has its own.</item>
	/// <item>Visible and reachable. A POI is drawn Peeked in the fog (ArtifactPOIClusterGridEntity), but a
	/// craft may only target a revealed hex (ClusterGrid.GetPath:357); Earth reveals its own hex on spawn, as
	/// ClusterPOIManager.RevealTemporalTear does for the tear.</item>
	/// <item>Arrival. A craft standing at Earth's hex with its flight over is consumed exactly as
	/// TemporalTear.ConsumeCraft does it (TemporalTear): the duplicants in its interior world are destroyed,
	/// then the craft and its modules. Unlike the tear there is no button and nothing to open first.</item>
	/// <item>The victory. <see cref="MarsVictory"/> reads
	/// <see cref="Reached"/>; until a postfix here marked Klei's ReachedDistantPlanet met instead.</item>
	/// </list>
	/// </summary>
	[SerializationConfig(MemberSerialization.OptIn)]
	public sealed class EarthHome : KMonoBehaviour, ISim1000ms
	{
		public const string Id = "MarsEarthHome";

		private const string Anim = "station_1";

		/// <summary>The live Earth, if this cluster has one.</summary>
		public static EarthHome Instance { get; private set; }

		/// <summary>Set once Earth has taken a craft home; the victory reads it.</summary>
		[Serialize]
		public bool Reached;

		public AxialI Location => GetComponent<ClusterGridEntity>().Location;

		protected override void OnSpawn()
		{
			base.OnSpawn();
			Instance = this;
			SaveGame.Instance.GetSMI<ClusterFogOfWarManager.Instance>().RevealLocation(Location, 0);
			Debug.Log("[Mod3DynamicPlanet] EARTH-HOME at " + Location + ", revealed, reached " + Reached);
		}

		protected override void OnCleanUp()
		{
			if (Instance == this)
			{
				Instance = null;
			}
			base.OnCleanUp();
		}

		public void Sim1000ms(float dt)
		{
			foreach (Clustercraft craft in new List<Clustercraft>(Components.Clustercrafts.Items))
			{
				if (craft == null || !(craft.Location == Location) || craft.Status != Clustercraft.CraftStatus.InFlight || craft.IsFlightInProgress())
				{
					continue;
				}
				TakeHome(craft);
			}
		}

		private void TakeHome(Clustercraft craft)
		{
			WorldContainer interior = craft.ModuleInterface.GetInteriorWorld();
			int crew = 0;
			for (int i = Components.MinionIdentities.Count - 1; i >= 0; i--)
			{
				MinionIdentity m = Components.MinionIdentities[i];
				if (m != null && interior != null && m.GetMyWorldId() == interior.id)
				{
					Util.KDestroyGameObject(m.gameObject);
					crew++;
				}
			}
			Debug.Log("[Mod3DynamicPlanet] EARTH-HOME took " + craft.Name + " home with " + crew + " duplicant(s)");
			craft.DestroyCraftAndModules();
			Reached = true;
		}

		[HarmonyPatch(typeof(ArtifactPOIConfig), nameof(ArtifactPOIConfig.CreatePrefabs))]
		internal static class ArtifactPOIConfig_CreatePrefabs
		{
			private static void Postfix(List<GameObject> __result)
			{
				if (!DlcManager.IsExpansion1Active())
				{
					return;
				}
				ArtifactPOIConfigurator.ArtifactPOIType type = new ArtifactPOIConfigurator.ArtifactPOIType(Id, 0, null, destroyOnHarvest: false,
					30000f, 60000f, DlcManager.EXPANSION1);
				GameObject go = ArtifactPOIConfig.CreateArtifactPOI(Id, Anim, "Earth",
					"Home. A craft that reaches it takes its crew back, and the Mars expedition is over.", type.idHash);
				go.AddOrGet<EarthHome>();
				__result.Add(go);
			}
		}
	}
}
