using System.Collections.Generic;

namespace TiaGen.Core.Export
{
    public sealed class AiHmiTextListEntrySummary
    {
        public string From { get; set; }
        public string To { get; set; }
        public Dictionary<string, string> Text { get; set; }
    }
}
