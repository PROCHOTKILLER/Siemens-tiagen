using System;
using System.Globalization;
using System.Threading;
using TiaGen.Core.Localization;
using TiaGen.Core.Reporting;
using TiaGen.Core.Resources;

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
            // [WARNINGS AND CONSEQUENCES] Not disposed: after an abandoned wait the worker still reads the token.
            var cancellation = new CancellationTokenSource();
            ToolResult finished = null;
            Exception failure = null;

            var thread = new Thread(() =>
            {
                try { finished = work(cancellation.Token); }
                catch (Exception ex) { failure = ex; }
            });
            // [INTENT AND RATIONALE] Openness expects an STA thread on Windows; other systems only run the unit tests.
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
                    Message = TextFormat.Format(CoreText.Runtime_FinishedOverLimit, Seconds(limit))
                });
            }
            return finished;
        }

        /// <param name="nextPhase">Phase that will not be started.</param>
        /// <param name="stateLeft">What the user finds in the project afterwards.</param>
        public static void ThrowIfExpired(CancellationToken token, string nextPhase, string stateLeft)
        {
            if (token.IsCancellationRequested)
                throw new ToolException(TimeoutCode, TextFormat.Format(CoreText.Runtime_StoppedAtLimit, nextPhase, stateLeft));
        }

        private static ToolResult StillRunning(string command, TimeSpan limit, TimeSpan grace)
        {
            return Failed(command, new DiagnosticIssue
            {
                Code = TimeoutCode,
                Severity = DiagnosticSeverity.Error,
                Message = TextFormat.Format(CoreText.Runtime_NoAnswer, Seconds(limit), Seconds(grace))
            });
        }

        private static string Seconds(TimeSpan span) => span.TotalSeconds.ToString("0", CultureInfo.InvariantCulture);

        private static ToolResult Failed(string command, DiagnosticIssue issue)
        {
            var result = new ToolResult { Command = command, Ok = false, ExitCode = 1 };
            result.Diagnostics.Add(issue);
            return result;
        }
    }
}
