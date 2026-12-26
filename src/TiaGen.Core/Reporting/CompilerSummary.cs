using System;
using System.Collections.Generic;
using System.Linq;

namespace TiaGen.Core.Reporting
{
    public sealed class CompilerSummary
    {
        private const string ErrorState = "Error";

        public string State { get; set; }
        public int ErrorCount { get; set; }
        public int WarningCount { get; set; }

        /// <summary>
        /// The only reliable verdict: a compilation that TIA Portal aborts ends in the state "Error" with an error count of 0.
        /// </summary>
        public bool HasErrors => ErrorCount > 0 || IsError(State) || FindErrorMessages().Any();

        public List<CompilerMessageItem> Messages { get; set; } = new List<CompilerMessageItem>();

        /// <summary>A method, so that the messages do not appear twice in the JSON result.</summary>
        public IEnumerable<CompilerMessageItem> FindErrorMessages() => Messages.Where(m => IsError(m.State));

        private static bool IsError(string state) => string.Equals(state, ErrorState, StringComparison.OrdinalIgnoreCase);
    }
}
