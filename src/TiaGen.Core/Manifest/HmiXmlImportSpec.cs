namespace TiaGen.Core.Manifest
{
    public sealed class HmiXmlImportSpec
    {
        /// <summary>Connection | TagTable | Tag | Screen | Template | Popup | Script | TextList | Cycle | Graphic</summary>
        public string Kind { get; set; }
        /// <summary>Path to SimaticML HMI .xml file (relative to manifest directory or absolute).</summary>
        public string File { get; set; }
        /// <summary>Optional subfolder path inside HMI (applies to TagTable, Tag, Screen, Template, Popup, Script).</summary>
        public string TargetFolder { get; set; }
    }
}
