using System.Collections.Generic;

namespace TiaGen.Core.Export
{
    public sealed class AiHmiScreenSummary
    {
        public string Kind { get; set; } // Screen | Template | Popup | Slidein | Overview
        public string Folder { get; set; }
        public string Name { get; set; }
        public int? Number { get; set; }
        public List<string> ReferencedTags { get; set; } = new List<string>();
        public List<string> VisibleTexts { get; set; } = new List<string>();
        public List<AiHmiScreenEventSummary> Events { get; set; } = new List<AiHmiScreenEventSummary>();
        public string SourceXmlRelativePath { get; set; }
    }
}
