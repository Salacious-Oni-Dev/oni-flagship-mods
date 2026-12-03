using System;
using System.IO;
using System.Text.RegularExpressions;
using HarmonyLib;
using Klei.AI;
using KSerialization;
using OniFramework;
using TUNING;
using UnityEngine;

namespace Mod2MatterEnvironment
{
    /// <summary>
    /// HYDRATION: duplicants drink, and what they drink is what they pee. The need loop
    /// is the framework's <see cref="DuplicantNeeds"/>; this file holds Mod 2's numbers, the sources, and
    /// the matter.
    ///
    /// <b>The numbers (H-R).</b> 3 kg of water in the body, 1 kg a cycle awake, half that asleep (H-S). Below 1 kg
    /// a duplicant is Thirsty and wants a drink; at 0 it is Dehydrated, and after 2 cycles at 0 it dies, as
    /// starvation does. Temperature does not change the rate yet (temperature effects await Mod 1 body heat).
    ///
    /// <b>The sources (H-D).</b> Vanilla buildings only: the Water Cooler, the Wash Basin and the Sink. A drink
    /// takes Water from the building's storage first, then Polluted Water, with the germs it carries and a
    /// Drank Polluted Water effect (H-Q). A Sink stores the polluted water its washes make, and a pipe that brings it
    /// polluted water stores that too (WashSinkConfig, WrongElementResult.Store), so the plumbed source of
    /// Stationeers' fountain needs no new building.
    ///
    /// <b>The matter (H-M).</b> The water a duplicant holds is conserved. Drink moves kg from a storage into the
    /// need; the drain moves it from the need into <see cref="WaterBalance"/>; the next toilet visit or accident
    /// emits exactly that, as Polluted Water (or Polluted Dirt at an Outhouse), in place of vanilla's fixed
    /// 6.7 kg from nothing (DUPLICANTSTATS). A Water Cooler's recreational 1 kg (WaterCooler) counts:
    /// what fits goes into the need, the rest straight to the balance. A duplicant with nothing in its balance
    /// emits nothing.
    ///
    /// <b>Off by default (H-O).</b> <c>mod2-options.json</c> <c>{ "Hydration": true }</c> turns it on. An ASTRONAUT
    /// game (Mod 3's <c>Mod3Astronaut</c> playstyle) has it on regardless. While it is off every patch below yields
    /// to vanilla and the Amount holds its value.
    /// </summary>
    public static class Hydration
    {
        internal const string LogPrefix = "[Mod2MatterEnvironment] HYDRATION: ";
        internal const string OptionsFile = "mod2-options.json";

        public const string NeedId = "Hydration";
        public const float MaxKg = 3f;
        public const float LossKgPerCycle = 1f;
        public const float SleepFactor = 0.5f;
        public const float ThirstyBelowKg = 1f;
        public const float DeathAfterCycles = 2f;

        /// <summary>A source with less than this offers no drink.</summary>
        public const float MinSupplyKg = 0.1f;

        public const string AstronautPlaystyleId = "Mod3Astronaut";

        public const string PollutedEffectId = "Mod2DrankPollutedWater";
        private const float PollutedEffectSeconds = 600f;

        private static readonly Tag WaterTag = SimHashes.Water.CreateTag();
        private static readonly Tag PollutedTag = SimHashes.DirtyWater.CreateTag();

        /// <summary>The registered need, or null before <see cref="Install"/>.</summary>
        public static DuplicantNeed Need { get; private set; }

        /// <summary>Whether hydration runs in the game now loaded.</summary>
        public static bool Active
        {
            get { return Need != null && DuplicantNeeds.IsActive(Need); }
        }

        internal static Effect PollutedEffect { get; private set; }

