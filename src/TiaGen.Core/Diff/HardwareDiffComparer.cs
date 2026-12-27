using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace TiaGen.Core.Diff
{
    /// <summary>Per-device semantic comparison of hardware.json.</summary>
    internal static class HardwareDiffComparer
    {
        public static void Compare(
            string rel,
            ExportFileReader baseReader,
            ExportFileReader targetReader,
            ExportDiffReport report)
        {
            var baseDevs = baseReader.ReadHardwareDevices(rel, out bool baseUnreadable);
            var targetDevs = targetReader.ReadHardwareDevices(rel, out bool targetUnreadable);
            bool incomplete = baseUnreadable || targetUnreadable;

            var names = new SortedSet<string>(baseDevs.Keys, StringComparer.OrdinalIgnoreCase);
            foreach (string n in targetDevs.Keys) names.Add(n);

            foreach (string name in names)
            {
                bool inA = baseDevs.TryGetValue(name, out JObject a);
                bool inB = targetDevs.TryGetValue(name, out JObject b);
                if (incomplete && !(inA && inB)) continue;

                if (!inA && inB)
                {
                    report.DeviceChanges.Add(new DiffEntry
                    {
                        Category = "Hardware",
                        Device = name,
                        Item = name,
                        Kind = DiffChangeKind.Added,
                        After = SummarizeDevice(b)
                    });
                    DiffRecorder.RecordCount(report, "Hardware", DiffChangeKind.Added);
                }
                else if (inA && !inB)
                {
                    report.DeviceChanges.Add(new DiffEntry
                    {
                        Category = "Hardware",
                        Device = name,
                        Item = name,
                        Kind = DiffChangeKind.Removed,
                        Before = SummarizeDevice(a)
                    });
                    DiffRecorder.RecordCount(report, "Hardware", DiffChangeKind.Removed);
                }
                else if (inA && inB)
                {
                    string normA = ExportFileReader.NormalizeJToken(a).ToString(Formatting.None);
                    string normB = ExportFileReader.NormalizeJToken(b).ToString(Formatting.None);
                    if (!string.Equals(normA, normB, StringComparison.Ordinal))
                    {
                        var diffs = DescribeObjectFieldDiffs(a, b, new[] { "Group", "Role", "Ip", "SubnetMask", "Subnet", "IoSystem", "IoController", "ModulesCount" });
                        report.DeviceChanges.Add(new DiffEntry
                        {
                            Category = "Hardware",
                            Device = name,
                            Item = name,
                            Kind = DiffChangeKind.Modified,
                            Before = SummarizeDevice(a),
                            After = SummarizeDevice(b),
                            Details = diffs.Count > 0 ? string.Join("; ", diffs) : "Device hardware/IO details changed"
                        });
                        DiffRecorder.RecordCount(report, "Hardware", DiffChangeKind.Modified);
                    }
                }
            }
        }

        // [ERROR HANDLING AND EDGE CASES] Device keys are camelCase in real exports, so every lookup ignores case.
        private static string DeviceField(JObject d, string name)
        {
            return d.GetValue(name, StringComparison.OrdinalIgnoreCase)?.ToString();
        }

        private static string SummarizeDevice(JObject d)
        {
            string role = DeviceField(d, "Role") ?? "Other";
            string ip = DeviceField(d, "Ip") ?? "";
            string grp = DeviceField(d, "Group") ?? "";
            return $"[{role}]" + (string.IsNullOrEmpty(grp) ? "" : $" Group={grp}") + (string.IsNullOrEmpty(ip) ? "" : $" IP={ip}");
        }

        private static List<string> DescribeObjectFieldDiffs(JObject a, JObject b, string[] fields)
        {
            var list = new List<string>();
            foreach (string f in fields)
            {
                string va = DeviceField(a, f) ?? "";
                string vb = DeviceField(b, f) ?? "";
                if (!string.Equals(va, vb, StringComparison.Ordinal))
                    list.Add($"{f}: '{va}' -> '{vb}'");
            }
            return list;
        }
    }
}
