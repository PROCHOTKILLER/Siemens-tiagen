using System.Collections.Generic;

namespace TiaGen.Core.Manifest
{
    public sealed class HmiTagTableSpec
    {
        public string Name { get; set; }
        /// <summary>Optional subfolder path inside HMI Tags (e.g. "01_Process").</summary>
        public string TargetFolder { get; set; }
        public List<HmiTagSpec> Tags { get; set; } = new List<HmiTagSpec>();
    }
}