        /// <summary>Registers the need with the framework. Call from OnLoad, before Db.Initialize.</summary>
        internal static void Install(Harmony harmony, string modPath)
        {
            DuplicantNeed need = new DuplicantNeed
            {
                Id = NeedId,
                Name = "Hydration",
                Tooltip = "The water in this Duplicant's body. It is used up through the day, more slowly asleep, "
                    + "and only drinking puts it back. What is used up is what the Duplicant later pees.",
                Max = MaxKg,
                Initial = MaxKg,
                Unit = GameUtil.UnitClass.Mass,
                Icon = "ui_icon_bladder",
                LossPerCycle = LossKgPerCycle,
                SleepFactor = SleepFactor,
                LowAt = ThirstyBelowKg,
                // "HydrationLow", not vanilla's "Thirsty" (salty food, FOOD), which a drink removes.
                LowEffectName = "Thirsty for Water",
                LowEffectTooltip = "This Duplicant needs a drink from a Water Cooler, Wash Basin or Sink.",
                ZeroEffectName = "Dehydrated",
                ZeroEffectTooltip = "This Duplicant has no water left and is weakening. Two cycles of this will kill them.",
                DeathAfterCycles = DeathAfterCycles,
                DeathName = "Dehydration",
                DeathDescription = "{Target} died of thirst.",
                ChoreName = "Drink",
                ChoreStatus = "Drinking",
                ChoreTooltip = "This Duplicant is drinking water to stay hydrated.",
                WorkTime = 5f,
                Supply = Supply,
                HasSupply = HasSupply,
                Drained = Drained,
                OptionOn = ReadOption(modPath),
            };
            // Balance placeholders, as Grime's rates are.
            need.LowModifiers.Add(new System.Collections.Generic.KeyValuePair<string, float>("QualityOfLife", -1f));
            need.ZeroModifiers.Add(new System.Collections.Generic.KeyValuePair<string, float>("QualityOfLife", -3f));
            need.ZeroModifiers.Add(new System.Collections.Generic.KeyValuePair<string, float>("StaminaDelta", -30f / 600f));
            need.ZeroModifiers.Add(new System.Collections.Generic.KeyValuePair<string, float>("HitPointsDelta", -10f / 600f));
            need.Sources.Add(new DuplicantNeedSource(WaterCoolerConfig.ID, "anim_interacts_watercooler_kanim"));
            need.Sources.Add(new DuplicantNeedSource(WashBasinConfig.ID, "anim_interacts_washbasin_kanim"));
            need.Sources.Add(new DuplicantNeedSource(WashSinkConfig.ID, "anim_interacts_washbasin_kanim"));
            need.ForcedOnByPlaystyles.Add(AstronautPlaystyleId);
            if (DuplicantNeeds.Register(need))
            {
                Need = need;
                DuplicantNeeds.Install(harmony);
            }
        }

        private static bool ReadOption(string modPath)
        {
            string file = Path.Combine(modPath ?? "", OptionsFile);
            try
            {
                if (!File.Exists(file))
                {
                    Debug.Log(LogPrefix + "no " + OptionsFile + ", Hydration=false (ASTRONAUT games force it on)");
                    return false;
                }
                Match m = Regex.Match(File.ReadAllText(file), "\"Hydration\"\\s*:\\s*(true|false)", RegexOptions.IgnoreCase);
                bool on = m.Success && string.Equals(m.Groups[1].Value, "true", StringComparison.OrdinalIgnoreCase);
                Debug.Log(LogPrefix + file + " Hydration=" + on);
                return on;
            }
            catch (Exception e)
            {
                Debug.LogWarning(LogPrefix + "could not read " + file + ", Hydration=false: " + e.Message);
                return false;
            }
        }

        internal static void RegisterEffects()
        {
            Effect polluted = new Effect(PollutedEffectId, "Drank Polluted Water",
                "This Duplicant drank polluted water and did not enjoy it.", PollutedEffectSeconds,
                show_in_ui: true, trigger_floating_text: true, is_bad: true);
            polluted.Add(new AttributeModifier("QualityOfLife", -1f, polluted.Name));
            Db.Get().effects.Add(polluted);
            PollutedEffect = polluted;
        }

        private static bool HasSupply(GameObject source)
        {
            Storage storage = source != null ? source.GetComponent<Storage>() : null;
            return storage != null
                && storage.GetMassAvailable(WaterTag) + storage.GetMassAvailable(PollutedTag) >= MinSupplyKg;
        }

        // Water first, then Polluted Water, from the building's storage; germs and all.
        private static float Supply(GameObject source, GameObject duplicant, float wanted)
        {
            Storage storage = source != null ? source.GetComponent<Storage>() : null;
            if (storage == null || wanted <= 0f)
            {
                return 0f;
            }
            float given = 0f;
            given += Drink(storage, duplicant, WaterTag, wanted - given);
            float polluted = Drink(storage, duplicant, PollutedTag, wanted - given);
            given += polluted;
            if (polluted > 0f && PollutedEffect != null)
            {
                Klei.AI.Effects effects = duplicant.GetComponent<Klei.AI.Effects>();
                if (effects != null)
                {
                    effects.Add(PollutedEffect, should_save: true);
                }
            }
            return given;
        }

        private static float Drink(Storage storage, GameObject duplicant, Tag tag, float want)
        {
            float available = storage.GetMassAvailable(tag);
            if (want <= 0f || available <= 0f)
            {
                return 0f;
            }
            float consumed;
            Klei.SimUtil.DiseaseInfo disease;
            float temperature;
            storage.ConsumeAndGetDisease(tag, Mathf.Min(want, available), out consumed, out disease, out temperature);
            if (consumed > 0f && disease.idx != byte.MaxValue && disease.count > 0)
            {
                GermExposureMonitor.Instance germs = duplicant.GetSMI<GermExposureMonitor.Instance>();
                if (germs != null)
                {
                    germs.TryInjectDisease(disease.idx, disease.count, tag, Sickness.InfectionVector.Digestion);
                }
            }
            return consumed;
        }

