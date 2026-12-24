using System.Collections.Generic;

namespace TiaGen.Core.Reporting
{
    public static class DiagnosticIssueListExtensions
    {
        /// <summary>Records something that did not happen as requested but does not stop the operation.</summary>
        public static void AddWarning(this List<DiagnosticIssue> issues, string code, string message, string path = null)
        {
            issues.Add(new DiagnosticIssue
            {
                Code = code,
                Severity = DiagnosticSeverity.Warning,
                Message = message,
                Path = path
            });
        }
    }
}
