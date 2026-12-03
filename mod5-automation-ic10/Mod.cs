using HarmonyLib;
using KMod;

namespace Mod5AutomationIc10
{
    // Flagship 3, Mod 5: Automation / IC10.
    //
    // The language is in Ic10.dll, which has no game in it and ships beside this assembly.
    // This assembly is the game side: the IC Housing building, the adapter that makes any
    // ONI building a device, the data cable, the logic units and the program editor.
    //
    // It needs OniFramework, and the SDK's replacement SimDLL for the atmosphere readings
    // (a mixed cell's temperature, pressure and gas ratios come through GasMixtureFacade).
    public class Mod : UserMod2
    {
        public override void OnLoad(Harmony harmony)
        {
            // Every [HarmonyPatch] in this assembly is applied by PatchTable.Register below the version floors.

            // Uses OniFramework.DataDevices to expose other mods' buildings as devices,
            // and GasMixtureFacade.TryGetTemperature for atmosphere temperature readings.
            // Self-tests use RigHarness, RigRegistry, RigSaves, BlueprintWorld.Active,
            // BlueprintRig.Install and the canvas HUD helpers. PipeFlowField supplies pipe
            // flow directions; GasMixtureFacade.MixedRunsLevelled reports mixture transport.
            // The framework also supplies the Library hooks used below.
            OniFramework.FrameworkVersion.Require(0, 3, "Mod5AutomationIc10");
            // Library: GameEvents (DbInitialized, FrameStarting,
            // BuildingDefAdded), BuildingConfigEvents, SideScreens, OverlayRegistry and
            // PrefabAliases.UtilityConnectionPlaced, which replace thirteen of this mod's Harmony
            // patches. Was 1.5: BuildingSettings, through which another mod wires a housing it did
            // not build.
            // Library : PatchTable.Register(assembly, harmony) and PatchTable.Declare.
            OniFramework.LibraryVersion.Require(1, 4, "Mod5AutomationIc10");
            // step: the patch table applies this assembly's [HarmonyPatch] classes
            // under Klei's Harmony id for this mod, so Klei's crash report still names the mod for a method it
            // patched. Was base.OnLoad -> PatchAll, the first line of OnLoad; it runs
            // here, after the version floors and before anything below. A class whose target is gone is logged
            // MISSING and skipped instead of stopping every later class.
            OniFramework.PatchTable.Register(assembly, harmony);
            Ic10HousingSettings.Install();
            Ic10ConsoleSettings.Install();
            Ic10HoverReadout.Install(harmony);

            Ic10ElectronicsStrings.Install();
            Ic10Electronics.InstallMaterialTag();
            Ic10HousingStrings.Install();
            Ic10ConsoleStrings.Install();
            Ic10DataCableStrings.Install();
            Ic10DataOverlayStrings.Install();
            Ic10DataOverlayRegistration.Hook();
            Ic10TransformerCapStrings.Install();
            Ic10BrickStrings.Install();
            Ic10UnitStrings.Install();
            Ic10SorterStrings.Install();
            // step: the hooks that were [HarmonyPatch] classes (see each Hook).
            Ic10ConsoleChores.Hook();
            Ic10Research.Hook();
            Game_Update_Ic10DataGrid.Hook();
            TemplateLoader_PlaceUtilityConnection_Ic10.Hook();
            Ic10ChecklistPrefabPatch.Hook();
            Ic10ElectronicsRefineryPatch.Hook();
            Ic10ElectronicsCraftingPatch.Hook();
            Ic10HousingSideScreen.Hook();
            Ic10ConsoleSideScreen.Hook();
            Ic10UnitSideScreen.Hook();
            Mod5Log.Info("loaded: IC Housing, Console, Data Cable and bridge, data overlay, " + Ic10Devices.Enums.LogicType.Count + " logic types");
        }
    }
}
