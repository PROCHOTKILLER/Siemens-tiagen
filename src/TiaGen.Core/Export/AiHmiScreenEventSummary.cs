using System.Collections.Generic;

namespace TiaGen.Core.Export
{
    public sealed class AiHmiScreenEventSummary
    {
        public string SourceObject { get; set; }
        public string EventName { get; set; }
        public string Action { get; set; }
        public Dictionary<string, string> Parameters { get; set; }
    }
}
