using FMOD.Studio;
using HarmonyLib;
using UnityEngine;

namespace Mod2MatterEnvironment
{
    /// <summary>
    /// A duplicant whose head
    /// is in Helium speaks high. Every dupe voice line goes through VoiceSoundEvent.PlayVoice (anim events at
    /// VoiceSoundEvent, speech at SpeechMonitor), which returns the one-shot's EventInstance; this
    /// postfix raises that instance's pitch with FMOD's own setPitch, the call vanilla already makes at
    /// SandboxSampleTool. Sound is faster in a lighter gas, which raises the formants; a pitch factor is the
    /// game-audio stand-in, and how it sounds is a playtest verdict.
    ///
    /// Not covered, named: a LOOPING voice (PlayVoice returns no instance for it, VoiceSoundEvent) keeps its
    /// pitch; a suited dupe (GameTags.HasSuitTank, SuitTank) breathes its tank and keeps its pitch; Helium held
    /// in a promoted room's mixture layer (the cell reads Vacuum) is not seen here (unverified whether the lander's
    /// rooms are promoted).
    /// </summary>
    [HarmonyPatch(typeof(VoiceSoundEvent), nameof(VoiceSoundEvent.PlayVoice))]
    internal static class HeliumVoice
    {
        /// <summary>The pitch factor in Helium: Stationeers' own, Human (breath sounds x1.5 while the breathed
        /// Helium partial pressure is over 1 kPa). same behavior on the factor; it lands on ONI's voice, not a breath sound.</summary>
        internal const float HeliumPitch = 1.5f;

        private static SimHashes helium;
        private static bool looked;

        private static void Postfix(KBatchedAnimController controller, EventInstance __result)
        {
            if (!__result.isValid() || controller == null)
            {
                return;
            }
            if (!looked)
            {
                looked = true;
                Element e = ElementLoader.FindElementByName("Helium");
                helium = e != null ? e.id : SimHashes.Vacuum;
            }
            if (helium == SimHashes.Vacuum || controller.HasTag(GameTags.HasSuitTank))
            {
                return;
            }
            int head = Grid.CellAbove(Grid.PosToCell(controller.gameObject));
            if (Grid.IsValidCell(head) && Grid.Element[head].id == helium)
            {
                __result.setPitch(HeliumPitch);
            }
        }
    }
}
