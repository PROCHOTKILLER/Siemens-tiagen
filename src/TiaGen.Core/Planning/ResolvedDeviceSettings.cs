using System.Collections.Generic;
using Newtonsoft.Json;
using TiaGen.Core.Manifest;

namespace TiaGen.Core.Planning
{
    /// <summary>Device item settings of one device: first those from a file, then the inline ones.</summary>
    public sealed class ResolvedDeviceSettings
    {
        public string Device { get; set; }
        public string SourceFile { get; set; }
        public string SourceDevice { get; set; }

        public int FileItemCount => FileItems.Count;

        /// <summary>Not serialized: a whole station export would swamp the dry-run output.</summary>
        [JsonIgnore]
        public List<ItemSettingsSpec> FileItems { get; set; } = new List<ItemSettingsSpec>();

        public List<ItemSettingsSpec> InlineItems { get; set; } = new List<ItemSettingsSpec>();
    }
}
