namespace TiaGen.Core.Lad
{
    /// <summary>What TIA Portal reports for one timing attribute of a cyclic interrupt OB.</summary>
    public sealed class CyclicTimingReading
    {
        public string Block { get; set; }
        public string Attribute { get; set; }
        public int RequestedUs { get; set; }
        /// <summary>Value as returned by Openness, in the unit used by this CPU and TIA version.</summary>
        public long? RawValue { get; set; }
        /// <summary>Null when the value or its unit could not be determined.</summary>
        public long? ActualUs { get; set; }
        public bool Writable { get; set; }
        /// <summary>True when TiaGen wrote the requested value.</summary>
        public bool Written { get; set; }
    }
}
