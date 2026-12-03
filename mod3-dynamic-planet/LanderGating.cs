using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using KSerialization;
using OniFramework;
using STRINGS;
using UnityEngine;

namespace Mod3DynamicPlanet
{
	/// <summary>
	/// THE LANDER IS NOT EARLY LOOT. Every building the lander brings is made of Lander Alloy, a Mars-only element with steel's thermal
	/// numbers that no vanilla recipe accepts; the interior parts land welded; the hull and the craft's modules never
	/// deconstruct.
	///
	/// <b>THE ALLOY.</b> One solid and its melt through the framework's ElementRegistry. Material category
	/// "Special" (Unobtanium's) and NO tags: MaterialSelector lists an element for a recipe only through its own id tag
	/// or its oreTags (MaterialSelector), so no vanilla building ever offers it. It melts to
	/// MoltenLanderAlloy, which freezes back to the alloy (=A), so there is no melt-to-Steel path.
	///
	/// <b>THE VARIANTS.</b> A vanilla Battery asks for Metal, so the lander's parts are their own prefabs:
	/// <see cref="LanderVariantConfig"/> wraps the registered config of each id in <see cref="Variants"/> and gives the
	/// def one material slot of Lander Alloy at the sum of the vanilla masses. A deconstruct returns
	/// constructionElements[i] at Def.Mass[i] (Deconstructable), so recipe mass = deconstruct mass, and a
	/// two-slot vanilla building leaves no second material. Each variant also carries its vanilla id as a tag,
	/// so code that asks HasTag("LaunchPad") (ChainedBuilding head tags, the rigs) finds it.
	///
	/// <b>THE TEMPLATES.</b> One postfix on TemplateCache.GetTemplate: in the lander's two templates every
	/// building with a variant becomes that variant, made of the alloy. The YAML keeps vanilla ids and names, because
	/// a template cannot name a registered element, and the cache holds the rewrite for every later stamp.
	///
	/// <b>THE WELD.</b> Interior and landing-kit variants carry <see cref="LanderWeld"/>: welded at spawn,
	/// a side-screen checkbox to cut it. The five craft modules are vanilla prefabs every rocket uses, so the
	/// lander's own get a SAVED KPrefabID tag at landing (<see cref="WeldModules"/>) and one Deconstructable.OnSpawn
	/// postfix honours it on every load, with NoRocketRefund beside it. A saved tag needs no runtime-added
	/// component, so the unverified runtime component path is not used.
	///
	/// <b>THE RESEARCH.</b> The Lander build category and every variant
	/// unlock with DurableLifeSupport, the tech of the Medium Habitat (Database/Techs). The CO2 Splitter unlocks
	/// with ImprovedOxygen, the Electrolyzer's tech (Techs), as the T2 O2 rung of the Mars ladder. A building no
	/// tech names is buildable from day one (Techs.IsTechItemComplete, Techs), which is where the splitter stood.
	/// </summary>
	public static class LanderGating
	{
		internal const string AlloyId = "LanderAlloy";
		internal const string MoltenId = "MoltenLanderAlloy";
		internal static readonly SimHashes Alloy = (SimHashes)Hash.SDBMLower(AlloyId);
		internal static readonly Tag AlloyTag = new Tag(AlloyId);

		internal const string Prefix = "Mod3Lander";
		/// <summary>Mod3: 3 cycles x 600 s x 780 W measured = 1404 kJ above the chip's 25 % reserve, so 1872 kJ total with the cabin Battery's 10 kJ.
		/// Was 1070000.</summary>
		internal const float LargeBatteryJoules = 1862000f;
		internal const string Category = "Lander";
		internal const string Tech = "DurableLifeSupport";
		internal const string SplitterTech = "ImprovedOxygen";

