using System;
using System.Collections.Generic;
using UnityEngine;

namespace Mod3DynamicPlanet
{
	/// <summary>
	/// Apply one PromptGate rule while MarsCrew.OnMars is true. Keep Basic Controls and Priorities
	/// tutorials, remove other asteroid-start tutorials and videos, and use MarsNotices for
	/// Mars-specific guidance. Suppress vanilla achievement toasts.
	///
	/// Hide Entombed alerts for welded lander parts until each part is first dug out. Save that
	/// transition with DugOutTag when Structure reports that it is no longer entombed; subsequent
	/// entombment is a real alert and remains visible. Keep other per-duplicant and per-building
	/// alerts.
	///
	/// Keep the Mars welcome dialog with its cluster-specific text. Suppress colony warnings whose
	/// assumptions require an asteroid start, while allowing prompts based on actual colony state. The
	/// Vanilla prompts on Mars option bypasses this filtering.
	/// </summary>
	internal static class MarsPrompts
	{
		internal const string AuditFlag = "--mod3-prompts-audit";

		/// <summary>Saved on a lander part once it has been dug out; its Entombed alert shows from then on.</summary>
		internal static readonly Tag DugOutTag = new Tag("Mod3LanderDugOut");

		/// <summary>Structure's entombed-changed event (Structure triggers it with the new state, boxed).</summary>
		private const int EntombedChanged = -1089732772;

		private static readonly HashSet<Tutorial.TutorialMessages> KeptTutorials = new HashSet<Tutorial.TutorialMessages>
		{
			Tutorial.TutorialMessages.TM_Basics,
			Tutorial.TutorialMessages.TM_Priorities,
		};

		private static bool audit;

		private static HashSet<string> earthWarnings;

		internal static void Install()
		{
			if (Mod3Options.VanillaPromptsOnMars)
			{
				// When the option is enabled, register no PromptGate rule so Mars receives the same prompts as
				// other worlds.
				Debug.Log("[Mod3DynamicPlanet] MarsPrompts: rule NOT registered (" + Mod3Options.FileName + " VanillaPromptsOnMars=true)");
				return;
			}
			audit = Array.IndexOf(Environment.GetCommandLineArgs(), AuditFlag) >= 0;
			OniFramework.PromptGate.Register(Rule);
			Debug.Log("[Mod3DynamicPlanet] MarsPrompts: rule registered" + (audit ? ", AUDIT on" : ""));
		}

		private static OniFramework.PromptVerdict Rule(OniFramework.PromptDescriptor p)
		{
			if (!MarsCrew.OnMars()) return OniFramework.PromptVerdict.Allow;
			if (Suppress(p)) return OniFramework.PromptVerdict.Suppress;
			return audit ? OniFramework.PromptVerdict.Audit : OniFramework.PromptVerdict.Allow;
		}

		private static bool Suppress(OniFramework.PromptDescriptor p)
		{
			// Filter at both entry points (a saved message comes back as a MessageNotification on load).
			if (p.Message is TutorialMessage)
			{
				Tutorial.TutorialMessages? id = p.TutorialId;
				return !(id.HasValue && KeptTutorials.Contains(id.Value));
			}
			if (p.Message is AchievementEarnedMessage) return true;
			if (p.Kind != OniFramework.PromptKind.Notification || p.Notification == null) return false;
			// Suppress research and Earth tutorial warnings.
			if (p.Notification.tooltipData == Db.Get().BuildingStatusItems.NoResearchSelected) return true;
			if (p.NotificationType == NotificationType.Tutorial && EarthWarnings().Contains(p.Title ?? "")) return true;
			// Hide the buried lander alert until dig-out.
			if (p.Notification.tooltipData == Db.Get().BuildingStatusItems.Entombed && p.Target != null)
			{
				return IsLanderPart(p.Target) && !p.Target.HasTag(DugOutTag);
			}
			// The crater bed: the crashed pad is hidden and unselectable
			// (CraterBed), so its "Building broken" entry (BuildingHP, raised at:212) points at nothing.
			if (p.Target != null && p.Target.GetComponent<CraterBed>() != null
				&& p.Title == (string)STRINGS.MISC.NOTIFICATIONS.BROKENMACHINE.NAME)
			{
				return true;
			}
			return false;
		}

