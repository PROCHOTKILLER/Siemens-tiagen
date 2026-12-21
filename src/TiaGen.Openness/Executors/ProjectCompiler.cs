using Siemens.Engineering;
using Siemens.Engineering.Compiler;
using TiaGen.Core.Reporting;

namespace TiaGen.Openness.Executors
{
    public static class ProjectCompiler
    {
        public static CompilerSummary Compile(IEngineeringServiceProvider target)
        {
            ICompilable compilable = target.GetService<ICompilable>();
            if (compilable == null)
                return null;

            CompilerResult result = compilable.Compile();
            var summary = new CompilerSummary
            {
                State = result.State.ToString(),
                ErrorCount = result.ErrorCount,
                WarningCount = result.WarningCount
            };

            FlattenMessages(result.Messages, summary);
            return summary;
        }

        private static void FlattenMessages(CompilerResultMessageComposition messages, CompilerSummary summary)
        {
            if (messages == null) return;
            foreach (CompilerResultMessage msg in messages)
            {
                if (!string.IsNullOrWhiteSpace(msg.Description))
                {
                    summary.Messages.Add(new CompilerMessageItem
                    {
                        Path = msg.Path,
                        State = msg.State.ToString(),
                        Description = msg.Description,
                        TimestampLocal = msg.DateTime.ToLocalTime(),
                        ErrorCount = msg.ErrorCount,
                        WarningCount = msg.WarningCount
                    });
                }
                FlattenMessages(msg.Messages, summary);
            }
        }
    }
}
