using System.Collections.Generic;
using System.Text;

namespace TiaGen.Core.CommandLine
{
    /// <summary>Builds "tiagen --help" from the command catalog, so the help cannot miss an option.</summary>
    public static class HelpText
    {
        private const int LineWidth = 110;

        public static string Render(string version)
        {
            var text = new StringBuilder();
            text.AppendLine($"tiagen v{version} - TIA Portal V17-V20 Project Generator, Incremental Patcher, AI Exporter & MCP Server");
            text.AppendLine("Commands:");
            text.AppendLine("  tiagen --version | -v");
            foreach (CommandSpec command in CommandCatalog.Commands)
                AppendWrapped(text, command.Usage);
            text.AppendLine("Every command also accepts --tia 17..20 and --tia-api-dir <dir>.");
            text.AppendLine("Exit codes: 0=OK, 1=Error/Guard/Timeout, 2=TIA Compiler Error, 3=Diff Found (--exit-code)");
            return text.ToString();
        }

        private static void AppendWrapped(StringBuilder text, string usage)
        {
            var line = new StringBuilder("  ");
            foreach (string part in SplitOutsideBrackets(usage))
            {
                if (line.Length + part.Length > LineWidth)
                {
                    text.AppendLine(line.ToString().TrimEnd());
                    line.Clear().Append("        ");
                }
                line.Append(part).Append(' ');
            }
            text.AppendLine(line.ToString().TrimEnd());
        }

        // "[--backup <path.zap> | --no-backup]" stays on one line.
        private static IEnumerable<string> SplitOutsideBrackets(string usage)
        {
            int depth = 0;
            int start = 0;
            for (int i = 0; i < usage.Length; i++)
            {
                if (usage[i] == '[' || usage[i] == '<') depth++;
                else if (usage[i] == ']' || usage[i] == '>') depth--;
                else if (usage[i] == ' ' && depth == 0)
                {
                    yield return usage.Substring(start, i - start);
                    start = i + 1;
                }
            }
            yield return usage.Substring(start);
        }
    }
}
