using System.Collections.Generic;

namespace TiaGen.Core.Manifest
{
    public sealed class HmiAppearanceAnimationSpec
    {
        /// <summary>HMI tag name monitored by the appearance animation.</summary>
        public string Tag { get; set; }
        public List<HmiAppearanceRangeSpec> Ranges { get; set; } = new List<HmiAppearanceRangeSpec>();
    }
}
