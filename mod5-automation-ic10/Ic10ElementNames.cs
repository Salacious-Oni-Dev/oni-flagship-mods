using System.Collections.Generic;
using HarmonyLib;
using Ic10;

namespace Mod5AutomationIc10
{
    // What a script calls an element, and the `Element.<id>` names.
    //
    // An element's name is its tag's name: the elementId in its YAML entry
    // (ElementLoader.CollectElementsFromYAML: TagManager.Create(item.elementId,...)). For a
    // vanilla element that is the SimHashes name. For one another mod registers (Mod 2's
    // Pollutant, Chem's Silicon), SimHashes has no name, and `element.id.ToString` gives the
    // number. Mod 5 hashed `id.ToString` until, so for such an element `RatioPollutant`
    // and `HASH("Pollutant")` could never match. Found by reading the code, NOT RUN.
    internal static class Ic10ElementNames
    {
        private static bool installed;

        public static string NameOf(Element element)
        {
            return element == null ? null : element.tag.Name;
        }

        public static int HashOf(Element element)
        {
            return element == null ? 0 : Ic10Math.Hash(element.tag.Name);
        }

        public static int HashOf(SimHashes id)
        {
            return HashOf(ElementLoader.FindElementByHash(id));
        }

        // Adds `Element.<id>` for every loaded element to the chip's names, once.
        internal static void Install()
        {
            if (installed || ElementLoader.elements == null)
            {
                return;
            }
            installed = true;
            List<string> ids = new List<string>();
            foreach (Element element in ElementLoader.elements)
            {
                if (element != null)
                {
                    ids.Add(NameOf(element));
                }
            }
            Ic10EnumTable table = Ic10OniTables.ElementNames(ids);
            Ic10Devices.Enums.AddBasic(Ic10OniTables.ElementPrefix, table);
            int electronics = 0;
            int value;
            foreach (string id in Ic10OniTables.ElectronicsElements)
            {
                if (table.TryGet(id, out value))
                {
                    electronics++;
                }
            }
            Mod5Log.Info("element names: " + table.Count + " Element.* constants, " + electronics + " of "
                + Ic10OniTables.ElectronicsElements.Length + " electronics elements registered");
        }
    }

    // ElementLoader.Load ends with every element in place, those the framework's registry adds
    // included (they come in through CollectElementsFromYAML, which Load calls).
    [HarmonyPatch(typeof(ElementLoader), nameof(ElementLoader.Load))]
    public static class Ic10ElementNamesPatch
    {
        public static void Postfix() => Ic10ElementNames.Install();
    }
}
