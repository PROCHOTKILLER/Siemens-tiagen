using System;
using System.Threading;
using TiaGen.Core.Reporting;

namespace TiaGen.Core.Runtime
{
    /// <summary>
    /// Runs a long operation with a time limit. A call into TIA Portal cannot be interrupted, so the limit is
    /// a request to stop at the next safe point; the operation reports there what state it leaves behind.
    /// </summary>
    public static class TimeLimitedOperation
    {
        public const string TimeoutCode = "TIA_TIMEOUT";

        /// <param name="work">Receives a token to be checked between phases with <see cref="ThrowIfExpired"/>.</param>
        /// <param name="grace">Extra time to reach the next safe point after the limit.</param>
        public static ToolResult Run(string command, Func<CancellationToken, ToolResult> work, TimeSpan limit, TimeSpan grace)
        {
            // Not disposed: after an abandoned wait the worker still reads the token.
            var cancellation = new CancellationTokenSource();
            ToolResult finished = null;
            Exception failure = null;

            var thread = new Thread(() =>
            {
                try { finished = work(cancellation.Token); }
                catch (Exception ex) { failure = ex; }
            });
            // Openness expects an STA thread on Windows; other systems only run the unit tests.
            if (Environment.OSVersion.Platform == PlatformID.Win32NT) thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Start();

            bool inTime = thread.Join(limit);
            if (!inTime)
            {
                cancellation.Cancel();
                if (!thread.Join(grace)) return StillRunning(command, limit, grace);
            }

            if (failure != null)
            {
                return Failed(command, new DiagnosticIssue
                {
                    Code = (failure as ToolException)?.Code ?? "TIA_UNEXPECTED",
                    Severity = DiagnosticSeverity.Error,
                    Message = failure.Message
                });
            }

            if (!inTime && finished.Ok)
            {
                finished.Diagnostics.Add(new DiagnosticIssue
                {
                    Code = TimeoutCode,
                    Severity = DiagnosticSeverity.Warning,
                    Message = $"The operation finished, but it took longer than the limit of {limit.TotalSeconds:0} s."
                });
            }
            return finished;
        }

        /// <param name="nextPhase">Phase that will not be started.</param>
        /// <param name="stateLeft">What the user finds in the project afterwards.</param>
        public static void ThrowIfExpired(CancellationToken token, string nextPhase, string stateLeft)
        {
            if (token.IsCancellationRequested)
                throw new ToolException(TimeoutCode, $"The time limit was reached; stopped before: {nextPhase}. {stateLeft}");
        }

        private static ToolResult StillRunning(string command, TimeSpan limit, TimeSpan grace)
        {
            return Failed(command, new DiagnosticIssue
            {
                Code = TimeoutCode,
                Severity = DiagnosticSeverity.Error,
                Message = $"TIA Portal did not answer within {limit.TotalSeconds:0} s plus {grace.TotalSeconds:0} s of waiting for a safe point. " +
                          "The state of the project is unknown: open it in TIA Portal and check it, or restore the backup."
            });
        }

        private static ToolResult Failed(string command, DiagnosticIssue issue)
        {
            var result = new ToolResult { Command = command, Ok = false, ExitCode = 1 };
            result.Diagnostics.Add(issue);
            return result;
        }
    }
}
