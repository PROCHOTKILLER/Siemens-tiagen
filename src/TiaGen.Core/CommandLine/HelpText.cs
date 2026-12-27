using System.Collections.Generic;
using System.Text;
using TiaGen.Core.Localization;
using TiaGen.Core.Resources;

namespace TiaGen.Core.CommandLine
{
    /// <summary>Builds "tiagen --help" from the command catalog, so the help cannot miss an option.</summary>
    public static class HelpText
    {
        private const int LineWidth = 110;

        public static string Render(string version)
        {
            var text = new StringBuilder();
            text.AppendLine(TextFormat.Format(CoreText.Help_Title, version));
            text.AppendLine(CoreText.Help_Commands);
            text.AppendLine("  tiagen --version | -v");
            foreach (CommandSpec command in CommandCatalog.Commands)
                AppendWrapped(text, command.Usage);
            text.AppendLine(CoreText.Help_CommonOptions);
            text.AppendLine(CoreText.Help_Language);
            text.AppendLine(CoreText.Help_ExitCodes);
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

        // [ERROR HANDLING AND EDGE CASES] "[--backup <path.zap> | --no-backup]" stays on one line.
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