		/// <summary>
		/// The hab's vanilla parts that need no research: the Solar Panel and the
		/// airlock's Mechanized Airlock, Gas Pipe and Gas Pressure Sensor; and the hab's heat parts, Insulated Tile
		/// (TemperatureModulation, Techs) and Thermo Sensor; the Space
		/// Heater (TemperatureModulation, made honest by <see cref="HonestHeater"/>); and Mod 5's IC10 Console, which Mod 5 adds to Multiplexing on the same DbInitialized event, so it may come
		/// after this mod's pass: <see cref="ReleaseLate"/> takes it out once the buildings are in.
		/// </summary>
		internal static readonly string[] NoResearch =
		{
			"SolarPanel", "PressureDoor", "GasConduit", "LogicPressureSensorGas", "InsulationTile", "LogicTemperatureSensor",
			"SpaceHeater", "Ic10Console",
			// The hab's step: the docks' Gas Pump
			// (GasPiping, Techs) and the Checkpoint and Suit Docks (Suits, Techs). The Cot needs no tech.
			"GasPump", "SuitMarker", "SuitLocker",
		};

		/// <summary>
		/// A NoResearch id that another mod put in a tech after <see cref="Db_Initialize"/> ran (handlers run in mod-list order,
		/// HookList): by now its TechItem exists (BuildingDef at registration, TechItems adds it to the
		/// tech's unlockedItems), so the id, the item and the resource all go. With no TechItem the part is complete
		/// (TechItems).
		/// </summary>
		internal static void ReleaseLate()
		{
			Db db = Db.Get();
			foreach (string id in NoResearch)
			{
				Tech tech;
				while ((tech = db.Techs.TryGetTechForTechItem(id)) != null)
				{
					tech.unlockedItemIDs.Remove(id);
					TechItem item = db.TechItems.TryGet(id);
					if (item != null)
					{
						tech.unlockedItems.Remove(item);
						db.TechItems.Remove(item);
					}
					Debug.Log("[Mod3DynamicPlanet] lander gating: " + id + " needs no research (was in " + tech.Id
						+ ", added after the Db pass)");
				}
			}
		}

		/// <summary>A saved tag on each welded craft module.</summary>
		internal static readonly Tag WeldedModuleTag = new Tag("Mod3LanderWeldedModule");

		// Steel and Molten Steel, StreamingAssets/elements/solid.yaml and liquid.yaml.
		private const float SolidShc = 0.49f;
		private const float SolidK = 54f;
		private const float SolidMolarMass = 54.97f;
		private const float MeltK = 2700f;
		private const float LiquidShc = 0.386f;
		private const float LiquidK = 80f;
		private const float LiquidMolarMass = 63.546f;
		private const float FreezeK = 1357f;
		// No gas phase: MoltenSteel boils to SteelGas, which condenses to MoltenSteel. Unobtanium's 10000 K self-target.
		private const float NeverK = 10000f;

		/// <summary>
		/// Every building type the lander's templates hold, apart from the hull. The hull stays vanilla:
		/// RocketWallTile, RocketEnvelopeWindowTile, the two RocketInterior input ports and Mod3LanderAirlockHatch
		/// are welded by their own prefabs (LanderAirlockHatch).
		/// </summary>
		internal static readonly string[] Variants =
		{
			// Mod3 dock feed, "A: move vent 1 cell (Recommended)"
			"GasLogicValve",
			// the cabin 
			"ActiveVent", "AdvancedResearchCenter", "AirIntake", "Battery", "BottleEmptierConduitGas", "Canvas", "CarbonScrubber", "CeilingLight",
			"DiningTable", "FloorLamp", "FlowerVase", "GasConduit", "GasPermeableMembrane", "GlassCeilingLight",
			"HandSanitizer", "Ic10Console", "Ic10DataCable", "Ic10Housing", "InsulatedDoor", "LadderBed", "LadderFast",
			"LogicPressureSensorGas", "ManualGenerator", "PressureDoor", "ResearchCenter", "StorageTile", "SuitLocker",
			"SuitMarker", "Tile", "WallToilet", "WaterCooler", "WireRefined",
			// the cabin heater, its thermostat and their logic wire 
			"SpaceHeater", "LogicTemperatureSensor", "LogicWire",
			// the landing kit that stood outside (=A), less Battery and GasConduit above. Only the LaunchPad is still
			// stamped (marsLander.yaml NO SITE KIT, NO OUTSIDE VENTS); the rest stay registered for the crew to build and
			// for saves that hold them.
			"LaunchPad", "GasVent", "LiquidVent", "LiquidConduit", "SolarPanel", "Wire", "Ladder",
			// Mod 6's deck fixtures, less those above
			"BatteryMedium", "GasBottler", "GasConduitBridge", "GasFilter", "GasReservoir", "LiquidReservoir",
			"WaterPurifier",
			// the Storage Bin in the right bay under the cabin, holding the alloy kit 
			"StorageLocker",
			// the cabin's pre-built CO2 Splitter: welded Lander Alloy as the rest of the cabin; the variant carries the base tag, so
			// MarsNotices.FindAtmosphereParts (HasTag) still finds it.
			CO2SplitterConfig.Id,
		};

