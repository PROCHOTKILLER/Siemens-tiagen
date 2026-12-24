using System.Collections.Generic;

namespace TiaGen.Core.Reporting
{
    public sealed class CompilerSummary
    {
        public string State { get; set; }
        public int ErrorCount { get; set; }
        public int WarningCount { get; set; }
        public List<CompilerMessageItem> Messages { get; set; } = new List<CompilerMessageItem>();
    }
}
