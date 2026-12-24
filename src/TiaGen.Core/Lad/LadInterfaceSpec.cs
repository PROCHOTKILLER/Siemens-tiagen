using System.Collections.Generic;

namespace TiaGen.Core.Lad
{
    public sealed class LadInterfaceSpec
    {
        public List<LadMemberSpec> Input { get; set; } = new List<LadMemberSpec>();
        public List<LadMemberSpec> Output { get; set; } = new List<LadMemberSpec>();
        public List<LadMemberSpec> InOut { get; set; } = new List<LadMemberSpec>();
        public List<LadMemberSpec> Static { get; set; } = new List<LadMemberSpec>();
        public List<LadMemberSpec> Temp { get; set; } = new List<LadMemberSpec>();
        public List<LadMemberSpec> Constant { get; set; } = new List<LadMemberSpec>();
    }
}
