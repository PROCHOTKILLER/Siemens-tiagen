using System.Collections.Generic;

namespace TiaGen.Core.Manifest
{
    /// <summary>Attribute values of one device item and of its channels.</summary>
    public sealed class ItemSettingsSpec
    {
        /// <summary>Device item name, or a slash-separated path matched against the end of the item path.</summary>
        public string Item { get; set; }
        public Dictionary<string, object> Attributes { get; set; } = new Dictionary<string, object>();
        public List<ChannelSettingsSpec> Channels { get; set; } = new List<ChannelSettingsSpec>();
    }
}