		/// <summary>The two templates whose buildings become variants.</summary>
		private static readonly string[] Templates = { MarsRocket.InteriorTemplate, "bases/marsLander" };

		internal static string VariantId(string vanillaId) => Prefix + vanillaId;

		/// <summary>The variants that registered, vanilla id to variant id; filled by the building load.</summary>
		internal static readonly Dictionary<string, string> Registered = new Dictionary<string, string>();

		/// <summary>The element, its strings and the build category's strings; called from Mod 3's OnLoad.</summary>
		internal static void Install()
		{
			ElementRegistry.AddStrings(AlloyId, "Lander Alloy",
				"The structural alloy the Mars lander is built from. It has steel's strength and thermal numbers, but no "
				+ "foundry on Mars makes it and no ordinary recipe takes it: what is cut from the lander goes back into "
				+ "the lander.");
			ElementRegistry.AddStrings(MoltenId, "Molten Lander Alloy",
				"Lander Alloy above its 2700 K melting point. It freezes back into the alloy.");
			ElementRegistry.RegisterSolid(
				elementId: AlloyId,
				localizationID: "STRINGS.ELEMENTS.LANDERALLOY.NAME",
				specificHeatCapacity: SolidShc,
				thermalConductivity: SolidK,
				molarMass: SolidMolarMass,
				meltsTo: MoltenId,
				meltingPointK: MeltK,
				hardness: 50f,
				strength: 2f,
				materialCategory: "Special");
			ElementRegistry.SetArtDonor(AlloyId, SimHashes.Steel);
			ElementRegistry.RegisterLiquid(
				elementId: MoltenId,
				localizationID: "STRINGS.ELEMENTS.MOLTENLANDERALLOY.NAME",
				specificHeatCapacity: LiquidShc,
				thermalConductivity: LiquidK,
				molarMass: LiquidMolarMass,
				freezesTo: AlloyId,
				freezingPointK: FreezeK,
				boilsTo: MoltenId,
				boilingPointK: NeverK,
				defaultTemperatureK: 2000f,
				materialCategory: "Special");
			ElementRegistry.SetArtDonor(MoltenId, SimHashes.MoltenSteel);

			Strings.Add("STRINGS.UI.BUILDCATEGORIES." + Category.ToUpperInvariant() + ".NAME", "Lander");
			Strings.Add("STRINGS.UI.BUILDCATEGORIES." + Category.ToUpperInvariant() + ".TOOLTIP",
				"The Mars lander's own parts, built only from Lander Alloy. {Hotkey}");
			Strings.Add("STRINGS.UI.LANDERWELD.TITLE", "Weld");
			Strings.Add("STRINGS.UI.LANDERWELD.LABEL", "Welded");
			Strings.Add("STRINGS.UI.LANDERWELD.TOOLTIP",
				"A welded lander part cannot be deconstructed. Untick to cut the weld; deconstructing it then returns "
				+ "its Lander Alloy.");
		}

