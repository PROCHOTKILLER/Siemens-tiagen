using System;

namespace TiaGen.Core.Planning
{
    /// <summary>Classifies the "kind" of a PLC source.</summary>
    public static class SourceKinds
    {
        public static bool IsOrganizationBlock(string kind) => IsAny(kind, "ob", "xmlob", "ladob");

        /// <summary>Imported as SimaticML, either directly or generated from LAD JSON.</summary>
        public static bool IsBlockImport(string kind) => IsAny(kind, "xml", "xmlob", "lad", "ladob");

        public static bool IsLad(ResolvedSourceItem item)
        {
            return IsAny(item.Kind, "lad", "ladob") ||
                   (IsBlockImport(item.Kind) && item.AbsolutePath.EndsWith(".lad.json", StringComparison.OrdinalIgnoreCase));
        }

        private static bool IsAny(string kind, params string[] candidates)
        {
            return Array.Exists(candidates, c => string.Equals(kind, c, StringComparison.OrdinalIgnoreCase));
        }
    }
}
