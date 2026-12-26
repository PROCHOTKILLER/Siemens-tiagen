using Siemens.Engineering;

namespace TiaGen.Openness.Executors
{
    /// <summary>One pending attribute value of a device item or channel.</summary>
    internal sealed class AttributeWrite
    {
        public IEngineeringObject Target { get; set; }
        /// <summary>Element named in warnings.</summary>
        public string Owner { get; set; }
        public string Name { get; set; }
        public object Value { get; set; }
        public bool FromFile { get; set; }
    }
}
