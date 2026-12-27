using System;
using System.Collections.Generic;
using System.Linq;
using TiaGen.Core.Localization;
using TiaGen.Core.Manifest;
using TiaGen.Core.Resources;
using static TiaGen.Core.Planning.PlanningHelpers;

namespace TiaGen.Core.Planning
{
    /// <summary>PLC library imports and their dependency order.</summary>
    internal static class PlcLibraryImportValidator
    {
        private static readonly HashSet<string> AllowedLibraryTargetKinds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Udt", "TagTable", "BlockGroup", "Block"
        };

        public static List<LibraryImportSpec> ValidateAndOrder(
            PlanOutcome outcome,
            List<LibraryImportSpec> imports,
            HashSet<string> validAliases,
            string basePath)
        {
            var valid = new List<LibraryImportSpec>();
            if (imports == null) return valid;

            for (int i = 0; i < imports.Count; i++)
            {
                var imp = imports[i];
                string jsonPath = $"{basePath}.libraryImports[{i}]";

                if (string.IsNullOrWhiteSpace(imp.Library) || !validAliases.Contains(imp.Library))
                {
                    AddError(outcome, "PLAN_PLC_LIB_REF",
                        TextFormat.Format(CoreText.Plc_LibraryUnknownAlias, imp.Library),
                        jsonPath + ".library");
                }

                if (string.IsNullOrWhiteSpace(imp.Path))
                {
                    AddError(outcome, "PLAN_PLC_LIB_PATH",
                        CoreText.Plc_LibraryPathRequired,
                        jsonPath + ".path");
                }

                string sourceKind = string.IsNullOrWhiteSpace(imp.SourceKind) ? "MasterCopy" : imp.SourceKind;
                bool isMasterCopy = string.Equals(sourceKind, "MasterCopy", StringComparison.OrdinalIgnoreCase);
                bool isType = string.Equals(sourceKind, "Type", StringComparison.OrdinalIgnoreCase);
                if (!isMasterCopy && !isType)
                {
                    AddError(outcome, "PLAN_PLC_LIB_SOURCEKIND",
                        TextFormat.Format(CoreText.Plc_LibrarySourceKind, sourceKind),
                        jsonPath + ".sourceKind");
                }

                string targetKind = string.IsNullOrWhiteSpace(imp.TargetKind) ? "Block" : imp.TargetKind;
                if (!AllowedLibraryTargetKinds.Contains(targetKind))
                {
                    AddError(outcome, "PLAN_PLC_LIB_TARGETKIND",
                        TextFormat.Format(CoreText.Plc_LibraryTargetKind, targetKind),
                        jsonPath + ".targetKind");
                }
                else if (isType &&
                         !string.Equals(targetKind, "Udt", StringComparison.OrdinalIgnoreCase) &&
                         !string.Equals(targetKind, "Block", StringComparison.OrdinalIgnoreCase))
                {
                    AddError(outcome, "PLAN_PLC_LIB_TYPE_TARGET",
                        TextFormat.Format(CoreText.Plc_LibraryTypeTarget, targetKind),
                        jsonPath + ".targetKind");
                }

                if (isType &&
                    !string.IsNullOrWhiteSpace(imp.Version) &&
                    !string.Equals(imp.Version, "latest", StringComparison.OrdinalIgnoreCase) &&
                    !Version.TryParse(imp.Version, out _))
                {
                    AddError(outcome, "PLAN_PLC_LIB_VER",
                        TextFormat.Format(CoreText.Plc_LibraryVersion, imp.Version),
                        jsonPath + ".version");
                }

                string ifExists = string.IsNullOrWhiteSpace(imp.IfExists) ? "Replace" : imp.IfExists;
                if (!AllowedIfExistsPolicies.Contains(ifExists))
                {
                    AddError(outcome, "PLAN_PLC_LIB_IFEXISTS",
                        TextFormat.Format(CoreText.Lib_InvalidIfExists, ifExists),
                        jsonPath + ".ifExists");
                }

                valid.Add(imp);
            }

            // [ALGORITHM AND MATH] Deterministic dependency order: Udt -> TagTable -> BlockGroup -> Block
            return valid.OrderBy(i => LibraryTargetOrderRank(i.TargetKind)).ToList();
        }

        private static int LibraryTargetOrderRank(string targetKind)
        {
            if (string.Equals(targetKind, "Udt", StringComparison.OrdinalIgnoreCase)) return 0;
            if (string.Equals(targetKind, "TagTable", StringComparison.OrdinalIgnoreCase)) return 1;
            if (string.Equals(targetKind, "BlockGroup", StringComparison.OrdinalIgnoreCase)) return 2;
            return 3;
        }
    }
}
