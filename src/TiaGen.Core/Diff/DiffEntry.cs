namespace TiaGen.Core.Diff
{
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
}
