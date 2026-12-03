using System;
using System.Collections;
using System.Collections.Generic;
using Database;
using HarmonyLib;
using UnityEngine;

namespace Mod3DynamicPlanet
{
	/// <summary>
	/// Mars colonies use a dedicated victory achievement and do not earn vanilla achievements. A
	/// prefix on ColonyAchievementStatus.UpdateAchievement prevents success for every achievement
	/// except Id while MarsCrew.OnMars is true. It leaves failed unchanged. This blocks downstream
	/// Steam unlocks, toasts and vanilla victory playback.
	///
	/// Register Id during DbInitialized with no platform id and the Mars ClusterTag, so it appears
	/// only in Mars colony summaries. Its requirement is EarthHome.Reached. Play a separate victory
	/// sequence with the same fade, cinematic snapshot and Leave videos, but this achievement's text.
	/// Loading without Mod 3 removes the unregistered achievement entry from the save.
	/// </summary>
	internal static class MarsVictory
	{
		internal const string Id = "MarsReturnedToEarth";

		/// <summary>The tag MarsCluster.yaml carries in <c>clusterTags</c>.</summary>
		internal const string ClusterTag = "MarsCluster";

		private const string Key = "STRINGS.COLONY_ACHIEVEMENTS.MARS_RETURNED_TO_EARTH.";

		private static readonly AccessTools.FieldRef<ColonyAchievementStatus, ColonyAchievement> AchievementOf =
			AccessTools.FieldRefAccess<ColonyAchievementStatus, ColonyAchievement>("m_achievement");

		internal static void Hook() => OniFramework.GameEvents.DbInitialized += Register;

		private static void Register()
		{
			// Earth exists only with Spaced Out (EarthHome's ArtifactPOIConfig postfix), and so does the Mars cluster.
			if (!DlcManager.IsExpansion1Active())
			{
				return;
			}
			Strings.Add(Key + "NAME", "Home");
			Strings.Add(Key + "DESCRIPTION", "Fly a craft from Mars back to Earth and bring its crew home.");
			Strings.Add(Key + "MESSAGE_TITLE", "HOME");
			Strings.Add(Key + "MESSAGE_BODY",
				"The craft is down, and its crew is breathing air nobody had to make. The Mars expedition is over.");
			Strings.Add(Key + "REQUIREMENT", "Reach Earth");
			Strings.Add(Key + "REQUIREMENT_DESCRIPTION", "A craft from Mars has reached Earth");
			Strings.Add(Key + "PROGRESS_DONE", "Earth reached");
			Strings.Add(Key + "PROGRESS_NOT", "Earth not reached yet");
			Db.Get().ColonyAchievements.Add(new ColonyAchievement(Id, "", Strings.Get(Key + "NAME"),
				Strings.Get(Key + "DESCRIPTION"), isVictoryCondition: true,
				new List<ColonyAchievementRequirement> { new ReachedEarth() },
				Strings.Get(Key + "MESSAGE_TITLE"), Strings.Get(Key + "MESSAGE_BODY"),
				"victoryShorts/Leave", "victoryLoops/Leave_loop", Sequence,
				AudioMixerSnapshots.Get().VictoryNISRocketSnapshot, "rocket", clusterTag: ClusterTag));
			Debug.Log("[Mod3DynamicPlanet] MarsVictory: " + Id + " registered");
		}

		private sealed class ReachedEarth : VictoryColonyAchievementRequirement
		{
			public override string Name() => Strings.Get(Key + "REQUIREMENT");

			public override string Description() => Strings.Get(Key + "REQUIREMENT_DESCRIPTION");

			public override string GetProgress(bool complete) => Strings.Get(Key + (complete ? "PROGRESS_DONE" : "PROGRESS_NOT"));

			public override bool Success() => EarthHome.Instance != null && EarthHome.Instance.Reached;
		}

		[HarmonyPatch(typeof(ColonyAchievementStatus), nameof(ColonyAchievementStatus.UpdateAchievement))]
		internal static class ColonyAchievementStatus_UpdateAchievement
		{
			private static bool Prefix(ColonyAchievementStatus __instance)
			{
				return !MarsCrew.OnMars() || AchievementOf(__instance)?.Id == Id;
			}
		}

		private static void Sequence(KMonoBehaviour controller) => controller.StartCoroutine(Run());

		/// <summary>EnterTemporalTearSequence.Sequence (:14-111) without the tear-opener and telepad camera pans.</summary>
		private static IEnumerator Run()
		{
			ColonyAchievement win = Db.Get().ColonyAchievements.Get(Id);
			if (!SpeedControlScreen.Instance.IsPaused)
			{
				SpeedControlScreen.Instance.Pause(playSound: false);
			}
			CameraController.Instance.SetWorldInteractive(state: false);
			AudioMixer.instance.Stop(AudioMixerSnapshots.Get().VictoryMessageSnapshot);
			CameraController.Instance.FadeOut();
			yield return SequenceUtil.WaitForSecondsRealtime(3f);
			ManagementMenu.Instance.CloseAll();
			AudioMixer.instance.Start(AudioMixerSnapshots.Get().VictoryCinematicSnapshot);
			VideoScreen screen = GameScreenManager.Instance.StartScreen(ScreenPrefabs.Instance.VideoScreen.gameObject).GetComponent<VideoScreen>();
			screen.PlayShortWithVictoryLoop(win.shortVideoName, win.messageBody, win.Id, win.loopVideoName, showAchievements: true,
				AudioMixerSnapshots.Get().VictoryCinematicSnapshot);
			screen.OnStop = (System.Action)Delegate.Combine(screen.OnStop, (System.Action)delegate
			{
				StoryMessageScreen.HideInterface(hide: false);
				CameraController.Instance.FadeIn();
				CameraController.Instance.SetWorldInteractive(state: true);
				HoverTextScreen.Instance.Show();
				CameraController.Instance.SetOverrideZoomSpeed(1f);
				AudioMixer.instance.Stop(AudioMixerSnapshots.Get().VictoryCinematicSnapshot);
				AudioMixer.instance.Stop(AudioMixerSnapshots.Get().MuteDynamicMusicSnapshot);
				RootMenu.Instance.canTogglePauseScreen = true;
			});
		}
	}
}