		/// <summary>
		/// A status item also draws a red icon
		/// over its building (StatusItemGroup -> Game.AddStatusItem -> StatusItemRenderer.Add,
		/// StatusItemRenderer). Since the fill covers the engine and both tanks, so their icons stood in the
		/// ground under the lander: Entombed on all three, NeedLiquidIn on the tanks, NoPowerConsumers on the engine and
		/// Broken on the hidden pad. One prefix on that Add skips every
		/// icon of a lander part that is buried and not yet dug out (<see cref="Buried"/>); the states, tags and status
		/// lines are untouched. <see cref="SyncIcons"/> takes the icons added before the part was buried off, and puts
		/// them back at the dig-out. StatusItemRenderer.Remove of an icon never added is a no-op.
		/// </summary>
		internal static void InstallIcon(HarmonyLib.Harmony harmony)
		{
			OniFramework.PatchTable.Declare(harmony.Id, typeof(StatusItemRenderer), "Add",
				new[] { typeof(Transform), typeof(StatusItem) }, OniFramework.PatchKind.Prefix,
				typeof(MarsPrompts), nameof(IconAddPrefix));
		}

		private static bool IconAddPrefix(Transform transform, StatusItem status_item)
		{
			if (Mod3Options.VanillaPromptsOnMars || transform == null || !MarsCrew.OnMars()) return true;
			return !Buried(transform.gameObject);
		}

		/// <summary>A lander part under the ground that has never been dug out. Structure sets GameTags.Entombed before it
		/// adds the Entombed status item (Structure), so that item's own icon is caught by the prefix.</summary>
		private static bool Buried(GameObject go)
		{
			return go.HasTag(GameTags.Entombed) && !go.HasTag(DugOutTag) && IsLanderPart(go);
		}

		private static readonly System.Reflection.FieldInfo GroupOffset = typeof(StatusItemGroup).GetField("offset",
			System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

		/// <summary>Icons off for a buried part, back on for a dug-out one (the entry's offset goes with its last icon,
		/// StatusItemRenderer, so it is set again from the group).</summary>
		private static void SyncIcons(KMonoBehaviour part)
		{
			if (Mod3Options.VanillaPromptsOnMars || Game.Instance == null) return;
			KSelectable selectable = part.GetComponent<KSelectable>();
			StatusItemGroup group = selectable != null ? selectable.GetStatusItemGroup() : null;
			if (group == null) return;
			bool buried = Buried(part.gameObject);
			foreach (StatusItemGroup.Entry e in group)
			{
				if (e.item == null || !e.item.ShouldShowIcon()) continue;
				Game.Instance.RemoveStatusItem(part.transform, e.item);
				if (!buried) Game.Instance.AddStatusItem(part.transform, e.item);
			}
			if (!buried && GroupOffset != null)
			{
				Game.Instance.SetStatusItemOffset(part.transform, (Vector3)GroupOffset.GetValue(group));
			}
		}

		/// <summary>The titles Tutorial.cs gives the two Earth-colony warnings (implicit LocString -> text, LocString).</summary>
		private static HashSet<string> EarthWarnings()
		{
			if (earthWarnings == null)
			{
				earthWarnings = new HashSet<string>
				{
					STRINGS.MISC.NOTIFICATIONS.NO_OXYGEN_GENERATOR.NAME,
					STRINGS.MISC.NOTIFICATIONS.NEEDFOOD.NAME,
				};
			}
			return earthWarnings;
		}

		/// <summary>
		/// A lander part: a hull piece (<see cref="LanderWeld"/>), a welded craft module, or a craft module standing on a
		/// Lander pad. The last covers the window between assembly and the weld: the modules raise their first Entombed
		/// alert as they are placed, but
		/// <see cref="LanderGating.WeldModules"/> runs from InteriorReady (LandedRocket), about 2 s later.
		/// </summary>
		private static bool IsLanderPart(GameObject go)
		{
			if (go.GetComponent<LanderWeld>() != null || go.HasTag(LanderGating.WeldedModuleTag)) return true;
			RocketModuleCluster module = go.GetComponent<RocketModuleCluster>();
			LaunchPad pad = module != null && module.CraftInterface != null ? module.CraftInterface.CurrentPad : null;
			return pad != null && pad.PrefabID().Name.StartsWith(LanderGating.Prefix, StringComparison.Ordinal);
		}

		/// <summary>
		/// The dig-out watch on one lander part, from <see cref="LanderWeld"/>'s OnSpawn and the welded
		/// modules' Deconstructable OnSpawn. The first "not entombed" saves <see cref="DugOutTag"/> on the part.
		/// </summary>
		internal static void WatchDigOut(KMonoBehaviour part)
		{
			if (part == null || part.HasTag(DugOutTag)) return;
			// Icons added before this watch started (the weld runs about 2 s after the modules spawn).
			SyncIcons(part);
			part.Subscribe(EntombedChanged, data =>
			{
				if (!(data is bool entombed) || part.HasTag(DugOutTag)) return;
				if (!entombed)
				{
					part.GetComponent<KPrefabID>().AddTag(DugOutTag, serialize: true);
					MarsTutorials.AnyDugOut = true;
				}
				SyncIcons(part);
			});
		}
	}
}
