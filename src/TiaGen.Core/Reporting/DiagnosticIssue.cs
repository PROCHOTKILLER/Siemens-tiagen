using System.Collections.Generic;

namespace TiaGen.Core.Reporting
{
    public sealed class DiagnosticIssue
    {
        public string Code { get; set; }
        public DiagnosticSeverity Severity { get; set; }
        public string Message { get; set; }
        public string Path { get; set; }
        public List<string> Details { get; set; } = new List<string>();
    }
}