		/// <summary>
		/// The colony starts with SplitterTech complete so the CO2 Splitter can be built immediately. Its normal
		/// prerequisites cost 35 basic research points: 15 for Liquid Piping and 20 for Improved Oxygen. At 0.067
		/// points per second for a Learning-zero Duplicant, research would require about 525 seconds of work
		/// during the colony's limited initial air supply.
		/// </summary>
		internal static void StartResearched()
		{
			Tech tech = Db.Get().Techs.TryGet(SplitterTech);
			if (tech == null || Research.Instance == null || Game.Instance == null)
			{
				Debug.LogWarning("[Mod3DynamicPlanet] START-RESEARCHED " + SplitterTech + " not set: tech " + (tech != null)
					+ ", research " + (Research.Instance != null));
				return;
			}
			TechInstance ti = Research.Instance.GetOrAdd(tech);
			if (!ti.IsComplete())
			{
				ti.Purchased();
				Game.Instance.Trigger(-107300940, tech);
			}
			Debug.Log("[Mod3DynamicPlanet] START-RESEARCHED " + SplitterTech + " complete=" + ti.IsComplete());
		}

		/// <summary>
		/// Welds the lander's five craft modules; from <see cref="MarsRocket"/>'s InteriorReady, once, in the new
		/// colony. The interior world is the Clustercraft's own object (ClusterManager.CreateRocketInteriorWorld, :536),
		/// so its ModuleInterface lists the stack.
		/// </summary>
		internal static int WeldModules(WorldContainer interior)
		{
			Clustercraft craft = interior != null ? interior.GetComponent<Clustercraft>() : null;
			if (craft == null || craft.ModuleInterface == null) return 0;
			int welded = 0;
			foreach (Ref<RocketModuleCluster> module in craft.ModuleInterface.ClusterModules)
			{
				RocketModuleCluster m = module.Get();
				if (m == null) continue;
				KPrefabID id = m.GetComponent<KPrefabID>();
				id.AddTag(WeldedModuleTag, serialize: true);
				id.AddTag(GameTags.NoRocketRefund, serialize: true);
				Deconstructable d = m.GetComponent<Deconstructable>();
				if (d != null) d.SetAllowDeconstruction(false);
				// Its Deconstructable.OnSpawn ran before the weld, so the dig-out watch starts here (MarsPrompts).
				MarsPrompts.WatchDigOut(m);
				AddHullExhaust(m);
				welded++;
			}
			return welded;
		}

		/// <summary>Every saved weld comes back on load: allowDeconstruction is not [Serialize] (Deconstructable).</summary>
		[HarmonyPatch(typeof(Deconstructable), "OnSpawn")]
		internal static class Deconstructable_OnSpawn
		{
			private static void Postfix(Deconstructable __instance)
			{
				if (!__instance.HasTag(WeldedModuleTag)) return;
				__instance.SetAllowDeconstruction(false);
				MarsPrompts.WatchDigOut(__instance);
				AddHullExhaust(__instance);
			}
		}

		/// <summary>The lander's habitat lets its two hull ports out itself (<see cref="HullExhaust"/>); the other welded
		/// modules have no RocketConduitReceiver and get nothing. Since Mod3 0.5.95 it also draws Mars air in at its gas
		/// input port (<see cref="HullIntake"/>), for the cabin's pre-built splitter.</summary>
		private static void AddHullExhaust(KMonoBehaviour module)
		{
			if (module.GetComponent<RocketConduitReceiver>() != null) module.gameObject.AddOrGet<HullExhaust>();
			if (HullIntake.GasSender(module.gameObject) != null) module.gameObject.AddOrGet<HullIntake>();
		}

		/// <summary>
		/// Registers a variant of every id in <see cref="Variants"/>, once every mod's own configs are in
		/// (LoadGeneratedBuildings registers each IBuildingConfig type it finds, GeneratedBuildings), then
		/// the Lander build category. The category goes in after vanilla's own plan pass, which drops any
		/// entry whose def does not exist yet.
		/// </summary>
		/// Handles GameEvents.BuildingsLoaded. Previously used LoadGeneratedBuildings postfix.
		internal static class GeneratedBuildings_LoadGeneratedBuildings
		{
			internal static void Hook() => OniFramework.GameEvents.BuildingsLoaded += Run;

