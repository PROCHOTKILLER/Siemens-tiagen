using System.Collections.Generic;

namespace TiaGen.Core.Export
{
    public sealed class AiHmiTagSummary
    {
        public string Name { get; set; }
        public string DataType { get; set; }
        public string Connection { get; set; }
        public string PlcTag { get; set; }
        public string Address { get; set; }
        public string AcquisitionCycle { get; set; }
        public string AcquisitionMode { get; set; }
        public Dictionary<string, string> Comment { get; set; }
    }
}