        private static void Drained(GameObject duplicant, float kg)
        {
            WaterBalance balance = duplicant != null ? duplicant.GetComponent<WaterBalance>() : null;
            if (balance != null)
            {
                balance.Add(kg);
            }
        }

        /// <summary>A recreational drink of <paramref name="kg"/> of <paramref name="beverage"/>: Water fills the
        /// need as far as it has room, and everything else drunk goes to the balance.</summary>
        internal static void Recreational(GameObject duplicant, Tag beverage, float kg)
        {
            WaterBalance balance = duplicant != null ? duplicant.GetComponent<WaterBalance>() : null;
            if (balance == null || kg <= 0f)
            {
                return;
            }
            float intoNeed = 0f;
            if (beverage == WaterTag)
            {
                AmountInstance amount = DuplicantNeeds.Lookup(Need, duplicant);
                if (amount != null)
                {
                    intoNeed = Mathf.Clamp(MaxKg - amount.value, 0f, kg);
                    amount.ApplyDelta(intoNeed);
                }
            }
            balance.Add(kg - intoNeed);
        }
    }

    /// <summary>
    /// The water a duplicant has used and not yet passed, in kg (H-M). Filled by the need's drain and by drinks
    /// that did not fit; emptied by a toilet or an accident. Saved; on a save loaded without Mod 2 the component is
    /// skipped whole (SaveLoadRoot finds no type of the name).
    /// </summary>
    [SerializationConfig(MemberSerialization.OptIn)]
    public class WaterBalance : KMonoBehaviour
    {
        [Serialize] private float heldKg;

        /// <summary>Kg waiting to be passed.</summary>
        public float HeldKg
        {
            get { return heldKg; }
        }

        internal void Add(float kg)
        {
            if (kg > 0f)
            {
                heldKg += kg;
            }
        }

        /// <summary>Take up to <paramref name="kg"/>; returns what was taken.</summary>
        internal float Take(float kg)
        {
            float taken = Mathf.Clamp(kg, 0f, heldKg);
            heldKg -= taken;
            return taken;
        }

        internal float TakeAll()
        {
            return Take(heldKg);
        }
    }

    // ==================================================================== patches

    /// <summary>: on <see cref="GameEvents.DbInitialized"/>, was a Db.Initialize postfix.</summary>
    internal static class Db_Initialize_Hydration
    {
        internal static void Install()
        {
            GameEvents.DbInitialized += OnDbInitialized;
        }

        private static void OnDbInitialized()
        {
            try
            {
                Hydration.RegisterEffects();
            }
            catch (Exception e)
            {
                Debug.LogWarning(Hydration.LogPrefix + "effect registration failed: " + e);
            }
        }
    }

    /// <summary>At prefab time, as Grime's monitor (a component added to a spawned duplicant never gets OnSpawn).</summary>
    [HarmonyPatch(typeof(MinionConfig), nameof(MinionConfig.CreatePrefab))]
    internal static class MinionConfig_CreatePrefab_Hydration
    {
        private static void Postfix(GameObject __result)
        {
            if (__result != null && Hydration.Need != null)
            {
                __result.AddOrGet<WaterBalance>();
            }
        }
    }

    /// <summary>
    /// Lavatory and Wall Toilet (H-M). <c>Flush</c> emits flush water plus <c>lastAmountOfWasteMassRemovedFromDupe</c>
    /// (FlushToilet), which <c>ToiletWorkableUse.OnCompleteWork</c> sets to a fixed 6.7 kg
    /// (ToiletWorkableUse). That field is the one point every flushing toilet reads, so it is replaced here
    /// with the duplicant's balance. A bionic's gunk (another element, GunkMonitor) is left alone.
    /// </summary>
    [HarmonyPatch(typeof(FlushToilet), "Flush")]
    internal static class FlushToilet_Flush_Hydration
    {
        private static void Prefix(FlushToilet __instance, WorkerBase worker)
        {
            if (!Hydration.Active || worker == null)
            {
                return;
            }
            ToiletWorkableUse use = __instance.GetComponent<ToiletWorkableUse>();
            WaterBalance balance = worker.GetComponent<WaterBalance>();
            if (use != null && balance != null && use.lastElementRemovedFromDupe == SimHashes.DirtyWater)
            {
                use.lastAmountOfWasteMassRemovedFromDupe = balance.TakeAll();
            }
        }
    }

    /// <summary>
    /// Outhouse (H-M). Its pee becomes Polluted Dirt of <c>MassPerFlush</c> (Toilet), a fixed
    /// 6.7 kg (OuthouseConfig) that does not read the duplicant. The flush that has a worker carries that
    /// duplicant's balance through <see cref="Toilet_MassPerFlush_Hydration"/>.
    /// </summary>
    [HarmonyPatch(typeof(Toilet), nameof(Toilet.FlushMultiple))]
    internal static class Toilet_FlushMultiple_Hydration
    {
        internal static float? Pending;

