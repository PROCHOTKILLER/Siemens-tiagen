using System;
using System.Linq;
using Siemens.Engineering.SW;
using Siemens.Engineering.SW.Blocks;
using Siemens.Engineering.SW.Tags;
using Siemens.Engineering.SW.Types;

namespace TiaGen.Openness.Executors
{
    /// <summary>Opens PLC folders by a slash separated path and creates the missing ones.</summary>
    internal static class PlcGroups
    {
        /// <summary>The named folder, or the root folder when the path is empty.</summary>
        public static PlcBlockGroup EnsureBlockGroup(PlcSoftware plc, string path)
        {
            return string.IsNullOrWhiteSpace(path) ? (PlcBlockGroup)plc.BlockGroup : EnsureBlockUserGroup(plc, path);
        }

        /// <inheritdoc cref="EnsureBlockGroup"/>
        public static PlcTypeGroup EnsureTypeGroup(PlcSoftware plc, string path)
        {
            return string.IsNullOrWhiteSpace(path) ? (PlcTypeGroup)plc.TypeGroup : EnsureTypeUserGroup(plc, path);
        }

        /// <inheritdoc cref="EnsureBlockGroup"/>
        public static PlcTagTableGroup EnsureTagTableGroup(PlcSoftware plc, string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return plc.TagTableGroup;

            PlcTagTableUserGroup current = null;
            foreach (string part in Split(path))
            {
                PlcTagTableUserGroupComposition groups = current == null ? plc.TagTableGroup.Groups : current.Groups;
                current = groups.Find(part) ?? groups.Create(part);
            }
            return current;
        }

        public static PlcBlockUserGroup EnsureBlockUserGroup(PlcSoftware plc, string path)
        {
            PlcBlockUserGroup current = null;
            foreach (string part in Split(path))
            {
                PlcBlockUserGroupComposition groups = current == null ? plc.BlockGroup.Groups : current.Groups;
                current = groups.Find(part) ?? groups.Create(part);
            }
            return current;
        }

        public static PlcTypeUserGroup EnsureTypeUserGroup(PlcSoftware plc, string path)
        {
            PlcTypeUserGroup current = null;
            foreach (string part in Split(path))
            {
                PlcTypeUserGroupComposition groups = current == null ? plc.TypeGroup.Groups : current.Groups;
                current = groups.Find(part) ?? groups.Create(part);
            }
            return current;
        }

        private static string[] Split(string path)
        {
            return path.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries).Select(p => p.Trim()).ToArray();
        }
    }
}
