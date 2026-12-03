using System.Collections.Generic;

namespace Mod3DynamicPlanet
{
    // Demand targets full storage and full suit tanks; the ONI 95% usability gate stays separate.
    internal static class DockFeedDemand
    {
        internal static bool Read(double oxygen, double capacity, IEnumerable<double> suitLevels)
        {
            if (oxygen < capacity) return true;
            foreach (double level in suitLevels)
                if (level < 1.0) return true;
            return false;
        }
    }
}
