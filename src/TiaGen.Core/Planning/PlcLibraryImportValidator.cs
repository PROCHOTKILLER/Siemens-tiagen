using System;
using System.Collections.Generic;
using System.Linq;
using TiaGen.Core.Manifest;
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
                        $"Library import references unknown library alias '{imp.Library}'.",
                        jsonPath + ".library");
                }

                if (string.IsNullOrWhiteSpace(imp.Path))
                {
                    AddError(outcome, "PLAN_PLC_LIB_PATH",
                        "Library import path is required.",
                        jsonPath + ".path");
                }

                string sourceKind = string.IsNullOrWhiteSpace(imp.SourceKind) ? "MasterCopy" : imp.SourceKind;
                bool isMasterCopy = string.Equals(sourceKind, "MasterCopy", StringComparison.OrdinalIgnoreCase);
                bool isType = string.Equals(sourceKind, "Type", StringComparison.OrdinalIgnoreCase);
                if (!isMasterCopy && !isType)
                {
                    AddError(outcome, "PLAN_PLC_LIB_SOURCEKIND",
                        $"Invalid sourceKind '{sourceKind}'. Allowed: MasterCopy, Type.",
                        jsonPath + ".sourceKind");
                }

                string targetKind = string.IsNullOrWhiteSpace(imp.TargetKind) ? "Block" : imp.TargetKind;
                if (!AllowedLibraryTargetKinds.Contains(targetKind))
                {
                    AddError(outcome, "PLAN_PLC_LIB_TARGETKIND",
                        $"Invalid targetKind '{targetKind}'. Allowed: Udt, TagTable, BlockGroup, Block.",
                        jsonPath + ".targetKind");
                }
                else if (isType &&
                         !string.Equals(targetKind, "Udt", StringComparison.OrdinalIgnoreCase) &&
                         !string.Equals(targetKind, "Block", StringComparison.OrdinalIgnoreCase))
                {
                    AddError(outcome, "PLAN_PLC_LIB_TYPE_TARGET",
                        $"Library 'Type' imports support only targetKind 'Udt' or 'Block' (got '{targetKind}').",
                        jsonPath + ".targetKind");
                }

                if (isType &&
                    !string.IsNullOrWhiteSpace(imp.Version) &&
                    !string.Equals(imp.Version, "latest", StringComparison.OrdinalIgnoreCase) &&
                    !Version.TryParse(imp.Version, out _))
                {
                    AddError(outcome, "PLAN_PLC_LIB_VER",
                        $"Invalid library type version '{imp.Version}'. Use 'latest' or a dotted version like '1.0.0'.",
                        jsonPath + ".version");
                }

                string ifExists = string.IsNullOrWhiteSpace(imp.IfExists) ? "Replace" : imp.IfExists;
                if (!AllowedIfExistsPolicies.Contains(ifExists))
                {
                    AddError(outcome, "PLAN_PLC_LIB_IFEXISTS",
                        $"Invalid ifExists policy '{ifExists}'. Allowed: Replace, Skip, Fail.",
                        jsonPath + ".ifExists");
                }

                valid.Add(imp);
            }

            // Deterministic dependency order: Udt -> TagTable -> BlockGroup -> Block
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
