using System;
using System.Collections.Generic;

namespace TiaGen.Core.Hardware
{
    /// <summary>The one place that lists device item attributes which are not exported or not taken from a file.</summary>
    public static class ItemSettingsExclusions
    {
        // [INTENT AND RATIONALE] Identity and network data belong to the manifest (name, ip, modules), not to a copied settings file.
        private static readonly HashSet<string> NotFromFile = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Name", "Comment", "CommentML", "Author",
            "Address", "StartAddress", "SubnetMask", "RouterAddress", "UseRouter",
            "PnDeviceName", "PnDeviceNameConverted", "PnDeviceNameAutoGeneration", "PnDeviceNumber"
        };

        public static bool IsSecret(string name)
        {
            return name != null &&
                   (name.IndexOf("Password", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    name.IndexOf("Secret", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        public static bool IsExportable(string name)
        {
            return !string.IsNullOrEmpty(name) &&
                   !string.Equals(name, "Name", StringComparison.OrdinalIgnoreCase) &&
                   !IsSecret(name);
        }

        public static bool MayApplyFromFile(string name)
        {
            return IsExportable(name) && !NotFromFile.Contains(name);
        }
    }
}
