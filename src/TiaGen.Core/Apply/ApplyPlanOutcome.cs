using System.Collections.Generic;
using System.Linq;
using TiaGen.Core.Reporting;

namespace TiaGen.Core.Apply
{
    public sealed class ApplyPlanOutcome
    {
        public ResolvedApplyPlan Plan { get; set; }
        public List<DiagnosticIssue> Diagnostics { get; set; } = new List<DiagnosticIssue>();
        public bool HasErrors => Diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error);

        internal void AddError(string code, string message, string path)
        {
            Diagnostics.Add(new DiagnosticIssue
            {
                Code = code,
                Severity = DiagnosticSeverity.Error,
                Message = message,
                Path = path
            });
        }
    }
}
