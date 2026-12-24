using System;
using System.Collections.Generic;
using TiaGen.Core.Manifest;
using static TiaGen.Core.Planning.PlanningHelpers;

namespace TiaGen.Core.Planning
{
    /// <summary>Declarative HMI data: connections, tag tables and text lists.</summary>
    internal static class HmiDataValidator
    {
        public static void Validate(PlanOutcome outcome, HmiOptions hmi, string basePath)
        {
            ValidateConnections(outcome, hmi, basePath);
            ValidateTagTables(outcome, hmi, basePath);
            ValidateTextLists(outcome, hmi, basePath);
        }

        private static void ValidateConnections(PlanOutcome outcome, HmiOptions hmi, string basePath)
        {
            var seenConns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int j = 0; j < (hmi.Connections?.Count ?? 0); j++)
            {
                var c = hmi.Connections[j];
                string p = $"{basePath}.connections[{j}]";
                if (string.IsNullOrWhiteSpace(c.Name))
                    AddError(outcome, "PLAN_HMI_CONN_NAME", "HMI connection name is required.", p + ".name");
                else if (!seenConns.Add(c.Name))
                    AddError(outcome, "PLAN_HMI_CONN_DUP", $"Duplicate HMI connection name: '{c.Name}'.", p + ".name");
            }
        }

        private static void ValidateTagTables(PlanOutcome outcome, HmiOptions hmi, string basePath)
        {
            var seenTables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seenTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int j = 0; j < (hmi.TagTables?.Count ?? 0); j++)
            {
                var tbl = hmi.TagTables[j];
                string p = $"{basePath}.tagTables[{j}]";
                if (string.IsNullOrWhiteSpace(tbl.Name))
                    AddError(outcome, "PLAN_HMI_TAGTABLE_NAME", "HMI tag table name is required.", p + ".name");
                else if (!seenTables.Add(tbl.Name))
                    AddError(outcome, "PLAN_HMI_TAGTABLE_DUP", $"Duplicate HMI tag table name: '{tbl.Name}'.", p + ".name");

                foreach (var tag in tbl.Tags ?? new List<HmiTagSpec>())
                {
                    if (string.IsNullOrWhiteSpace(tag.Name) || tag.Name.Trim() != tag.Name)
                        AddError(outcome, "PLAN_HMI_TAG_NAME", $"Invalid HMI tag name: '{tag.Name}'.", p + ".tags");
                    else if (!seenTags.Add(tag.Name))
                        AddError(outcome, "PLAN_HMI_TAG_DUP", $"Duplicate HMI tag name: '{tag.Name}'.", p + ".tags");
                }
            }
        }

        private static void ValidateTextLists(PlanOutcome outcome, HmiOptions hmi, string basePath)
        {
            var seenTextLists = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int j = 0; j < (hmi.TextLists?.Count ?? 0); j++)
            {
                var tl = hmi.TextLists[j];
                string p = $"{basePath}.textLists[{j}]";
                if (string.IsNullOrWhiteSpace(tl.Name))
                    AddError(outcome, "PLAN_HMI_TEXTLIST_NAME", "HMI text list name is required.", p + ".name");
                else if (!seenTextLists.Add(tl.Name))
                    AddError(outcome, "PLAN_HMI_TEXTLIST_DUP", $"Duplicate HMI text list name: '{tl.Name}'.", p + ".name");

                string range = string.IsNullOrWhiteSpace(tl.ListRange) ? "Decimal" : tl.ListRange;
                if (!string.Equals(range, "Decimal", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(range, "Binary", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(range, "BitNumber", StringComparison.OrdinalIgnoreCase))
                {
                    AddError(outcome, "PLAN_HMI_TEXTLIST_RANGE",
                        $"Invalid HMI text list range '{range}'. Allowed: Decimal, Binary, BitNumber.",
                        p + ".listRange");
                }
            }
        }
    }
}