			private static void Run()
			{
				ReleaseLate();
				var table = Traverse.Create(BuildingConfigManager.Instance).Field("configTable")
					.GetValue<Dictionary<IBuildingConfig, BuildingDef>>();
				var byId = new Dictionary<string, IBuildingConfig>();
				if (table != null)
				{
					foreach (KeyValuePair<IBuildingConfig, BuildingDef> pair in table)
					{
						if (pair.Value != null && !(pair.Key is LanderVariantConfig)) byId[pair.Value.PrefabID] = pair.Key;
					}
				}
				var planned = new List<string>();
				foreach (string id in Variants)
				{
					if (!byId.TryGetValue(id, out IBuildingConfig inner))
					{
						Debug.LogWarning("[Mod3DynamicPlanet] lander gating: no registered config for " + id
							+ "; the lander keeps the vanilla building");
						continue;
					}
					// The four id-keyed sites (template joins, BuildingSettings, artable stages, the Great Hall's
					// ban) read the base through the framework. Registered BEFORE the
					// building, so BuildingConfigEvents.For(id) also configures the copy. A copy that
					// then fails to register leaves an alias with no prefab, which none of those sites can reach.
					PrefabAliases.Register(VariantId(id), id);
					try
					{
						BuildingConfigManager.Instance.RegisterBuilding(new LanderVariantConfig(id, inner));
					}
					catch (System.Exception e)
					{
						Debug.LogWarning("[Mod3DynamicPlanet] lander gating: the " + id + " variant failed: " + e);
						continue;
					}
					if (Assets.GetBuildingDef(VariantId(id)) == null) continue;
					Registered[id] = VariantId(id);
					planned.Add(VariantId(id));
				}
				AddCategory(planned);
				Debug.Log("[Mod3DynamicPlanet] lander gating: " + Registered.Count + "/" + Variants.Length
					+ " variants of Lander Alloy registered");
			}
		}

		private static void AddCategory(List<string> ids)
		{
			HashedString category = new HashedString(Category);
			HashCache.Get().Add(category.HashValue, Category);
			PlanScreen.IconNameMap[category] = "icon_category_rocketry";
			TUNING.BUILDINGS.PLANORDER.Add(new PlanScreen.PlanInfo(category, hideIfNotResearched: true, ids));
		}

		/// <summary>
		/// The Lander category and every variant in <see cref="Tech"/>, the CO2 Splitter in <see cref="SplitterTech"/>. A postfix on Db.Initialize,
		/// before Techs.PostProcess turns ids into TechItems, as Mod 5's Ic10Research.
		/// </summary>
		/// Handles GameEvents.DbInitialized. Previously used Db.Initialize postfix.
		internal static class Db_Initialize
		{
			internal static void Hook() => OniFramework.GameEvents.DbInitialized += Run;

			private static void Run()
			{
				Db __instance = Db.Get();
				var ids = new List<string>();
				foreach (string id in Variants) ids.Add(VariantId(id));
				Unlock(__instance, Tech, ids, "the lander parts");
				Unlock(__instance, SplitterTech, new List<string> { CO2SplitterConfig.Id }, "the CO2 Splitter");
				// The hab's parts need no research (NoResearch): the two panels that stood at the landing site are gone
				// and the crew builds its own from the cabin's Glass, and the airlock comes before any Super Computer.
				// The build menu locks a part whose TechItem is incomplete (PlanScreen). A building's TechItem
				// is made when it registers (BuildingDef, from BuildingConfigManager in
				// LoadGeneratedBuildings, after this hook), only for an id some tech lists (TechItems,
				// Techs); with none, IsTechItemComplete returns true (TechItems).
				foreach (string id in NoResearch)
				{
					Tech tech = __instance.Techs.TryGetTechForTechItem(id);
					if (tech == null)
					{
						Debug.LogWarning("[Mod3DynamicPlanet] lander gating: " + id + " is in no tech; it was buildable from the start");
						continue;
					}
					tech.unlockedItemIDs.Remove(id);
					Debug.Log("[Mod3DynamicPlanet] lander gating: " + id + " needs no research (was in " + tech.Id + ")");
				}
			}

