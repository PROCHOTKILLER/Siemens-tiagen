using System.Collections.Generic;

namespace TiaGen.Core.Lad
{
    public sealed class LadNetworkSpec
    {
        public Dictionary<string, string> Title { get; set; } = new Dictionary<string, string>();
        public Dictionary<string, string> Comment { get; set; } = new Dictionary<string, string>();
        /// <summary>Optional input logic tree (null = unconditional rung connected directly to Powerrail).</summary>
        public LadLogicNode Logic { get; set; }
        /// <summary>One or more parallel outputs/instructions executed when Logic is TRUE (or unconditionally).</summary>
        public List<LadOutputNode> Outputs { get; set; } = new List<LadOutputNode>();
    }
}
