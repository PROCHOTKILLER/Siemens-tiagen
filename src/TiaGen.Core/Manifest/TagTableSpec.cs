using System.Collections.Generic;

namespace TiaGen.Core.Manifest
{
    public sealed class TagTableSpec
    {
        public string Name { get; set; }
        public List<TagSpec> Tags { get; set; } = new List<TagSpec>();
        public List<UserConstantSpec> Constants { get; set; } = new List<UserConstantSpec>();
    }
}