			private static void Unlock(Db db, string techId, List<string> ids, string what)
			{
				Tech tech = db.Techs.TryGet(techId);
				if (tech == null)
				{
					Debug.LogWarning("[Mod3DynamicPlanet] lander gating: no tech " + techId
						+ "; " + what + " stay buildable from the start");
					return;
				}
				foreach (string id in ids)
				{
					if (!tech.unlockedItemIDs.Contains(id)) tech.unlockedItemIDs.Add(id);
				}
			}
		}

		/// <summary>
		/// Self-check probe: for each NoResearch part, the state the build menu reads, PlanScreen.GetBuildableStateForDef
		/// (PlanScreen; Tech while locked), and TechItems.IsTechItemComplete. Live: call
		/// Mod3DynamicPlanet.LanderGating.Gates.
		/// </summary>
		internal static string Gates()
		{
			var text = new System.Text.StringBuilder("gates");
			MethodInfo state = AccessTools.Method(typeof(PlanScreen), "GetBuildableStateForDef");
			foreach (string id in NoResearch)
			{
				BuildingDef def = Assets.GetBuildingDef(id);
				string menu = def == null ? "no def" : PlanScreen.Instance == null || state == null ? "no PlanScreen"
					: state.Invoke(PlanScreen.Instance, new object[] { def }).ToString();
				text.Append(" | ").Append(id).Append(" menu=").Append(menu)
					.Append(" researched=").Append(Db.Get().TechItems.IsTechItemComplete(id) ? 1 : 0);
			}
			return text.ToString();
		}

		/// <summary>
		/// In the lander's templates every building with a variant becomes it, made of the alloy. Once per template:
		/// the cache keeps the container (TemplateCache), and a rewritten id is no longer a vanilla one.
		/// </summary>
		[HarmonyPatch(typeof(TemplateCache), nameof(TemplateCache.GetTemplate))]
		internal static class TemplateCache_GetTemplate
		{
			private static void Postfix(string templatePath, TemplateContainer __result)
			{
				if (__result == null || __result.buildings == null || templatePath == null) return;
				bool ours = false;
				// The composer's moved copy is cached as "rocketinteriors::<template>@<dy>" (RocketInteriors) with
				// the shaft wire laid in every row where the template leaves the hatch unwired.
				// Convert those wire prefabs to lander copies so they do not appear as loose construction material.
				foreach (string t in Templates) if (templatePath.EndsWith(t) || templatePath.Contains("::" + t + "@")) ours = true;
				if (!ours) return;
				foreach (TemplateClasses.Prefab p in __result.buildings)
				{
					if (p == null || !Registered.TryGetValue(p.id, out string variant)) continue;
					p.id = variant;
					p.element = Alloy;
				}
			}
		}
	}

