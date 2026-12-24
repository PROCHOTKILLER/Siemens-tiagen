namespace TiaGen.Core.Export
{
    public sealed class ExportSkippedItem
    {
        public string Device { get; set; }
        public string Scope { get; set; }
        public string Item { get; set; }
        public string Reason { get; set; }
    }
}
