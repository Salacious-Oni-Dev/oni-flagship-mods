using System.Collections.Generic;
using HarmonyLib;
using TUNING;
using UnityEngine;

namespace Mod5AutomationIc10
{
    // The electronics tier: solder, a silicon die and the IC10 chip, and the IC Housing built from
    // the chip.
    //
    // Stationeers makes the chip in the Electronics Printer (electronics.xml ItemIntegratedCircuit10:
    // Gold 10, Steel 4, Electrum 5, Solder 2; 40 s, 4000 J) and the solder in the Furnace
    // (furnace.xml ItemSolderIngot: Iron 0.5 + Lead 0.5, 350..550 K, 1000 kPa and up). Here, with one
    // Stationeers unit read as 1 kg:
    //
    // Solder Metal Refinery 1 kg Iron + 1 kg Lead -> 2 solder (1 kg each)
    // Silicon die Crafting Station 5 kg Silicon -> 1 die (5 kg)
    // IC10 chip Crafting Station 10 kg Gold + 4 kg Steel
    // + 2 solder + 1 die -> 1 chip (21 kg)
    //
    // The die takes Electrum's place. Each item weighs
    // what went into it, so no recipe makes or loses mass. The Metal Refinery is ONI's alloy maker
    // (Steel is made there) and the Crafting Station is the base game's crafted-item bench; the
    // Soldering Station (AdvancedCraftingTable) would fit better but needs DLC3.
    //
    // Silicon: SDK-Project-Helper-Chem2 registers it (placeholder id "Silicon"). Until that lands
    // the die takes Sand instead, and the log says so once at load.
    //
    // The housing takes the chip as its second construction material, beside refined metal. Deconstructing it gives the chip back; the program stays in the
    // housing. The game's material picker lists an item only if its tag is in
    // GameTags.MaterialBuildingElements (MaterialSelector.GetValidMaterials), as Reed Fiber's
    // BuildingFiber is for the carpet tile, so the chip's tag is added there.
    //
    // Written against the decomp. NOT RUN in the game.
    internal static class Ic10Electronics
    {
        public const string SolderId = "Ic10Solder";
        public const string DieId = "Ic10SiliconDie";
        public const string ChipId = "Ic10Chip";

        // Mod 2's Silicon. The die's input once it is registered; a registered
        // element has no SimHashes name, so it is found by its tag.
        public const string SiliconId = "Silicon";

        public const float SolderIron = 1f;
        public const float SolderLead = 1f;
        public const float SolderMade = 2f;
        public const float SolderUnitMass = (SolderIron + SolderLead) / SolderMade;

        public const float DieSilicon = 5f;
        public const float DieUnitMass = DieSilicon;

        public const float ChipGold = 10f;
        public const float ChipSteel = 4f;
        public const float ChipSolder = 2f;
        public const float ChipDie = 1f;
        public const float ChipUnitMass = ChipGold + ChipSteel + ChipSolder * SolderUnitMass + ChipDie * DieUnitMass;

        // electronics.xml ItemIntegratedCircuit10 <Time>; the solder takes Steel's 40 s at the
        // refinery, and the die the chip's.
        public const float RecipeSeconds = 40f;

        // The tech the housing sits in. Each recipe needs it.
        public const string TechId = "Multiplexing";

        public const string RefineryId = "MetalRefinery";
        public const string CraftingId = "CraftingTable";

        // The housing's construction: refined metal as before, and one chip.
        public const float HousingChips = 1f;

        public static readonly Tag ChipTag = TagManager.Create(ChipId);

        private static bool warnedStandIn;

        // The die's input: Silicon when an element has that tag, else Sand.
        public static Tag DieInput
        {
            get
            {
                Tag silicon = TagManager.Create(SiliconId);
                if (ElementLoader.GetElement(silicon) != null)
                {
                    return silicon;
                }
                if (!warnedStandIn)
                {
                    warnedStandIn = true;
                    Mod5Log.Warn("electronics: no element \"" + SiliconId + "\" registered; the silicon die takes Sand as a stand-in");
                }
                return SimHashes.Sand.CreateTag();
            }
        }

        public static bool SiliconRegistered => ElementLoader.GetElement(TagManager.Create(SiliconId)) != null;

        // Mod.OnLoad: before any material picker or DefaultElements call reads the set.
        public static void InstallMaterialTag()
        {
            GameTags.MaterialBuildingElements.Add(ChipTag);
        }

        public static string[] HousingMaterials => new[] { MATERIALS.REFINED_METALS[0], ChipId };

        public static float[] HousingMasses(float metal) => new[] { metal, HousingChips };

