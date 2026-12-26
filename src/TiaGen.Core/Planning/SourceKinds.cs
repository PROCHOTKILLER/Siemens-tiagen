using System;

namespace TiaGen.Core.Planning
{
    /// <summary>Classifies the "kind" of a PLC source.</summary>
    public static class SourceKinds
    {
        public static bool IsOrganizationBlock(string kind) => IsAny(kind, "ob", "xmlob", "ladob");

        /// <summary>Imported as SimaticML, either directly or generated from LAD JSON.</summary>
        public static bool IsBlockImport(string kind) => IsAny(kind, "xml", "xmlob", "lad", "ladob", "xmldb");

        /// <summary>A global data block as SimaticML; imported before the textual sources that use it.</summary>
        public static bool IsDataBlockImport(string kind) => IsAny(kind, "xmldb");

        public static bool IsLad(ResolvedSourceItem item)
        {
            return IsAny(item.Kind, "lad", "ladob") ||
                   (IsBlockImport(item.Kind) && !IsDataBlockImport(item.Kind) &&
                    item.AbsolutePath.EndsWith(".lad.json", StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Generation order: UDTs, data blocks, other blocks, organization blocks.</summary>
        public static int OrderRank(string kind)
        {
            if (IsAny(kind, "udt")) return 0;
            if (IsAny(kind, "db", "xmldb")) return 1;
            return IsOrganizationBlock(kind) ? 3 : 2;
        }

        private static bool IsAny(string kind, params string[] candidates)
        {
            return Array.Exists(candidates, c => string.Equals(kind, c, StringComparison.OrdinalIgnoreCase));
        }
    }
}
