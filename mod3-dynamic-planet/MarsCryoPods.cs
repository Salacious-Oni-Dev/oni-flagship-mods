using System.Collections.Generic;
using OniFramework;
using ProcGen;
using ProcGenGame;
using UnityEngine;

namespace Mod3DynamicPlanet
{
	/// <summary>
	/// Two buried cryo pods on Mars, the colony's only source of new HUMAN duplicants.
	/// The Mod 4 trader sells only bionics, and there is no Printing Pod.
	///
	/// THE PODS ARE KLEI'S. The rule in worlds/Mars.yaml names the Distress Signal trait's templates
	/// (expansion1::poi/traits/cryopod1-3). Each holds a vanilla Cryo Tank, and opening one releases a Standard
	/// duplicant with the AncientKnowledge trait and 3 skill points (CryoTank.DropContents, CryoTank).
	///
	/// WHY MORE THAN THE YAML. Mars is barren (Mars.cs), and <c>BarrenWorlds.TemplatePrefix</c>
	/// (OniFramework.Library/BarrenWorld) declines the whole
	/// <c>TemplateSpawning.SpawnTemplatesFromTemplateRules</c> pass, including the world's own rules. That is the
	/// point: it keeps out the geysers inside Klei's rust and granite subworlds. Mars's rules keep only the cryopod
	/// rule, which the framework applies through the same
	/// vanilla <c>ApplyTemplateRule</c> (TemplateSpawning) with the pass's own seeded random. The same seed
	/// therefore gives the same pods. Every other rule stays declined, mixing rules included. Until Mod3 
	/// this class did that itself from a Harmony postfix on the declined pass.
	///
	/// A rule that cannot place both pods logs a warning and lets the world finish. Vanilla throws a
	/// WorldgenException for a failed guarantee (TemplateSpawning), but a missing pod should not cost the
	/// player the world.
	///
	/// Stationeers :
	/// <list type="bullet">
	/// <item>: Stationeers has no NPC colonists; a new body is a player respawn (Human.Respawn, Human, at a
	/// SpawnPoint, SpawnPoint). game-specific behavior: ONI's duplicants are not players. Alert only.</item>
	/// <item>: the respawn kit (WorldSetting.OnRespawnPlayerKit, Human) has no counterpart here
	/// beyond CryoTank's 3 skill points. design choice, low stakes, unsigned.</item>
	/// </list>
	/// </summary>
	internal static class MarsCryoPods
	{
		internal static readonly HashSet<string> Templates = new HashSet<string>
		{
			"expansion1::poi/traits/cryopod1",
			"expansion1::poi/traits/cryopod2",
			"expansion1::poi/traits/cryopod3",
		};

		// BarrenWorldRules.KeepTemplateRules preserves these templates. The framework applies them
		// through ApplyTemplateRule using the generation pass's seeded random source.
		internal static void Install(BarrenWorldRules barren)
		{
			barren.KeepTemplateRules = IsPodRule;
		}

		private static bool IsPodRule(ProcGen.World.TemplateSpawnRules rule)
		{
			if (rule == null || rule.names == null || rule.names.Count == 0)
			{
				return false;
			}
			foreach (string name in rule.names)
			{
				if (!Templates.Contains(name))
				{
					return false;
				}
			}
			return true;
		}
	}
}
