using System;
using System.Collections.Generic;
using TiaGen.Core.Hmi;
using TiaGen.Core.IO;
using TiaGen.Core.Manifest;
using TiaGen.Core.Planning;

namespace TiaGen.Openness.Executors
{
    /// <summary>Creates declarative WinCC Comfort/Advanced content by importing generated SimaticML.</summary>
    internal static class ComfortHmiApplier
    {
        public static void Apply(object hmi, HmiOptions options, ExecutionPlan rootPlan)
        {
            RequireConnections(hmi, options.Connections);

            List<string> languages = rootPlan?.Manifest?.Project?.Languages?.Active;
            int version = rootPlan?.TiaMajorVersion ?? 17;

            // Screens refer to tags, text lists, templates and popups, so they are imported last.
            Import(hmi, "TagTable", options.TagTables, t => t.Name, t => t.TargetFolder, t => HmiXmlGenerator.GenerateTagTableXml(t, version, languages));
            Import(hmi, "TextList", options.TextLists, t => t.Name, t => null, t => HmiXmlGenerator.GenerateTextListXml(t, version, languages));
            Import(hmi, "Template", options.Templates, s => s.Name, s => s.TargetFolder, s => HmiXmlGenerator.GenerateTemplateXml(s, version, languages));
            Import(hmi, "Popup", options.Popups, s => s.Name, s => s.TargetFolder, s => HmiXmlGenerator.GeneratePopupXml(s, version, languages));
            Import(hmi, "Screen", options.Screens, s => s.Name, s => s.TargetFolder, s => HmiXmlGenerator.GenerateScreenXml(s, version, languages));
        }

        private static void Import<T>(
            object hmi, string kind, List<T> specs, Func<T, string> name, Func<T, string> folder, Func<T, string> generateXml)
        {
            if (specs == null || specs.Count == 0) return;

            using (var temp = new TempDirectory("hmi-" + kind.ToLowerInvariant()))
            {
                foreach (T spec in specs)
                {
                    object collection = HmiCollections.Require(hmi, kind, folder(spec), isUnified: false);
                    HmiReflection.ImportXml(collection, temp.WriteXml(name(spec) ?? kind, generateXml(spec)));
                }
            }
        }

        // Openness V17 cannot create a connection on an HmiTarget; it has to come from an XML import or a device template.
        private static void RequireConnections(object hmi, List<HmiConnectionSpec> connections)
        {
            foreach (HmiConnectionSpec spec in connections ?? new List<HmiConnectionSpec>())
            {
                if (HmiReflection.Find(HmiReflection.GetProperty(hmi, "Connections"), spec.Name) != null) continue;

                throw new NotSupportedException(
                    $"WinCC Comfort/Advanced HmiTarget does not support programmatic creation of HMI connection '{spec.Name}' without XML. " +
                    "Export a connection XML from TIA Portal and reference it in hmis[].xmlImports (kind: 'Connection'), or use WinCC Unified.");
            }
        }
    }
}
