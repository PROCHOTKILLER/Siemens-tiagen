using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TiaGen.Core.Lad;
using TiaGen.Core.Localization;
using TiaGen.Core.Manifest;
using TiaGen.Core.Resources;
using static TiaGen.Core.Planning.PlanningHelpers;

namespace TiaGen.Core.Planning
{
    /// <summary>PLC source files, including LAD JSON validation and generation order.</summary>
    internal static class PlcSourceValidator
    {
        private static readonly HashSet<string> AllowedSourceExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".scl", ".udt", ".db", ".awl", ".xml", ".json"
        };

        public static List<ResolvedSourceItem> ValidateAndOrder(
            PlanOutcome outcome,
            List<ExternalSourceSpec> sources,
            string manifestDirectory,
            string basePath)
        {
            var resolvedSources = new List<ResolvedSourceItem>();
            foreach (var src in sources ?? new List<ExternalSourceSpec>())
            {
                string absFile = ResolveAbsolute(src.File, manifestDirectory);
                string ext = Path.GetExtension(absFile);
                bool isLadJson = absFile.EndsWith(".lad.json", StringComparison.OrdinalIgnoreCase);
                bool isXml = string.Equals(ext, ".xml", StringComparison.OrdinalIgnoreCase);

                if (!AllowedSourceExts.Contains(ext) || (string.Equals(ext, ".json", StringComparison.OrdinalIgnoreCase) && !isLadJson))
                {
                    AddError(outcome, "PLAN_SRC_EXT",
                        TextFormat.Format(CoreText.Plc_UnsupportedSourceFile, src.File),
                        basePath + ".sources");
                    continue;
                }
                if (!File.Exists(absFile))
                {
                    AddError(outcome, "PLAN_SRC_MISSING",
                        TextFormat.Format(CoreText.Apply_SourceNotFound, absFile),
                        basePath + ".sources");
                    continue;
                }

                string effectiveKind = src.Kind;
                if (string.IsNullOrWhiteSpace(effectiveKind))
                {
                    effectiveKind = isLadJson ? "Lad" : (isXml ? "Xml" : ext.TrimStart('.'));
                }

                if (SourceKinds.IsDataBlockImport(effectiveKind) && !isXml)
                {
                    AddError(outcome, "PLAN_SRC_EXT",
                        TextFormat.Format(CoreText.Apply_XmlDbNotXml, src.File),
                        basePath + ".sources");
                    continue;
                }

                if (isLadJson)
                {
                    try
                    {
                        var ladSpec = LadValidator.LoadFromFile(absFile);
                        var ladIssues = LadValidator.Validate(ladSpec, $"{basePath}.sources[{Path.GetFileName(absFile)}]");
                        outcome.Diagnostics.AddRange(ladIssues);

                        if (string.IsNullOrWhiteSpace(src.Kind) &&
                            string.Equals(ladSpec.BlockType, "OB", StringComparison.OrdinalIgnoreCase))
                        {
                            effectiveKind = "LadOb";
                        }
                    }
                    catch (Exception ex)
                    {
                        AddError(outcome, "PLAN_LAD_PARSE",
                            TextFormat.Format(CoreText.Plc_LadParseFailed, src.File, ex.Message),
                            basePath + ".sources");
                        continue;
                    }
                }

                resolvedSources.Add(new ResolvedSourceItem
                {
                    Kind = effectiveKind,
                    SourceName = Path.GetFileName(absFile),
                    AbsolutePath = absFile,
                    TargetGroup = src.TargetGroup,
                    KeepOnError = src.KeepOnError,
                    AfterTechnologyObjects = src.AfterTechnologyObjects
                });
            }

            // [INTENT AND RATIONALE] Ensure UDTs are generated before DBs, SCL/AWL/LAD blocks and finally OBs
            return resolvedSources
                .OrderBy(s => SourceKinds.OrderRank(s.Kind))
                .ToList();
        }
    }
}
