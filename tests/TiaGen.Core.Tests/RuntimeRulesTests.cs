using System;
using System.IO;
using System.Threading;
using TiaGen.Core.Planning;
using TiaGen.Core.Reporting;
using TiaGen.Core.Runtime;
using Xunit;

namespace TiaGen.Core.Tests
{
    /// <summary>Rules used by the Openness layer that can be tested without TIA Portal.</summary>
    public sealed class RuntimeRulesTests
    {
        private static readonly TimeSpan Long = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(50);

        [Fact]
        public void Attach_Picks_The_Instance_With_The_Requested_Project()
        {
            string wanted = Path.Combine(Path.GetTempPath(), "Line.ap17");

            Assert.Equal(1, AttachTargetSelector.Select(new[] { null, wanted.ToUpperInvariant() }, wanted));
            Assert.Equal(0, AttachTargetSelector.Select(new string[] { null }, wanted));
        }

        [Fact]
        public void Attach_Never_Guesses_Between_Several_Instances()
        {
            Assert.Equal("TIA_ATTACH_AMBIGUOUS", Assert.Throws<ToolException>(
                () => AttachTargetSelector.Select(new[] { null, "Other.ap17" }, "Line.ap17")).Code);
            Assert.Equal("TIA_ATTACH_NO_INSTANCE", Assert.Throws<ToolException>(
                () => AttachTargetSelector.Select(new string[0], "Line.ap17")).Code);
        }

        [Fact]
        public void Operation_Within_The_Limit_Returns_Its_Result()
        {
            ToolResult result = TimeLimitedOperation.Run("apply", token => new ToolResult { Ok = true }, Long, Long);

            Assert.True(result.Ok);
            Assert.Empty(result.Diagnostics);
        }

        [Fact]
        public void Expired_Operation_Stops_At_The_Next_Safe_Point()
        {
            bool saved = false;
            ToolResult result = TimeLimitedOperation.Run("apply", token =>
            {
                token.WaitHandle.WaitOne();
                TimeLimitedOperation.ThrowIfExpired(token, "saving the project", "Nothing was saved.");
                saved = true;
                return new ToolResult { Ok = true };
            }, Short, Long);

            Assert.False(saved);
            Assert.False(result.Ok);
            Assert.Equal(1, result.ExitCode);
            DiagnosticIssue issue = Assert.Single(result.Diagnostics);
            Assert.Equal(TimeLimitedOperation.TimeoutCode, issue.Code);
            Assert.Contains("Nothing was saved.", issue.Message);
        }

        [Fact]
        public void Late_Success_Is_A_Success_With_A_Warning()
        {
            ToolResult result = TimeLimitedOperation.Run("apply", token =>
            {
                token.WaitHandle.WaitOne();
                return new ToolResult { Ok = true };
            }, Short, Long);

            Assert.True(result.Ok);
            Assert.Equal(DiagnosticSeverity.Warning, Assert.Single(result.Diagnostics).Severity);
        }

        [Fact]
        public void Operation_That_Does_Not_Answer_Is_Reported_As_Unknown_State()
        {
            using (var release = new ManualResetEventSlim())
            {
                ToolResult result = TimeLimitedOperation.Run("apply", token =>
                {
                    release.Wait();
                    return new ToolResult { Ok = true };
                }, Short, Short);
                release.Set();

                Assert.False(result.Ok);
                Assert.Contains("state of the project is unknown", Assert.Single(result.Diagnostics).Message);
            }
        }

        [Fact]
        public void Failure_Keeps_The_Code_Of_The_Tool()
        {
            Assert.Equal("X_CODE", CodeOf(new ToolException("X_CODE", "m")));
            Assert.Equal("TIA_UNEXPECTED", CodeOf(new InvalidOperationException("m")));
        }

        [Fact]
        public void Compiler_Results_Of_Several_Devices_Are_Added_Up()
        {
            CompilerSummary total = CompilerSummaryMerger.Merge(null, Summary(0, 1), "PLC_1");
            Assert.Equal("Warning", total.State);

            total = CompilerSummaryMerger.Merge(total, Summary(2, 0), "PLC_2");
            total = CompilerSummaryMerger.Merge(total, Summary(0, 3), "HMI_1");
            total = CompilerSummaryMerger.Merge(total, null, "PC_1");

            Assert.Equal("Error", total.State);
            Assert.Equal(2, total.ErrorCount);
            Assert.Equal(4, total.WarningCount);
            Assert.Equal("PLC_1/Main", total.Messages[0].Path);
        }

        [Theory]
        [InlineData("Error", "Warning")] // "Compiling aborted (errors: 0; warnings: 1)"
        [InlineData("Warning", "Error")]
        public void An_Aborted_Compilation_Is_An_Error_Although_Nothing_Was_Counted(string state, string messageState)
        {
            CompilerSummary aborted = Summary(0, 1);
            aborted.State = state;
            aborted.Messages[0].State = messageState;

            CompilerSummary total = CompilerSummaryMerger.Merge(new CompilerSummary { State = "Success" }, aborted, "PLC_1");
            total = CompilerSummaryMerger.Merge(total, Summary(0, 1), "PLC_2");

            Assert.True(total.HasErrors);
            Assert.Equal("Error", total.State);
            Assert.False(Summary(0, 1).HasErrors);
        }

        [Theory]
        [InlineData("LadOb", true, true)]
        [InlineData("XmlOb", true, true)]
        [InlineData("Ob", true, false)]
        [InlineData("Lad", false, true)]
        [InlineData("Scl", false, false)]
        [InlineData(null, false, false)]
        public void Source_Kinds_Are_Classified_Without_Case(string kind, bool isOb, bool isImport)
        {
            Assert.Equal(isOb, SourceKinds.IsOrganizationBlock(kind));
            Assert.Equal(isImport, SourceKinds.IsBlockImport(kind));
        }

        private static string CodeOf(Exception failure) =>
            Assert.Single(TimeLimitedOperation.Run("x", token => throw failure, Long, Long).Diagnostics).Code;

        private static CompilerSummary Summary(int errors, int warnings)
        {
            var summary = new CompilerSummary { ErrorCount = errors, WarningCount = warnings };
            summary.Messages.Add(new CompilerMessageItem { Path = "Main" });
            return summary;
        }
    }
}
