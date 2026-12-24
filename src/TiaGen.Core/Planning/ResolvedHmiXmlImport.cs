namespace TiaGen.Core.Planning
{
    public sealed class ResolvedHmiXmlImport
    {
        public string Kind { get; set; }
        public string SourceName { get; set; }
        public string AbsolutePath { get; set; }
        public string TargetFolder { get; set; }
    }
}
