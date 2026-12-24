using System.Collections.Generic;

namespace TiaGen.Core.Export
{
    public sealed class AiHmiTagTableSummary
    {
        public string Name { get; set; }
        public string Folder { get; set; }
        public List<AiHmiTagSummary> Tags { get; set; } = new List<AiHmiTagSummary>();
        public string SourceXmlRelativePath { get; set; }
    }
}