        private static string RequiredTech()
        {
            Database.Techs techs = Db.Get().Techs;
            if (techs != null && techs.TryGet(TechId) != null)
            {
                return TechId;
            }
            Mod5Log.Warn("electronics: no tech " + TechId + "; the solder, die and chip recipes need no research");
            return null;
        }

        internal static ComplexRecipe AddSolderRecipe()
        {
            ComplexRecipe.RecipeElement[] ingredients =
            {
                new ComplexRecipe.RecipeElement(SimHashes.Iron.CreateTag(), SolderIron),
                new ComplexRecipe.RecipeElement(SimHashes.Lead.CreateTag(), SolderLead),
            };
            ComplexRecipe.RecipeElement[] results =
            {
                new ComplexRecipe.RecipeElement(TagManager.Create(SolderId), SolderMade, ComplexRecipe.RecipeElement.TemperatureOperation.AverageTemperature),
            };
            return new ComplexRecipe(ComplexRecipeManager.MakeRecipeID(RefineryId, ingredients, results), ingredients, results)
            {
                time = RecipeSeconds,
                description = Strings.Get("STRINGS.ITEMS.INDUSTRIAL_PRODUCTS." + SolderId.ToUpperInvariant() + ".RECIPE_DESC"),
                nameDisplay = ComplexRecipe.RecipeNameDisplay.IngredientToResult,
                fabricators = new List<Tag> { TagManager.Create(RefineryId) },
                requiredTech = RequiredTech(),
            };
        }

        internal static List<ComplexRecipe> AddCraftingRecipes()
        {
            ComplexRecipe.RecipeElement[] dieIn =
            {
                new ComplexRecipe.RecipeElement(DieInput, DieSilicon),
            };
            ComplexRecipe.RecipeElement[] dieOut =
            {
                new ComplexRecipe.RecipeElement(TagManager.Create(DieId), 1f, ComplexRecipe.RecipeElement.TemperatureOperation.AverageTemperature),
            };
            ComplexRecipe die = new ComplexRecipe(ComplexRecipeManager.MakeRecipeID(CraftingId, dieIn, dieOut), dieIn, dieOut)
            {
                time = RecipeSeconds,
                description = Strings.Get("STRINGS.ITEMS.INDUSTRIAL_PRODUCTS." + DieId.ToUpperInvariant() + ".RECIPE_DESC"),
                nameDisplay = ComplexRecipe.RecipeNameDisplay.Result,
                fabricators = new List<Tag> { TagManager.Create(CraftingId) },
                requiredTech = RequiredTech(),
                sortOrder = 10,
            };

            ComplexRecipe.RecipeElement[] chipIn =
            {
                new ComplexRecipe.RecipeElement(SimHashes.Gold.CreateTag(), ChipGold),
                new ComplexRecipe.RecipeElement(SimHashes.Steel.CreateTag(), ChipSteel),
                new ComplexRecipe.RecipeElement(TagManager.Create(SolderId), ChipSolder),
                new ComplexRecipe.RecipeElement(TagManager.Create(DieId), ChipDie),
            };
            ComplexRecipe.RecipeElement[] chipOut =
            {
                new ComplexRecipe.RecipeElement(ChipTag, 1f, ComplexRecipe.RecipeElement.TemperatureOperation.AverageTemperature),
            };
            ComplexRecipe chip = new ComplexRecipe(ComplexRecipeManager.MakeRecipeID(CraftingId, chipIn, chipOut), chipIn, chipOut)
            {
                time = RecipeSeconds,
                description = Strings.Get("STRINGS.ITEMS.INDUSTRIAL_PRODUCTS." + ChipId.ToUpperInvariant() + ".RECIPE_DESC"),
                nameDisplay = ComplexRecipe.RecipeNameDisplay.Result,
                fabricators = new List<Tag> { TagManager.Create(CraftingId) },
                requiredTech = RequiredTech(),
                sortOrder = 11,
            };
            return new List<ComplexRecipe> { die, chip };
        }

        // A loose item that weighs unitMass per unit, as the base game's gasket and data bank are.
        internal static GameObject CreateItem(string id, float unitMass, string anim, SimHashes element, List<Tag> tags)
        {
            string key = "STRINGS.ITEMS.INDUSTRIAL_PRODUCTS." + id.ToUpperInvariant() + ".";
            GameObject go = EntityTemplates.CreateLooseEntity(id, Strings.Get(key + "NAME"), Strings.Get(key + "DESC"),
                unitMass, true, Assets.GetAnim(anim), "object", Grid.SceneLayer.Front,
                EntityTemplates.CollisionShape.RECTANGLE, 0.6f, 0.5f, true, 0, element, tags);
            go.AddOrGet<EntitySplitter>();
            return go;
        }

