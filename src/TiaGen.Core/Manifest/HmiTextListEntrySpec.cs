using System.Collections.Generic;

namespace TiaGen.Core.Manifest
{
    public sealed class HmiTextListEntrySpec
    {
        public int From { get; set; }
        /// <summary>Optional upper bound. When omitted or equal to From, EntryType is SingleValue; otherwise Range.</summary>
        public int? To { get; set; }
        public bool DefaultEntry { get; set; } = false;
        public Dictionary<string, string> Text { get; set; } = new Dictionary<string, string>();
    }
}
