using System;
using System.Collections;
using System.Collections.Generic;
using TiaGen.Core.Manifest;
using TiaGen.Core.Planning;
using TiaGen.Core.Reporting;

namespace TiaGen.Openness.Executors
{
    /// <summary>Creates WinCC Unified connections and tags; the other declarative sections are not supported there.</summary>
    internal static class UnifiedHmiApplier
    {
        public static void Apply(object hmi, ResolvedHmiPlan plan, List<DiagnosticIssue> warnings)
        {
            HmiOptions options = plan.Options;
            ApplyConnections(hmi, options.Connections, warnings);
            ApplyTagTables(hmi, options.TagTables, warnings);

            WarnSkipped(plan, "textLists", options.TextLists, warnings);
            WarnSkipped(plan, "templates", options.Templates, warnings);
            WarnSkipped(plan, "popups", options.Popups, warnings);
            WarnSkipped(plan, "screens", options.Screens, warnings);
        }

        private static void WarnSkipped(ResolvedHmiPlan plan, string section, ICollection items, List<DiagnosticIssue> warnings)
        {
            if (items == null || items.Count == 0) return;
            warnings.AddWarning("HMI_UNIFIED_SECTION_SKIPPED",
                $"HMI '{plan.TargetDevice}' is a WinCC Unified device: '{section}' ({items.Count}) was not created. TiaGen generates it only for WinCC Comfort/Advanced.",
                $"$.hmis[{plan.TargetDevice}].{section}");
        }

        private static void ApplyConnections(object hmi, List<HmiConnectionSpec> specs, List<DiagnosticIssue> warnings)
        {
            if (specs == null || specs.Count == 0) return;

            object connections = HmiCollections.Require(hmi, "Connection", null, isUnified: true);
            foreach (HmiConnectionSpec spec in specs)
            {
                object connection = HmiReflection.FindOrCreate(connections, spec.Name, "Unified HMI connection");
                void Set(string name, object value) =>
                    HmiReflection.SetOrWarn(connection, name, value, $"HMI connection '{spec.Name}'", warnings);

                Set("CommunicationDriver", spec.CommunicationDriver);
                Set("Partner", spec.Partner);
                Set("Station", spec.Station);
                Set("Node", spec.Node);
                Set("Disabled", spec.Disabled);
                Set("Comment", spec.Comment);
            }
        }

        private static void ApplyTagTables(object hmi, List<HmiTagTableSpec> specs, List<DiagnosticIssue> warnings)
        {
            if (specs == null || specs.Count == 0) return;

            object tables = HmiCollections.Require(hmi, "TagTable", null, isUnified: true);
            foreach (HmiTagTableSpec spec in specs)
            {
                object table = HmiReflection.FindOrCreate(tables, spec.Name, "Unified HMI tag table");
                object tags = HmiReflection.GetProperty(table, "Tags") ?? HmiReflection.GetProperty(hmi, "Tags")
                    ?? throw new NotSupportedException($"Unified HMI tag table '{spec.Name}' does not expose Tags.");

                foreach (HmiTagSpec tag in spec.Tags ?? new List<HmiTagSpec>())
                    ApplyTag(HmiReflection.FindOrCreate(tags, tag.Name, "Unified HMI tag"), tag, warnings);
            }
        }

        private static void ApplyTag(object target, HmiTagSpec spec, List<DiagnosticIssue> warnings)
        {
            void Set(string name, object value) =>
                HmiReflection.SetOrWarn(target, name, value, $"HMI tag '{spec.Name}'", warnings);

            Set("DataType", spec.DataType);
            if (!string.IsNullOrWhiteSpace(spec.Connection))
            {
                Set("Connection", spec.Connection);
                Set("PlcTag", spec.PlcTag);
                Set("Address", spec.Address);
                Set("AcquisitionCycle", spec.AcquisitionCycle);
                Set("AcquisitionMode", spec.AcquisitionMode);
            }
            Set("StartValue", spec.StartValue);
        }
    }
}
