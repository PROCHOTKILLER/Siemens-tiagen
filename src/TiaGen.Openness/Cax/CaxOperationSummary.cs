using System.Collections.Generic;

namespace TiaGen.Openness.Cax
{
    public sealed class CaxOperationSummary
    {
        public string Operation { get; set; } // Export | Import
        public bool Succeeded { get; set; }
        public bool PartialSuccess { get; set; }
        public string AmlFile { get; set; }
        public string LogFile { get; set; }
        public string Device { get; set; }
        public string ImportOption { get; set; }
        public List<string> Errors { get; set; } = new List<string>();
        public List<string> Warnings { get; set; } = new List<string>();
        public List<string> LogLines { get; set; } = new List<string>();
    }
}
