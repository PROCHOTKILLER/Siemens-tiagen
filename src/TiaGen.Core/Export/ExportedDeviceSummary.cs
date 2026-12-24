using System.Collections.Generic;
using TiaGen.Core.Reporting;

namespace TiaGen.Core.Export
{
    public sealed class ExportedDeviceSummary
    {
        public string Name { get; set; }
        public string Group { get; set; }
        public string Role { get; set; }
        public string Ip { get; set; }
        public CompilerSummary PreExportCompile { get; set; }
        public List<string> Files { get; set; } = new List<string>();
        public List<string> Notes { get; set; } = new List<string>();
    }
}
