using System;
using System.Collections.Generic;
using TiaGen.Core.Manifest;

namespace TiaGen.Core.Hardware
{
    /// <summary>Finds the device items and channels that a settings entry refers to.</summary>
    public static class HardwareItemMatcher
    {
        /// <summary>
        /// Indexes of the paths that equal <paramref name="item"/> or end with "/" + item. The comparison is on
        /// whole text because module names may themselves contain "/".
        /// </summary>
        /// <param name="itemPaths">Paths of all items of one device.</param>
        /// <param name="item">Item name or path suffix.</param>
        /// <param name="preferExactPath">For full paths from an export: an exact path wins over longer ones.</param>
        public static List<int> FindItems(IReadOnlyList<string> itemPaths, string item, bool preferExactPath)
        {
            var exact = new List<int>();
            var matches = new List<int>();
            if (string.IsNullOrEmpty(item)) return matches;

            for (int i = 0; i < itemPaths.Count; i++)
            {
                if (string.Equals(itemPaths[i], item, StringComparison.OrdinalIgnoreCase))
                {
                    exact.Add(i);
                    matches.Add(i);
                }
                else if (itemPaths[i].EndsWith("/" + item, StringComparison.OrdinalIgnoreCase))
                {
                    matches.Add(i);
                }
            }
            return preferExactPath && exact.Count > 0 ? exact : matches;
        }

        public static bool ChannelMatches(ChannelSettingsSpec spec, int number, string type, string ioType)
        {
            return spec.Number == number &&
                   (string.IsNullOrEmpty(spec.Type) || string.Equals(spec.Type, type, StringComparison.OrdinalIgnoreCase)) &&
                   (string.IsNullOrEmpty(spec.IoType) || string.Equals(spec.IoType, ioType, StringComparison.OrdinalIgnoreCase));
        }
    }
}
