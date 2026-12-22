using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace TiaGen.Core.Diff
{
    [JsonConverter(typeof(StringEnumConverter))]
    public enum DiffChangeKind
    {
        Added,
        Removed,
        Modified
    }

    public sealed class DiffSummaryCounts
    {
        public int Added { get; set; }
        public int Removed { get; set; }
        public int Modified { get; set; }
        public int Total => Added + Removed + Modified;
    }

    public sealed class DiffEntry
    {
        public string Category { get; set; }
        public string Device { get; set; }
        public string Item { get; set; }
        public DiffChangeKind Kind { get; set; }
        public string Before { get; set; }
        public string After { get; set; }
        public string Details { get; set; }
    }

    public sealed class DiffFileEntry
    {
        public string Category { get; set; }
        public string Device { get; set; }
        public string Item { get; set; }
        public string RelativePath { get; set; }
        public DiffChangeKind Kind { get; set; }
        public int LinesAdded { get; set; }
        public int LinesRemoved { get; set; }
        public List<string> UnifiedDiff { get; set; } = new List<string>();
        public bool DiffTruncated { get; set; }
    }

    public sealed class ExportDiffReport
    {
        public string BaseDirectory { get; set; }
        public string TargetDirectory { get; set; }
        public string BaseProject { get; set; }
        public string TargetProject { get; set; }
        public bool HasDifferences { get; set; }
        public DiffSummaryCounts Overall { get; set; } = new DiffSummaryCounts();
        public Dictionary<string, DiffSummaryCounts> ByCategory { get; set; } = new Dictionary<string, DiffSummaryCounts>();
        public List<DiffEntry> DeviceChanges { get; set; } = new List<DiffEntry>();
        public List<DiffEntry> TagChanges { get; set; } = new List<DiffEntry>();
        public List<DiffEntry> DriveParamChanges { get; set; } = new List<DiffEntry>();
        public List<DiffFileEntry> FileChanges { get; set; } = new List<DiffFileEntry>();
    }
}
