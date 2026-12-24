using System.Collections.Generic;

namespace TiaGen.Core.Manifest
{
    public sealed class HmiEventSpec
    {
        /// <summary>Click | Press | Release | SwitchOn | SwitchOff | InputFinished</summary>
        public string Event { get; set; } = "Click";
        public List<HmiActionSpec> Actions { get; set; } = new List<HmiActionSpec>();
    }
}
