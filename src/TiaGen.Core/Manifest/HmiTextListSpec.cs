using System.Collections.Generic;

namespace TiaGen.Core.Manifest
{
    public sealed class HmiTextListSpec
    {
        public string Name { get; set; }
        /// <summary>Decimal | Binary | BitNumber</summary>
        public string ListRange { get; set; } = "Decimal";
        public Dictionary<string, string> Comment { get; set; } = new Dictionary<string, string>();
        public List<HmiTextListEntrySpec> Entries { get; set; } = new List<HmiTextListEntrySpec>();
    }
}
