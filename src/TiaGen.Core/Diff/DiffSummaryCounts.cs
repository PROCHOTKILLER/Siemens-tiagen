namespace TiaGen.Core.Diff
{
    public sealed class DiffSummaryCounts
    {
        public int Added { get; set; }
        public int Removed { get; set; }
        public int Modified { get; set; }
        public int Total => Added + Removed + Modified;
    }
}
