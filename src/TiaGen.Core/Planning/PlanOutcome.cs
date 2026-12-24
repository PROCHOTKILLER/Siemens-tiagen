using System.Collections.Generic;
using System.Linq;
using TiaGen.Core.Reporting;

namespace TiaGen.Core.Planning
{
    public sealed class PlanOutcome
    {
        public ExecutionPlan Plan { get; set; }
        public List<DiagnosticIssue> Diagnostics { get; set; } = new List<DiagnosticIssue>();
        public bool HasErrors => Diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error);
    }
}
