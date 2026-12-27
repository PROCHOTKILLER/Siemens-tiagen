using System;
using System.Collections.Generic;
using TiaGen.Core.Localization;
using TiaGen.Core.Manifest;
using TiaGen.Core.Resources;
using static TiaGen.Core.Planning.PlanningHelpers;

namespace TiaGen.Core.Planning
{
    /// <summary>Plans every PLC configuration ($.plc and $.plcs).</summary>
    internal static class PlcValidator
    {
        public static List<ResolvedPlcPlan> Validate(
            PlanOutcome outcome,
            ProjectManifest manifest,
            HashSet<string> deviceNames,
            HashSet<string> libraryAliases,
            bool hasAmlImport,
            string manifestDirectory)
        {
            var plcSpecsWithPaths = CollectPlcSpecs(manifest);
            var resolvedPlcs = new List<ResolvedPlcPlan>();
            var seenPlcTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var entry in plcSpecsWithPaths)
            {
                PlcOptions plcSpec = entry.spec;
                string basePath = entry.jsonPath;

                if (string.IsNullOrWhiteSpace(plcSpec.TargetDevice))
                {
                    if (HasAnyPlcPayload(plcSpec) || (manifest.Plcs != null && manifest.Plcs.Count > 0))
                    {
                        AddError(outcome, "PLAN_PLC_TARGET_REQUIRED",
                            CoreText.Plc_TargetDeviceRequired,
                            basePath + ".targetDevice");
                    }
                    continue;
                }

                if (!seenPlcTargets.Add(plcSpec.TargetDevice))
                {
                    AddError(outcome, "PLAN_PLC_DUP_TARGET",
                        TextFormat.Format(CoreText.Plc_DuplicateTargetDevice, plcSpec.TargetDevice),
                        basePath + ".targetDevice");
                }

                if (!hasAmlImport && deviceNames.Count > 0 && !deviceNames.Contains(plcSpec.TargetDevice))
                {
                    AddError(outcome, "PLAN_PLC_TARGET",
                        TextFormat.Format(CoreText.Plc_TargetDeviceNotFound, plcSpec.TargetDevice),
                        basePath + ".targetDevice");
                }

                var resolvedLibImports = PlcLibraryImportValidator.ValidateAndOrder(outcome, plcSpec.LibraryImports, libraryAliases, basePath);
                var resolvedTechObjects = TechnologyObjectValidator.Validate(outcome, plcSpec.TechnologyObjects, libraryAliases, manifestDirectory, basePath);
                var resolvedSources = PlcSourceValidator.ValidateAndOrder(outcome, plcSpec.Sources, manifestDirectory, basePath);

                var resolvedTagImports = PlcTagTableImportValidator.Validate(outcome, plcSpec.TagTableImports, manifestDirectory, basePath);
                ValidateTagNames(outcome, plcSpec, basePath);

                resolvedPlcs.Add(new ResolvedPlcPlan
                {
                    TargetDevice = plcSpec.TargetDevice,
                    Options = plcSpec,
                    ResolvedLibraryImports = resolvedLibImports,
                    ResolvedTagTableImports = resolvedTagImports,
                    ResolvedSources = resolvedSources,
                    ResolvedTechnologyObjects = resolvedTechObjects
                });
            }

            return resolvedPlcs;
        }

        // [INTENT AND RATIONALE] Validate Tag names per PLC (each CPU has its own PLC tag namespace)
        private static void ValidateTagNames(PlanOutcome outcome, PlcOptions plcSpec, string basePath)
        {
            var seenTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var table in plcSpec.TagTables ?? new List<TagTableSpec>())
            {
                foreach (var tag in table.Tags ?? new List<TagSpec>())
                {
                    if (string.IsNullOrWhiteSpace(tag.Name) || tag.Name.Trim() != tag.Name)
                    {
                        AddError(outcome, "PLAN_TAG_NAME", TextFormat.Format(CoreText.Plc_InvalidTagName, tag.Name), $"{basePath}.tagTables[{table.Name}]");
                    }
                    else if (!seenTags.Add(tag.Name))
                    {
                        AddError(outcome, "PLAN_TAG_DUP", TextFormat.Format(CoreText.Plc_DuplicateTagName, tag.Name), $"{basePath}.tagTables[{table.Name}]");
                    }
                }
            }
        }

        private static List<(PlcOptions spec, string jsonPath)> CollectPlcSpecs(ProjectManifest manifest)
        {
            var list = new List<(PlcOptions, string)>();
            if (manifest.Plc != null && (!string.IsNullOrWhiteSpace(manifest.Plc.TargetDevice) || HasAnyPlcPayload(manifest.Plc)))
            {
                list.Add((manifest.Plc, "$.plc"));
            }

            if (manifest.Plcs != null)
            {
                for (int i = 0; i < manifest.Plcs.Count; i++)
                {
                    if (manifest.Plcs[i] != null)
                        list.Add((manifest.Plcs[i], $"$.plcs[{i}]"));
                }
            }

            return list;
        }

        private static bool HasAnyPlcPayload(PlcOptions plc)
        {
            if (plc == null) return false;
            return (plc.LibraryImports != null && plc.LibraryImports.Count > 0) ||
                   (plc.TagTableImports != null && plc.TagTableImports.Count > 0) ||
                   (plc.TagTables != null && plc.TagTables.Count > 0) ||
                   (plc.Sources != null && plc.Sources.Count > 0) ||
                   (plc.InstanceDbs != null && plc.InstanceDbs.Count > 0) ||
                   (plc.TechnologyObjects != null && plc.TechnologyObjects.Count > 0) ||
                   (plc.StartValueOverrides != null && plc.StartValueOverrides.Count > 0);
        }
    }
}
