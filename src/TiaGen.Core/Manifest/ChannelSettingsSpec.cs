using System.Collections.Generic;

namespace TiaGen.Core.Manifest
{
    public sealed class ChannelSettingsSpec
    {
        public int? Number { get; set; }
        /// <summary>Optional: None | Analog | Digital | Technology</summary>
        public string Type { get; set; }
        /// <summary>Optional: None | Input | Output | Complex</summary>
        public string IoType { get; set; }
        public Dictionary<string, object> Attributes { get; set; } = new Dictionary<string, object>();
    }
}
