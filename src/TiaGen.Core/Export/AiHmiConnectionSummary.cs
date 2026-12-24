using System.Collections.Generic;

namespace TiaGen.Core.Export
{
    public sealed class AiHmiConnectionSummary
    {
        public string Name { get; set; }
        public string Driver { get; set; }
        public string Partner { get; set; }
        public Dictionary<string, string> Parameters { get; set; }
        public string SourceXmlRelativePath { get; set; }
    }
}
