using System;
using System.Collections.Generic;

namespace TiaGen.Core.Export
{
    public sealed class ExportIndexReport
    {
        public string ToolVersion { get; set; } = Runtime.ToolVersion.Current;
        public string ExportedAtUtc { get; set; } = DateTime.UtcNow.ToString("o");
        public string ProjectName { get; set; }
        public string ProjectPath { get; set; }
        public string OutputDirectory { get; set; }
        public ExportFormat Format { get; set; }
        public Dictionary<string, object> Filters { get; set; } = new Dictionary<string, object>();
        public List<string> Scopes { get; set; } = new List<string>();
        public string HardwareFile { get; set; }
        public string CaxFile { get; set; }
        public string CaxLogFile { get; set; }
        /// <summary>Exported project graphics, relative to the output directory.</summary>
        public List<string> GraphicsFiles { get; set; } = new List<string>();
        public List<ExportedDeviceSummary> Devices { get; set; } = new List<ExportedDeviceSummary>();
        public List<ExportSkippedItem> Skipped { get; set; } = new List<ExportSkippedItem>();
        public ExportStats Stats { get; set; } = new ExportStats();
    }
}