        internal static List<Tag> ItemTags(params Tag[] extra)
        {
            List<Tag> tags = new List<Tag> { GameTags.IndustrialProduct, GameTags.MiscPickupable, GameTags.PedestalDisplayable };
            tags.AddRange(extra);
            return tags;
        }
    }

    // DRAFT ART: base-game kanims stand in until the items have their own.
    public class Ic10SolderConfig : IEntityConfig
    {
        public GameObject CreatePrefab() => Ic10Electronics.CreateItem(Ic10Electronics.SolderId,
            Ic10Electronics.SolderUnitMass, "gasket_kanim", SimHashes.Lead, Ic10Electronics.ItemTags(GameTags.IndustrialIngredient));

        public void OnPrefabInit(GameObject inst)
        {
        }

        public void OnSpawn(GameObject inst)
        {
        }

        // net48 has no default interface methods, so the obsolete member is spelt out. null:
        // no DLC needed, as the base game's gasket.
        public string[] GetDlcIds() => null;
    }

    public class Ic10SiliconDieConfig : IEntityConfig
    {
        // Made of what the die recipe takes: Silicon once registered, Sand (the stand-in) until then.
        public GameObject CreatePrefab()
        {
            Element silicon = ElementLoader.GetElement(TagManager.Create(Ic10Electronics.SiliconId));
            SimHashes element = silicon != null ? silicon.id : SimHashes.Sand;
            return Ic10Electronics.CreateItem(Ic10Electronics.DieId, Ic10Electronics.DieUnitMass,
                "vacillator_charge_kanim", element, Ic10Electronics.ItemTags(GameTags.IndustrialIngredient));
        }

        public void OnPrefabInit(GameObject inst)
        {
        }

        public void OnSpawn(GameObject inst)
        {
        }

        // net48 has no default interface methods, so the obsolete member is spelt out. null:
        // no DLC needed, as the base game's gasket.
        public string[] GetDlcIds() => null;
    }

    public class Ic10ChipConfig : IEntityConfig
    {
        // Gold is most of its mass. Its own tag is the housing's material category.
        public GameObject CreatePrefab() => Ic10Electronics.CreateItem(Ic10Electronics.ChipId,
            Ic10Electronics.ChipUnitMass, "floppy_disc_kanim", SimHashes.Gold, Ic10Electronics.ItemTags(Ic10Electronics.ChipTag));

        public void OnPrefabInit(GameObject inst)
        {
        }

        public void OnSpawn(GameObject inst)
        {
        }

        // net48 has no default interface methods, so the obsolete member is spelt out. null:
        // no DLC needed, as the base game's gasket.
        public string[] GetDlcIds() => null;
    }

    // Handles BuildingConfigEvents TemplateConfigured, were
    // postfixes on the two configs' ConfigureBuildingTemplate. Hook runs in OnLoad, before
    // the buildings load.
    public static class Ic10ElectronicsRefineryPatch
    {
        internal static void Hook()
        {
            OniFramework.BuildingConfigEvents.For(MetalRefineryConfig.ID).TemplateConfigured += (go, def) => Ic10Electronics.AddSolderRecipe();
        }
    }

    public static class Ic10ElectronicsCraftingPatch
    {
        internal static void Hook()
        {
            OniFramework.BuildingConfigEvents.For(CraftingTableConfig.ID).TemplateConfigured += (go, def) => Ic10Electronics.AddCraftingRecipes();
        }
    }

    internal static class Ic10ElectronicsStrings
    {
        internal static void Install()
        {
            Add(Ic10Electronics.SolderId, "Solder",
                "An alloy of iron and lead that joins the parts of a circuit.",
                "Melts iron and lead together into solder, for integrated circuits.");
            Add(Ic10Electronics.DieId, "Silicon Die",
                "A slice of silicon that the logic of an integrated circuit is etched into.",
                "Cuts a silicon die for an integrated circuit.");
            Add(Ic10Electronics.ChipId, "Integrated Circuit (IC10)",
                "A programmable chip, the heart of an IC Housing. Build one into a housing to run an IC10 program.",
                "Assembles an IC10 chip from gold, steel, solder and a silicon die.");
        }

        private static void Add(string id, string name, string desc, string recipe)
        {
            string key = "STRINGS.ITEMS.INDUSTRIAL_PRODUCTS." + id.ToUpperInvariant() + ".";
            Strings.Add(key + "NAME", name);
            Strings.Add(key + "DESC", desc);
            Strings.Add(key + "RECIPE_DESC", recipe);
        }
    }
}
