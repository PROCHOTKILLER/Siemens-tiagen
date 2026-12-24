using System.Collections.Generic;

namespace TiaGen.Core.Export
{
    public sealed class AiMemberSummary
    {
        public string Name { get; set; }
        public string DataType { get; set; }
        public string StartValue { get; set; }
        public Dictionary<string, string> Comment { get; set; }
        public List<AiMemberSummary> Members { get; set; }
    }
}
