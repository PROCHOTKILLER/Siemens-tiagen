using System.Collections.Generic;

namespace TiaGen.Core.Diff
{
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

        /// <summary>Files that could not be compared; the comparison is incomplete when not empty.</summary>
        public List<string> Problems { get; set; } = new List<string>();
    }
}
