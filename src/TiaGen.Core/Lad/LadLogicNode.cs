using System.Collections.Generic;

namespace TiaGen.Core.Lad
{
    public sealed class LadLogicNode
    {
        /// <summary>
        /// no | nc | not | and | or | p_trig | n_trig | cmp | in_range | out_range |
        /// ton | tof | tp | tonr | ctu | ctd | ctud | sr | rs
        /// </summary>
        public string Op { get; set; }
        /// <summary>For no, nc, sr, rs: global tag, DB path (including array[idx] and .%X0 bit slice), or #local variable.</summary>
        public string Tag { get; set; }
        /// <summary>For p_trig, n_trig: edge memory bit (#sEdge or DB bit).</summary>
        public string Mem { get; set; }
        /// <summary>For and, or: child logic nodes.</summary>
        public List<LadLogicNode> Items { get; set; } = new List<LadLogicNode>();

        // For cmp: == | != | > | >= | < | <=
        public string Cmp { get; set; }
        /// <summary>Data type for cmp / in_range / out_range / counters (e.g. Int, DInt, Real).</summary>
        public string DataType { get; set; }
        public string Left { get; set; }
        public string Right { get; set; }

        // For in_range / out_range
        public string Min { get; set; }
        public string Value { get; set; }
        public string Max { get; set; }

        // For inline ton | tof | tp | tonr
        public string Instance { get; set; }
        public string Pt { get; set; }
        public string Et { get; set; }

        // For inline ctu | ctd | ctud | tonr | sr | rs
        public string Pv { get; set; }
        public string Cv { get; set; }
        public string Reset { get; set; }
        public string Load { get; set; }
        public string Cd { get; set; }
        public string Set { get; set; }
        public LadLogicNode ResetLogic { get; set; }
        public LadLogicNode SetLogic { get; set; }
    }
}
