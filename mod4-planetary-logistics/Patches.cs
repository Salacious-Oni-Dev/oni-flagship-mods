using OniFramework;
using UnityEngine;

namespace Mod4PlanetaryLogistics
{
	/// <summary>
	/// Add the trade choice to every rocket through RocketInteriors.ClustercraftPrefabCreated.
	/// ClustercraftConfig supplies the shared vanilla craft prefab.
	/// </summary>
	internal static class ClustercraftConfig_CreatePrefab
	{
		internal static void Hook() => RocketInteriors.ClustercraftPrefabCreated += Run;

		private static void Run(GameObject __result)
		{
			__result.AddOrGet<TradeSelect>();
		}
	}
}
