using System.Collections.Generic;

namespace TiaGen.Core.Export
{
    public sealed class AiHmiTextListSummary
    {
        public string Name { get; set; }
        public string Selection { get; set; }
        public List<AiHmiTextListEntrySummary> Entries { get; set; } = new List<AiHmiTextListEntrySummary>();
        public string SourceXmlRelativePath { get; set; }
    }
}
