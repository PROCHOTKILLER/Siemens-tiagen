namespace TiaGen.Core.Manifest
{
    public sealed class ModuleSpec
    {
        /// <summary>Optional container target: "Rack" (default) or "Cpu" (for S7-1200 Signal Boards).</summary>
        public string Parent { get; set; } = "Rack";
        public int Slot { get; set; }
        public string Name { get; set; }
        public string TypeIdentifier { get; set; }
        public int? StartAddressIn { get; set; }
        public int? ByteLengthIn { get; set; }
        public int? StartAddressOut { get; set; }
        public int? ByteLengthOut { get; set; }
    }
}
