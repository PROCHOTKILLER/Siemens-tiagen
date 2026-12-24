using TiaGen.Core.Manifest;

namespace TiaGen.Core.Planning
{
    public sealed class ResolvedTechnologyObjectSpec
    {
        public TechnologyObjectSpec Spec { get; set; }
        public string ImportXmlAbsolute { get; set; }
    }
}
