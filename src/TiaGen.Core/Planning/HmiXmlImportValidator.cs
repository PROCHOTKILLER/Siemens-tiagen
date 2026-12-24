using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TiaGen.Core.Manifest;
using static TiaGen.Core.Planning.PlanningHelpers;

namespace TiaGen.Core.Planning
{
    /// <summary>HMI XML import files and their order.</summary>
    internal static class HmiXmlImportValidator
    {
        private static readonly HashSet<string> AllowedHmiXmlKinds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Cycle", "Connection", "TextList", "Graphic", "GraphicList", "TagTable", "Tag", "Template", "Popup", "Slidein", "Screen", "Script"
        };

        public static List<ResolvedHmiXmlImport> ValidateAndOrder(
            PlanOutcome outcome,
            List<HmiXmlImportSpec> imports,
            string manifestDirectory,
            string basePath)
        {
            var resolvedXmls = new List<ResolvedHmiXmlImport>();
            for (int j = 0; j < (imports?.Count ?? 0); j++)
            {
                var x = imports[j];
                string p = $"{basePath}.xmlImports[{j}]";

                if (string.IsNullOrWhiteSpace(x.Kind) || !AllowedHmiXmlKinds.Contains(x.Kind))
                {
                    AddError(outcome, "PLAN_HMI_XML_KIND",
                        $"Invalid HMI xmlImport kind '{x.Kind}'. Allowed: Cycle, Connection, TextList, Graphic, TagTable, Tag, Template, Popup, Screen, Script.",
                        p + ".kind");
                }

                if (string.IsNullOrWhiteSpace(x.File))
                {
                    AddError(outcome, "PLAN_HMI_XML_FILE", "HMI xmlImport file is required.", p + ".file");
                    continue;
                }

                string abs = ResolveAbsolute(x.File, manifestDirectory);
                if (!string.Equals(Path.GetExtension(abs), ".xml", StringComparison.OrdinalIgnoreCase))
                {
                    AddError(outcome, "PLAN_HMI_XML_EXT",
                        $"HMI xmlImport file '{x.File}' must have '.xml' extension.",
                        p + ".file");
                    continue;
                }

                if (!File.Exists(abs))
                {
                    AddError(outcome, "PLAN_HMI_XML_MISSING",
                        $"HMI XML file not found: {abs}",
                        p + ".file");
                    continue;
                }

                resolvedXmls.Add(new ResolvedHmiXmlImport
                {
                    Kind = x.Kind,
                    SourceName = Path.GetFileName(abs),
                    AbsolutePath = abs,
                    TargetFolder = x.TargetFolder
                });
            }

            return resolvedXmls.OrderBy(x => HmiXmlOrderRank(x.Kind)).ToList();
        }

        private static int HmiXmlOrderRank(string kind)
        {
            if (string.Equals(kind, "Cycle", StringComparison.OrdinalIgnoreCase)) return 0;
            if (string.Equals(kind, "Connection", StringComparison.OrdinalIgnoreCase)) return 1;
            if (string.Equals(kind, "TextList", StringComparison.OrdinalIgnoreCase)) return 2;
            if (string.Equals(kind, "Graphic", StringComparison.OrdinalIgnoreCase) || string.Equals(kind, "GraphicList", StringComparison.OrdinalIgnoreCase)) return 3;
            if (string.Equals(kind, "TagTable", StringComparison.OrdinalIgnoreCase)) return 4;
            if (string.Equals(kind, "Tag", StringComparison.OrdinalIgnoreCase)) return 5;
            if (string.Equals(kind, "Template", StringComparison.OrdinalIgnoreCase)) return 6;
            if (string.Equals(kind, "Popup", StringComparison.OrdinalIgnoreCase) || string.Equals(kind, "Slidein", StringComparison.OrdinalIgnoreCase)) return 7;
            if (string.Equals(kind, "Screen", StringComparison.OrdinalIgnoreCase)) return 8;
            return 9;
        }
    }
}