	/// <summary>
	/// Register this diagnostic only through LanderRigProbes under --mod3-lander. If Game.LateUpdate
	/// throws while the colony opens, log any body dereferences that are temporarily null and rethrow
	/// the original exception. Keep the diagnostic out of normal player games.
	/// </summary>
	internal static class Game_LateUpdate_Diagnostic
	{
		private static System.Exception Finalizer(Game __instance, System.Exception __exception)
		{
			if (__exception is System.NullReferenceException)
			{
				Debug.LogWarning(string.Format("[Mod3DynamicPlanet] Game.LateUpdate NRE: OnSpawnComplete {0}, "
					+ "SimDebugView {1}, Camera.main {2}, ClusterManager {3}, activeWorld {4}, gasFlowVisualizer {5}, "
					+ "liquidFlowVisualizer {6}, solidFlowVisualizer {7}, statusItemRenderer {8}, SelectTool {9}, "
					+ "GenericGameSettings {10}",
					__instance.OnSpawnComplete != null ? "set" : "null", SimDebugView.Instance != null,
					Camera.main != null, ClusterManager.Instance != null,
					ClusterManager.Instance != null && ClusterManager.Instance.activeWorld != null,
					Traverse.Create(__instance).Field("gasFlowVisualizer").GetValue() != null,
					Traverse.Create(__instance).Field("liquidFlowVisualizer").GetValue() != null,
					Traverse.Create(__instance).Field("solidFlowVisualizer").GetValue() != null,
					Traverse.Create(__instance).Field("statusItemRenderer").GetValue() != null,
					SelectTool.Instance != null, Klei.GenericGameSettings.instance != null ? "set" : "null"));
			}
			return __exception;
		}
	}

	/// <summary>
	/// A lander part: the vanilla building, one material slot of Lander Alloy at the sum of its vanilla masses, in the
	/// Lander category. Every step forwards to the vanilla config, so whatever another mod patches into that config
	/// (Mod 2's SolarPanelConfig postfix, for one) holds for the variant too.
	///
	/// LoadGeneratedBuildings instantiates every concrete IBuildingConfig it finds with no arguments
	/// (GeneratedBuildings, outside its try), so this class keeps a parameterless constructor; an instance made
	/// that way requires a DLC that does not exist, and RegisterBuilding returns before it builds anything
	/// (BuildingConfigManager.cs RegisterBuilding, DlcManager.IsCorrectDlcSubscribed).
	/// </summary>
	public sealed class LanderVariantConfig : IBuildingConfig
	{
		private static readonly string[] Never = { "Mod3LanderVariantTemplate" };

		private readonly string vanillaId;
		private readonly IBuildingConfig inner;

		public LanderVariantConfig()
		{
		}

		internal LanderVariantConfig(string vanillaId, IBuildingConfig inner)
		{
			this.vanillaId = vanillaId;
			this.inner = inner;
		}

		public override string[] GetRequiredDlcIds() => inner == null ? Never : inner.GetRequiredDlcIds();

		public override string[] GetForbiddenDlcIds() => inner == null ? null : inner.GetForbiddenDlcIds();

#pragma warning disable CS0618, CS0672
		public override string[] GetDlcIds() => inner == null ? null : inner.GetDlcIds();
#pragma warning restore CS0618, CS0672

		public override BuildingDef CreateBuildingDef()
		{
			BuildingDef def = inner.CreateBuildingDef();
			string id = LanderGating.VariantId(vanillaId);
			string vanillaKey = "STRINGS.BUILDINGS.PREFABS." + vanillaId.ToUpperInvariant() + ".";
			string key = "STRINGS.BUILDINGS.PREFABS." + id.ToUpperInvariant() + ".";
			Strings.Add(key + "NAME", UI.FormatAsLink("Lander " + UI.StripLinkFormatting(Strings.Get(vanillaKey + "NAME")),
				id.ToUpperInvariant()));
			Strings.Add(key + "DESC", Strings.Get(vanillaKey + "DESC"));
			Strings.Add(key + "EFFECT", Strings.Get(vanillaKey + "EFFECT")
				+ "\n\nBuilt only from Lander Alloy, and lands welded.");
			def.PrefabID = id;
			float mass = 0f;
			if (def.Mass != null) foreach (float m in def.Mass) mass += m;
			def.MaterialCategory = new[] { LanderGating.AlloyId };
			def.Mass = new[] { mass };
			def.ShowInBuildMenu = true;
			return def;
		}

