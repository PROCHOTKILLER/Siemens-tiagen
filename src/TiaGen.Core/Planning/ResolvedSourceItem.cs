namespace TiaGen.Core.Planning
{
    public sealed class ResolvedSourceItem
    {
        public string Kind { get; set; }
        public string SourceName { get; set; }
        public string AbsolutePath { get; set; }
        public string TargetGroup { get; set; }
        public bool KeepOnError { get; set; }
        public bool AfterTechnologyObjects { get; set; }
    }
}
