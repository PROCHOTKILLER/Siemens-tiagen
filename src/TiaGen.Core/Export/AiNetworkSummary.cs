using System.Collections.Generic;

namespace TiaGen.Core.Export
{
    public sealed class AiNetworkSummary
    {
        public int Index { get; set; }
        public string Language { get; set; }
        public Dictionary<string, string> Title { get; set; }
        public Dictionary<string, string> Comment { get; set; }
        public List<string> Rungs { get; set; }
        public string SclCode { get; set; }
    }
}
