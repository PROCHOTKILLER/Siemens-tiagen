namespace TiaGen.Core.Manifest
{
    /// <summary>A PLC tag table exported as SimaticML (SW.Tags.PlcTagTable).</summary>
    public sealed class TagTableImportSpec
    {
        public string File { get; set; }
        /// <summary>Optional slash-separated tag table group path.</summary>
        public string TargetGroup { get; set; }
    }
}
