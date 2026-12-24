namespace TiaGen.Core.Lad
{
    public sealed class LadCallParamSpec
    {
        public string Name { get; set; }
        /// <summary>Input | Output | InOut | Return</summary>
        public string Section { get; set; } = "Input";
        public string DataType { get; set; } = "Bool";
        /// <summary>Bound tag/expression (null/empty = OpenCon for unconnected Output/Input).</summary>
        public string Value { get; set; }
    }
}
