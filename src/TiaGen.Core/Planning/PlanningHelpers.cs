using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using TiaGen.Core.Reporting;

namespace TiaGen.Core.Planning
{
    /// <summary>Rules and helpers shared by the planning validators.</summary>
    internal static class PlanningHelpers
    {
        public static readonly Regex ValidTiaNameRegex = new Regex(@"^[A-Za-z_][A-Za-z0-9_\- ]{0,127}$", RegexOptions.Compiled);

        public static readonly HashSet<string> AllowedIfExistsPolicies = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Replace", "Skip", "Fail"
        };

        public static string ResolveAbsolute(string path, string baseDir)
        {
            if (Path.IsPathRooted(path)) return Path.GetFullPath(path);
            return Path.GetFullPath(Path.Combine(baseDir ?? Environment.CurrentDirectory, path));
        }

        /// <summary>A value that a JSON boolean, number or string deserializes to.</summary>
        public static bool IsScalar(object value)
        {
            return value != null && (value is string || value.GetType().IsPrimitive || value is decimal);
        }

        public static void AddError(PlanOutcome outcome, string code, string message, string path)
        {
            outcome.Diagnostics.Add(new DiagnosticIssue
            {
                Code = code,
                Severity = DiagnosticSeverity.Error,
                Message = message,
                Path = path
            });
        }
    }
}
