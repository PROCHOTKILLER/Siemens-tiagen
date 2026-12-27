using System;
using System.Collections.Generic;
using System.Linq;
using TiaGen.Core.Localization;
using TiaGen.Core.Manifest;
using TiaGen.Core.Resources;
using static TiaGen.Core.Planning.PlanningHelpers;

namespace TiaGen.Core.Planning
{
    /// <summary>HMI library imports and their order.</summary>
    internal static class HmiLibraryImportValidator
    {
        private static readonly HashSet<string> AllowedHmiLibraryTargetKinds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "TagTable", "Tag", "Screen", "Template", "Popup", "Script"
        };

        public static List<HmiLibraryImportSpec> ValidateAndOrder(
            PlanOutcome outcome,
            List<HmiLibraryImportSpec> imports,
            HashSet<string> validAliases,
            string basePath)
        {
            var resolvedLibs = new List<HmiLibraryImportSpec>();
            for (int j = 0; j < (imports?.Count ?? 0); j++)
            {
                var imp = imports[j];
                string p = $"{basePath}.libraryImports[{j}]";

                if (string.IsNullOrWhiteSpace(imp.Library) || !validAliases.Contains(imp.Library))
                {
                    AddError(outcome, "PLAN_HMI_LIB_REF",
                        TextFormat.Format(CoreText.Hmi_LibraryUnknownAlias, imp.Library),
                        p + ".library");
                }

                if (string.IsNullOrWhiteSpace(imp.Path))
                {
                    AddError(outcome, "PLAN_HMI_LIB_PATH", CoreText.Hmi_LibraryPathRequired, p + ".path");
                }

                string sourceKind = string.IsNullOrWhiteSpace(imp.SourceKind) ? "MasterCopy" : imp.SourceKind;
                bool isMasterCopy = string.Equals(sourceKind, "MasterCopy", StringComparison.OrdinalIgnoreCase);
                bool isType = string.Equals(sourceKind, "Type", StringComparison.OrdinalIgnoreCase);
                if (!isMasterCopy && !isType)
                {
                    AddError(outcome, "PLAN_HMI_LIB_SOURCEKIND",
                        TextFormat.Format(CoreText.Hmi_LibrarySourceKind, sourceKind),
                        p + ".sourceKind");
                }

                string targetKind = string.IsNullOrWhiteSpace(imp.TargetKind) ? "Screen" : imp.TargetKind;
                if (!AllowedHmiLibraryTargetKinds.Contains(targetKind))
                {
                    AddError(outcome, "PLAN_HMI_LIB_TARGETKIND",
                        TextFormat.Format(CoreText.Hmi_LibraryTargetKind, targetKind),
                        p + ".targetKind");
                }
                else if (isType &&
                         !string.Equals(targetKind, "Screen", StringComparison.OrdinalIgnoreCase) &&
                         !string.Equals(targetKind, "Script", StringComparison.OrdinalIgnoreCase))
                {
                    AddError(outcome, "PLAN_HMI_LIB_TYPE_TARGET",
                        TextFormat.Format(CoreText.Hmi_LibraryTypeTarget, targetKind),
                        p + ".targetKind");
                }

                if (isType &&
                    !string.IsNullOrWhiteSpace(imp.Version) &&
                    !string.Equals(imp.Version, "latest", StringComparison.OrdinalIgnoreCase) &&
                    !Version.TryParse(imp.Version, out _))
                {
                    AddError(outcome, "PLAN_HMI_LIB_VER",
                        TextFormat.Format(CoreText.Hmi_LibraryVersion, imp.Version),
                        p + ".version");
                }

                string ifExists = string.IsNullOrWhiteSpace(imp.IfExists) ? "Replace" : imp.IfExists;
                if (!AllowedIfExistsPolicies.Contains(ifExists))
                {
                    AddError(outcome, "PLAN_HMI_LIB_IFEXISTS",
                        TextFormat.Format(CoreText.Lib_InvalidIfExists, ifExists),
                        p + ".ifExists");
                }

                resolvedLibs.Add(imp);
            }

            // [ALGORITHM AND MATH] Deterministic order: TagTable -> Tag -> Template -> Popup -> Screen -> Script
            return resolvedLibs.OrderBy(x => HmiTargetOrderRank(x.TargetKind)).ToList();
        }

        private static int HmiTargetOrderRank(string targetKind)
        {
            if (string.Equals(targetKind, "TagTable", StringComparison.OrdinalIgnoreCase)) return 0;
            if (string.Equals(targetKind, "Tag", StringComparison.OrdinalIgnoreCase)) return 1;
            if (string.Equals(targetKind, "Template", StringComparison.OrdinalIgnoreCase)) return 2;
            if (string.Equals(targetKind, "Popup", StringComparison.OrdinalIgnoreCase)) return 3;
            if (string.Equals(targetKind, "Screen", StringComparison.OrdinalIgnoreCase)) return 4;
            return 5;
        }
    }
}
