using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using TiaGen.Core.Localization;
using TiaGen.Core.Manifest;
using TiaGen.Core.Resources;
using static TiaGen.Core.Planning.PlanningHelpers;

namespace TiaGen.Core.Planning
{
    internal static class PlcTagTableImportValidator
    {
        private const string TagTableElement = "SW.Tags.PlcTagTable";

        public static List<ResolvedTagTableImport> Validate(
            PlanOutcome outcome, List<TagTableImportSpec> imports, string manifestDirectory, string basePath)
        {
            var resolved = new List<ResolvedTagTableImport>();
            if (imports == null) return resolved;

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var path = basePath + ".tagTableImports";
            foreach (var import in imports)
            {
                if (string.IsNullOrWhiteSpace(import?.File))
                {
                    AddError(outcome, "PLAN_TAGIMPORT_FILE", CoreText.Plc_TagImportFileRequired, path);
                    continue;
                }

                var file = ResolveAbsolute(import.File, manifestDirectory);
                if (!string.Equals(Path.GetExtension(file), ".xml", StringComparison.OrdinalIgnoreCase))
                {
                    AddError(outcome, "PLAN_TAGIMPORT_EXT", TextFormat.Format(CoreText.Plc_TagImportNotXml, import.File), path);
                }
                else if (!File.Exists(file))
                {
                    AddError(outcome, "PLAN_TAGIMPORT_MISSING", TextFormat.Format(CoreText.Plc_TagImportNotFound, import.File), path);
                }
                else if (!seen.Add(file))
                {
                    AddError(outcome, "PLAN_TAGIMPORT_DUPLICATE", TextFormat.Format(CoreText.Plc_TagImportDuplicate, import.File), path);
                }
                else if (!ContainsTagTable(file, out var readError))
                {
                    AddError(outcome, "PLAN_TAGIMPORT_CONTENT",
                        readError == null
                            ? TextFormat.Format(CoreText.Plc_TagImportNoElement, import.File, TagTableElement)
                            : TextFormat.Format(CoreText.Plc_TagImportUnreadable, import.File, readError),
                        path);
                }
                else
                {
                    resolved.Add(new ResolvedTagTableImport { AbsolutePath = file, TargetGroup = import.TargetGroup });
                }
            }
            return resolved;
        }

        private static bool ContainsTagTable(string file, out string error)
        {
            error = null;
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            try
            {
                using (var stream = File.OpenRead(file))
                using (var reader = XmlReader.Create(stream, settings))
                {
                    while (reader.Read())
                    {
                        if (reader.NodeType == XmlNodeType.Element && reader.Name == TagTableElement) return true;
                    }
                }
            }
            catch (Exception ex) when (ex is XmlException || ex is IOException || ex is UnauthorizedAccessException)
            {
                error = ex.Message;
            }
            return false;
        }
    }
}
