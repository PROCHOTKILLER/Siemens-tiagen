using System;
using System.IO;
using TiaGen.Core.Export;
using TiaGen.Core.Reporting;
using TiaGen.Openness.Inspection;
using static TiaGen.Openness.Export.ExportHelpers;

namespace TiaGen.Openness.Export
{
    /// <summary>Entry points for HMI and drive device export.</summary>
    internal static class HmiAndDriveExporters
    {
        public static void ExportHmiDevice(
            DiscoveredDevice disc,
            ExportRequest request,
            string absOut,
            bool needRaw,
            bool needAi,
            ExportedDeviceSummary devEntry,
            ExportIndexReport index,
            ToolResult result)
        {
            object hmi = disc.HmiSoftware;
            if (hmi == null) return;

            string devSafe = SanitizeSegment(disc.Info.Name);
            string hmiRootRel = $"hmi/{devSafe}";
            string hmiRootAbs = Path.Combine(absOut, "hmi", devSafe);

            if (IsUnifiedHmi(hmi))
            {
                UnifiedHmiExporter.ExportUnifiedHmiDevice(disc, hmi, request, hmiRootAbs, hmiRootRel, devEntry, index, result);
                return;
            }

            ComfortHmiExporter.Export(disc, hmi, request, hmiRootAbs, hmiRootRel, needRaw, needAi, devEntry, index, result);
        }

        public static void ExportVfdDevice(
            DiscoveredDevice disc,
            ExportRequest request,
            string absOut,
            ExportedDeviceSummary devEntry,
            ExportIndexReport index,
            ToolResult result)
        {
            DriveExporter.ExportVfdDevice(disc, request, absOut, devEntry, index, result);
        }

        private static bool IsUnifiedHmi(object hmi)
        {
            Type t = hmi.GetType();
            return string.Equals(t.Name, "HmiSoftware", StringComparison.OrdinalIgnoreCase) ||
                   (t.FullName != null && t.FullName.IndexOf("HmiUnified", StringComparison.OrdinalIgnoreCase) >= 0);
        }
    }
}
