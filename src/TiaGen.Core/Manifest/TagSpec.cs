using System.Collections.Generic;

namespace TiaGen.Core.Manifest
{
    public sealed class TagSpec
    {
        public string Name { get; set; }
        public string DataType { get; set; }
        public string Address { get; set; }
        public Dictionary<string, string> Comment { get; set; } = new Dictionary<string, string>();
    }
}
