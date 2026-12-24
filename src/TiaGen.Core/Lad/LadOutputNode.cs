using System.Collections.Generic;

namespace TiaGen.Core.Lad
{
    public sealed class LadOutputNode
    {
        /// <summary>
        /// coil | ncoil | set | reset | sr | rs | move |
        /// ton | tof | tp | tonr | ctu | ctd | ctud |
        /// add | sub | mul | div | mod | max | min | limit |
        /// convert | norm_x | scale_x | call
        /// </summary>
        public string Op { get; set; }
        /// <summary>For coil, ncoil, set, reset, sr, rs.</summary>
        public string Tag { get; set; }

        // For move / convert
        public string From { get; set; }
        public string To { get; set; }

        // For ton | tof | tp | tonr
        public string Instance { get; set; }
        public string Pt { get; set; }
        public string Et { get; set; }
        /// <summary>Optional coil tag wired directly to timer/counter/flip-flop Q (or QU for CTUD) output.</summary>
        public string Q { get; set; }

        // For ctu | ctd | ctud
        public string Pv { get; set; }
        public string Cv { get; set; }
        /// <summary>Optional coil tag wired to CTUD.QD output.</summary>
        public string Qd { get; set; }
        public string Reset { get; set; }
        public string Load { get; set; }
        public string Cd { get; set; }

        // For sr | rs
        public string Set { get; set; }
        public LadLogicNode ResetLogic { get; set; }
        public LadLogicNode SetLogic { get; set; }

        // For math (add, sub, mul, div, mod, max, min, limit), convert, norm_x, scale_x
        public string DataType { get; set; }
        public string SrcType { get; set; }
        public string DestType { get; set; }
        public string In1 { get; set; }
        public string In2 { get; set; }
        /// <summary>Optional list of 2+ inputs for multi-input Add / Mul / Max / Min instructions.</summary>
        public List<string> Inputs { get; set; } = new List<string>();
        public string Min { get; set; }
        public string Value { get; set; }
        public string Max { get; set; }
        public string Out { get; set; }

        // For call (FB, FC, or SystemFB such as PID_Temp / PID_Compact)
        public string Block { get; set; }
        /// <summary>FB | FC | SystemFB</summary>
        public string BlockType { get; set; } = "FB";
        /// <summary>Optional instruction version for SystemFB calls (e.g. "1.1" for PID_Temp, "2.3" for PID_Compact).</summary>
        public string Version { get; set; }
        public List<LadCallParamSpec> Parameters { get; set; } = new List<LadCallParamSpec>();

        /// <summary>
        /// Optional series-chained outputs wired from this instruction's ENO (or Q/QU/q for timers/counters/SR/RS).
        /// </summary>
        public List<LadOutputNode> Then { get; set; } = new List<LadOutputNode>();
    }
}
