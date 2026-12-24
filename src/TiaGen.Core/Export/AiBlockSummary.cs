using System.Collections.Generic;

namespace TiaGen.Core.Export
{
    public sealed class AiBlockSummary
    {
        public string Kind { get; set; }
        public string Group { get; set; }
        public string Name { get; set; }
        public int? Number { get; set; }
        public string ProgrammingLanguage { get; set; }
        public string SecondaryType { get; set; }
        public string InstanceOfName { get; set; }
        public string MemoryLayout { get; set; }
        public Dictionary<string, string> Title { get; set; }
        public Dictionary<string, string> Comment { get; set; }
        public Dictionary<string, List<AiMemberSummary>> Interface { get; set; }
        public List<AiNetworkSummary> Networks { get; set; }
        public string SourceXmlRelativePath { get; set; }
    }
}
