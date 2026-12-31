using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using TiaGen.Core.Json;
using TiaGen.Core.Localization;
using TiaGen.Core.Manifest;
using TiaGen.Core.Planning;
using TiaGen.Core.Resources;

namespace TiaGen.Core.Apply
{
    /// <summary>Turns 'tiagen apply' arguments and the optional patch file into a validated plan, without TIA Portal.</summary>
    public static class ApplyPatchPlanner
    {
        public static bool IsSafetyProgrammingLanguage(string programmingLanguage)
        {
            if (string.IsNullOrWhiteSpace(programmingLanguage)) return false;
            string lang = programmingLanguage.Trim();
            return lang.StartsWith("F_", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(lang, "Failsafe", StringComparison.OrdinalIgnoreCase);
        }

        public static ApplyPlanOutcome BuildPlan(ApplyRequest request)
        {
            var outcome = new ApplyPlanOutcome();
            if (request == null)
            {
                outcome.AddError("APPLY_001", CoreText.Apply_RequestNull, "$");
                return outcome;
            }

            if (string.IsNullOrWhiteSpace(request.ProjectPath))
            {
                outcome.AddError("APPLY_PROJECT", CoreText.Apply_ProjectPathRequired, "$.projectPath");
                return outcome;
            }

            string absProject = Path.GetFullPath(request.ProjectPath);
            if (!File.Exists(absProject))
                outcome.AddError("APPLY_PROJECT_MISSING", TextFormat.Format(CoreText.Apply_ProjectNotFound, absProject), "$.projectPath");

            if (!TryLoadPatch(request, outcome, out ApplyPatchDocument doc, out string baseDir))
                return outcome;

            string targetDevice = !string.IsNullOrWhiteSpace(request.DeviceName)
                ? request.DeviceName.Trim()
                : doc.TargetDevice?.Trim();

            ApplyPlcPatch plc = doc.Plc ?? new ApplyPlcPatch();
            var options = new PlcOptions
            {
                TargetDevice = targetDevice,
                CleanupExternalSources = plc.CleanupExternalSources,
                Sources = MergeSources(request, plc),
                TagTables = MergeTagTables(request, plc, outcome),
                StartValueOverrides = MergeStartValues(request, plc, outcome),
                InstanceDbs = OrEmpty(plc.InstanceDbs),
                TechnologyObjects = OrEmpty(plc.TechnologyObjects)
            };
            List<string> deleteBlocks = DistinctNames(OrEmpty(plc.DeleteBlocks).Concat(OrEmpty(request.DeleteBlocks)));
            List<string> deleteScreens = DistinctNames(doc.Hmi?.DeleteScreens);
            List<string> deletePopups = DistinctNames(doc.Hmi?.DeletePopups);

            var affectedBlocks = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            var affectedTypes = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            affectedBlocks.UnionWith(deleteBlocks);
            affectedBlocks.UnionWith(options.InstanceDbs.Select(d => d.Name).Where(n => !string.IsNullOrWhiteSpace(n)));
            affectedBlocks.UnionWith(options.StartValueOverrides.Select(v => v.DbName).Where(n => !string.IsNullOrWhiteSpace(n)));

            List<ResolvedSourceItem> sources =
                ApplySourceResolver.ResolveSources(options.Sources, baseDir, outcome, affectedBlocks, affectedTypes);
            List<ResolvedTechnologyObjectSpec> technologyObjects =
                ApplySourceResolver.ResolveTechnologyObjects(options.TechnologyObjects, baseDir, outcome, affectedBlocks);
            ResolvedHmiPlan hmi = ResolveHmi(doc.Hmi, deleteScreens.Count + deletePopups.Count > 0, targetDevice, baseDir, outcome);

            bool hasPlc = sources.Count > 0 ||
                          options.TagTables.Count > 0 ||
                          options.InstanceDbs.Count > 0 ||
                          technologyObjects.Count > 0 ||
                          options.StartValueOverrides.Count > 0 ||
                          deleteBlocks.Count > 0;

            if (!hasPlc && hmi == null && !outcome.HasErrors)
            {
                outcome.AddError("APPLY_EMPTY",
                    CoreText.Apply_NoChanges,
                    "$");
            }

            outcome.Plan = new ResolvedApplyPlan
            {
                ProjectPathAbsolute = absProject,
                TargetDevice = targetDevice,
                HasPlcChanges = hasPlc,
                HasHmiChanges = hmi != null,
                PlcPlan = hasPlc
                    ? new ResolvedPlcPlan
                    {
                        TargetDevice = targetDevice,
                        Options = options,
                        ResolvedSources = sources,
                        ResolvedTechnologyObjects = technologyObjects
                    }
                    : null,
                HmiPlan = hmi,
                DeleteBlocks = deleteBlocks,
                DeleteScreens = deleteScreens,
                DeletePopups = deletePopups,
                AffectedBlockNames = affectedBlocks.ToList(),
                AffectedTypeNames = affectedTypes.ToList()
            };

            return outcome;
        }

        public static int InferTiaMajorVersionFromPath(string path, int fallback = 17)
        {
            if (string.IsNullOrWhiteSpace(path)) return fallback;
            string ext = Path.GetExtension(path);
            if (string.IsNullOrWhiteSpace(ext)) return fallback;
            var m = Regex.Match(ext, @"^\.(?:ap|zap|al|zal)(1[7-9]|2[0-9])$", RegexOptions.IgnoreCase);
            return m.Success && int.TryParse(m.Groups[1].Value, out int ver) ? ver : fallback;
        }

        private static bool TryLoadPatch(ApplyRequest request, ApplyPlanOutcome outcome, out ApplyPatchDocument doc, out string baseDir)
        {
            doc = new ApplyPatchDocument();
            baseDir = Environment.CurrentDirectory;
            if (string.IsNullOrWhiteSpace(request.PatchFile)) return true;

            string absPatch = Path.GetFullPath(request.PatchFile);
            if (!File.Exists(absPatch))
            {
                outcome.AddError("APPLY_PATCH_MISSING", TextFormat.Format(CoreText.Apply_PatchNotFound, absPatch), "$.patchFile");
                return false;
            }

            baseDir = Path.GetDirectoryName(absPatch) ?? baseDir;
            try
            {
                doc = StrictJson.Deserialize<ApplyPatchDocument>(File.ReadAllText(absPatch), Path.GetFileName(absPatch));
                return true;
            }
            catch (InvalidDataException ex)
            {
                outcome.AddError("APPLY_PATCH_PARSE", TextFormat.Format(CoreText.Apply_PatchParseFailed, absPatch, ex.Message), "$.patchFile");
                return false;
            }
        }

        private static List<ExternalSourceSpec> MergeSources(ApplyRequest request, ApplyPlcPatch plc)
        {
            var sources = new List<ExternalSourceSpec>(OrEmpty(plc.Sources));
            foreach (string file in OrEmpty(request.SourceFiles).Where(f => !string.IsNullOrWhiteSpace(f)))
                sources.Add(new ExternalSourceSpec { File = Path.GetFullPath(file), TargetGroup = request.TargetGroup });
            return sources;
        }

        private static List<TagTableSpec> MergeTagTables(ApplyRequest request, ApplyPlcPatch plc, ApplyPlanOutcome outcome)
        {
            var tables = new List<TagTableSpec>(OrEmpty(plc.TagTables));
            foreach (string raw in OrEmpty(request.CliTags))
            {
                if (!CliPatchArguments.TryParseTag(raw, out string tableName, out TagSpec tag, out string error))
                {
                    outcome.AddError("APPLY_CLI_TAG", error, "--tag");
                    continue;
                }

                TagTableSpec table = tables.FirstOrDefault(t => string.Equals(t.Name, tableName, StringComparison.OrdinalIgnoreCase));
                if (table == null)
                {
                    table = new TagTableSpec { Name = tableName };
                    tables.Add(table);
                }
                table.Tags.Add(tag);
            }
            return tables;
        }

        private static List<StartValueOverrideSpec> MergeStartValues(ApplyRequest request, ApplyPlcPatch plc, ApplyPlanOutcome outcome)
        {
            var values = new List<StartValueOverrideSpec>(OrEmpty(plc.StartValueOverrides));
            foreach (string raw in OrEmpty(request.CliStartValues))
            {
                if (CliPatchArguments.TryParseStartValue(raw, out StartValueOverrideSpec value, out string error))
                    values.Add(value);
                else
                    outcome.AddError("APPLY_CLI_STARTVAL", error, "--set-start-value");
            }
            return values;
        }

        private static ResolvedHmiPlan ResolveHmi(
            HmiOptions hmi, bool hasDeletions, string targetDevice, string baseDir, ApplyPlanOutcome outcome)
        {
            if (hmi == null) return null;

            if (OrEmpty(hmi.LibraryImports).Count > 0)
            {
                outcome.AddError("APPLY_HMI_LIBRARY",
                    CoreText.Apply_HmiLibraryImportsNotAllowed,
                    "$.hmi.libraryImports");
            }

            var imports = new List<ResolvedHmiXmlImport>();
            foreach (HmiXmlImportSpec import in OrEmpty(hmi.XmlImports))
            {
                string file = string.IsNullOrWhiteSpace(import.File) ? null : ApplySourceResolver.Resolve(baseDir, import.File);
                if (file == null || !File.Exists(file))
                {
                    outcome.AddError("APPLY_HMI_XML_MISSING", TextFormat.Format(CoreText.Apply_HmiXmlNotFound, file ?? CoreText.Apply_EmptyPath), "$.hmi.xmlImports");
                    continue;
                }
                imports.Add(new ResolvedHmiXmlImport
                {
                    Kind = import.Kind,
                    SourceName = Path.GetFileName(file),
                    AbsolutePath = file,
                    TargetFolder = import.TargetFolder
                });
            }

            bool hasChanges = hasDeletions ||
                              imports.Count > 0 ||
                              OrEmpty(hmi.TagTables).Count > 0 ||
                              OrEmpty(hmi.TextLists).Count > 0 ||
                              OrEmpty(hmi.Templates).Count > 0 ||
                              OrEmpty(hmi.Popups).Count > 0 ||
                              OrEmpty(hmi.Screens).Count > 0 ||
                              OrEmpty(hmi.Connections).Count > 0;
            if (!hasChanges) return null;

            return new ResolvedHmiPlan
            {
                TargetDevice = !string.IsNullOrWhiteSpace(hmi.TargetDevice) ? hmi.TargetDevice : targetDevice,
                Options = hmi,
                ResolvedXmlImports = imports
            };
        }

        private static List<string> DistinctNames(IEnumerable<string> names) => (names ?? Enumerable.Empty<string>())
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Select(n => n.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        private static List<T> OrEmpty<T>(List<T> list) => list ?? new List<T>();
    }
}