		public override void ConfigureBuildingTemplate(GameObject go, Tag prefab_tag)
		{
			inner.ConfigureBuildingTemplate(go, prefab_tag);
			go.GetComponent<KPrefabID>().AddTag(new Tag(vanillaId));
			// Allow SuitMarker to recognize lander copies of suit docks as well as vanilla dock ids.
			// GetAttachedLockers stops at the first building whose prefab id is not in LockerTags, and its
			// default list contains only SuitLocker. Without the lander id, the checkpoint sees no docks and
			// refuses suitless outward crossings. Keep the vanilla id first so ordinary docks still count.
			SuitMarker marker = go.GetComponent<SuitMarker>();
			if (marker != null && marker.LockerTags != null)
			{
				List<Tag> tags = new List<Tag>(marker.LockerTags);
				foreach (Tag t in marker.LockerTags) tags.Add(new Tag(LanderGating.VariantId(t.Name)));
				marker.LockerTags = tags.ToArray();
			}
		}

		public override void DoPostConfigureComplete(GameObject go)
		{
			inner.DoPostConfigureComplete(go);
			go.AddOrGet<LanderWeld>();
			// Derive the crater-bed appearance of the broken landing pad from its saved HP.
			if (vanillaId == "LaunchPad") go.AddOrGet<CraterBed>();
			// Resize the lander's Large Battery through LargeBatteryJoules to support the scrubber loop for
			// three cycles. At 450 W for three 600-second cycles, the load uses 810 kJ above the chip's 25
			// percent airlock reserve. The combined battery requirement is 1080 kJ, including the cabin's 10
			// kJ Battery. The vanilla Large Battery holds 40 kJ; Mod 6's NosePower fills the resized battery
			// to Capacity.
			if (vanillaId == "BatteryMedium") go.GetComponent<Battery>().capacity = LanderGating.LargeBatteryJoules;
			Tag vanilla = new Tag(vanillaId);
			Tag own = go.GetComponent<KPrefabID>().PrefabTag;
			foreach (FieldInfo f in typeof(OverlayScreen).GetFields(BindingFlags.Public | BindingFlags.Static))
			{
				if (f.GetValue(null) is HashSet<Tag> set && set.Contains(vanilla)) set.Add(own);
			}
		}

		public override void DoPostConfigurePreview(BuildingDef def, GameObject go)
		{
			inner.DoPostConfigurePreview(def, go);
		}

		public override void DoPostConfigureUnderConstruction(GameObject go)
		{
			inner.DoPostConfigureUnderConstruction(go);
		}

		public override void ConfigurePost(BuildingDef def)
		{
			inner.ConfigurePost(def);
		}
	}

	/// <summary>
	/// The weld on a lander part : welded when it spawns, so it ignores a deconstruct order
	/// (Deconstructable.OnDeconstruct:437-443) and its menu has no Deconstruct button. The side screen's
	/// checkbox cuts it; vanilla's SingleCheckboxSideScreen shows any ICheckboxControl. Saved, because
	/// allowDeconstruction is not (Deconstructable).
	/// </summary>
	[SerializationConfig(MemberSerialization.OptIn)]
	public sealed class LanderWeld : KMonoBehaviour, ICheckboxControl
	{
		[Serialize]
		private bool welded = true;

		[MyCmpReq]
		private Deconstructable deconstructable;

		public bool Welded
		{
			get => welded;
			set
			{
				welded = value;
				Apply();
				Trigger((int)GameHashes.RefreshUserMenu);
			}
		}

		protected override void OnSpawn()
		{
			base.OnSpawn();
			Apply();
			MarsPrompts.WatchDigOut(this);
		}

		private void Apply()
		{
			if (deconstructable != null) deconstructable.SetAllowDeconstruction(!welded);
		}

		public string CheckboxTitleKey => "STRINGS.UI.LANDERWELD.TITLE";

		public string CheckboxLabel => Strings.Get("STRINGS.UI.LANDERWELD.LABEL");

		public string CheckboxTooltip => Strings.Get("STRINGS.UI.LANDERWELD.TOOLTIP");

		public bool GetCheckboxValue() => welded;

		public void SetCheckboxValue(bool value) => Welded = value;
	}
}
