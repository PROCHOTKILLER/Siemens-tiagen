using System.Collections.Generic;

namespace TiaGen.Core.Diff
{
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
}