        private static void Prefix(WorkerBase worker)
        {
            Pending = null;
            WaterBalance balance = worker != null ? worker.GetComponent<WaterBalance>() : null;
            if (Hydration.Active && balance != null)
            {
                Pending = balance.TakeAll();
            }
        }

        private static void Postfix()
        {
            Pending = null;
        }
    }

    [HarmonyPatch(typeof(Toilet.StatesInstance), nameof(Toilet.StatesInstance.MassPerFlush))]
    internal static class Toilet_MassPerFlush_Hydration
    {
        private static void Postfix(ref float __result)
        {
            if (Toilet_FlushMultiple_Hydration.Pending.HasValue)
            {
                __result = Toilet_FlushMultiple_Hydration.Pending.Value;
            }
        }
    }

    /// <summary>
    /// A bladder accident (H-M). Vanilla spills <c>PEE_PER_FLOOR_PEE</c> x the bladder share drained this tick
    /// (PeeChore), 2 kg over a full bladder. Here the same spill carries the balance instead: each tick
    /// takes the share of what is held that this tick drains of what is left in the bladder, so the last tick
    /// empties it. Same cell, same suit check, same germs as vanilla's body.
    /// </summary>
    [HarmonyPatch(typeof(PeeChore.StatesInstance), nameof(PeeChore.StatesInstance.SpawnDirtyWater))]
    internal static class PeeChore_SpawnDirtyWater_Hydration
    {
        private static readonly AccessTools.FieldRef<PeeChore.StatesInstance, AmountInstance> BodyTemperature =
            AccessTools.FieldRefAccess<PeeChore.StatesInstance, AmountInstance>("bodyTemperature");

        private static bool Prefix(PeeChore.StatesInstance __instance, float dt)
        {
            if (!Hydration.Active)
            {
                return true;
            }
            KMonoBehaviour worker = __instance.sm.worker.Get<KMonoBehaviour>(__instance);
            WaterBalance balance = worker != null ? worker.GetComponent<WaterBalance>() : null;
            AmountInstance bladder = __instance.bladder;
            if (balance == null || bladder == null || bladder.GetMax() <= 0f)
            {
                return true;
            }
            float share = dt * (0f - bladder.GetDelta()) / bladder.GetMax();
            if (share <= 0f)
            {
                return false;
            }
            float left = Mathf.Max(0f, bladder.value / bladder.GetMax()) + share;
            float mass = balance.Take(balance.HeldKg * Mathf.Min(1f, share / left));
            if (mass <= 0f)
            {
                return false;
            }
            int cell = Grid.PosToCell(worker);
            byte disease = Db.Get().Diseases.GetIndex(DUPLICANTSTATS.STANDARD.Secretions.PEE_DISEASE);
            int germs = Mathf.CeilToInt(DUPLICANTSTATS.STANDARD.Secretions.DISEASE_PER_PEE * share);
            AmountInstance temperature = BodyTemperature(__instance);
            float kelvin = temperature != null ? temperature.value : DUPLICANTSTATS.STANDARD.Temperature.Internal.IDEAL;
            Equippable suit = __instance.GetComponent<SuitEquipper>().IsWearingAirtightSuit();
            if (suit != null)
            {
                suit.GetComponent<Storage>().AddLiquid(SimHashes.DirtyWater, mass, kelvin, disease, germs);
            }
            else
            {
                SimMessages.AddRemoveSubstance(cell, SimHashes.DirtyWater, CellEventLogger.Instance.Vomit, mass, kelvin,
                    disease, germs);
            }
            return false;
        }
    }

    /// <summary>The Water Cooler's recreational drink (WaterCooler) takes 1 kg (DRINK_MASS) of the chosen
    /// beverage. Under hydration that kg is drunk, so it counts (H-M).</summary>
    [HarmonyPatch(typeof(WaterCooler.StatesInstance), nameof(WaterCooler.StatesInstance.Drink))]
    internal static class WaterCooler_Drink_Hydration
    {
        private static void Prefix(WaterCooler.StatesInstance __instance, out Tag __state)
        {
            __state = Tag.Invalid;
            if (!Hydration.Active || !__instance.HasMinimumMass())
            {
                return;
            }
            Storage storage = __instance.master.GetComponent<Storage>();
            if (storage != null && storage.items.Count > 0 && storage.items[0] != null)
            {
                __state = storage.items[0].PrefabID();
            }
        }

        private static void Postfix(GameObject druplicant, Tag __state)
        {
            if (__state.IsValid)
            {
                Hydration.Recreational(druplicant, __state, WaterCooler.DRINK_MASS);
            }
        }
    }
}
