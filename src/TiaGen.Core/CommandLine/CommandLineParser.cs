using System;
using System.Collections.Generic;
using System.Linq;
using TiaGen.Core.Json;
using TiaGen.Core.Localization;
using TiaGen.Core.Resources;

namespace TiaGen.Core.CommandLine
{
    /// <summary>
    /// Matches the arguments against the command catalog and rejects everything it does not know.
    /// </summary>
    /// <remarks>
    /// [WARNINGS AND CONSEQUENCES] A mistyped "--dry-rn" must stop the command: ignoring it would write to the PLC project.
    /// </remarks>
    public static class CommandLineParser
    {
        public static ParsedCommand Parse(IReadOnlyList<string> args, IReadOnlyList<CommandSpec> commands)
        {
            CommandSpec spec = FindCommand(args, commands, out int next);
            var positionals = new List<string>();
            var values = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

            for (int i = next; i < args.Count; i++)
            {
                string arg = args[i];
                OptionSpec option = spec.FindOption(arg);
                if (option == null)
                {
                    if (arg.StartsWith("-", StringComparison.Ordinal)) throw UnknownOption(arg, spec);
                    positionals.Add(arg);
                    continue;
                }

                if (!values.TryGetValue(option.Name, out List<string> given))
                    values[option.Name] = given = new List<string>();
                else if (!option.IsRepeatable)
                    throw Mistake(CoreText.Cli_OptionRepeated, option.Name);

                if (!option.TakesValue) continue;
                if (i + 1 >= args.Count || LooksLikeOption(args[i + 1], spec))
                    throw Mistake(CoreText.Cli_OptionNeedsValue, arg);
                given.Add(args[++i]);
            }

            if (positionals.Count < spec.MinPositionals)
                throw Mistake(CoreText.Cli_MissingArgument, spec.Usage);
            if (positionals.Count > spec.MaxPositionals)
                throw Mistake(CoreText.Cli_UnexpectedArgument, positionals[spec.MaxPositionals], spec.Usage);

            return new ParsedCommand(spec, positionals, values);
        }

        private static CommandSpec FindCommand(IReadOnlyList<string> args, IReadOnlyList<CommandSpec> commands, out int next)
        {
            if (args.Count >= 2)
            {
                next = 2;
                CommandSpec twoWords = Find(commands, args[0] + " " + args[1]);
                if (twoWords != null) return twoWords;
            }

            next = 1;
            CommandSpec oneWord = args.Count == 0 ? null : Find(commands, args[0]);
            if (oneWord != null) return oneWord;

            string first = args.Count == 0 ? string.Empty : args[0];
            List<string> subcommands = commands
                .Where(c => c.Name.StartsWith(first + " ", StringComparison.OrdinalIgnoreCase))
                .Select(c => c.Name).ToList();
            if (subcommands.Count > 0)
                throw Mistake(CoreText.Cli_NeedsSubcommand, first, string.Join(", ", subcommands));

            string suggestion = TextSuggestion.FindClosest(first, commands.Select(c => c.Name));
            throw suggestion == null
                ? Mistake(CoreText.Cli_UnknownCommand, first)
                : Mistake(CoreText.Cli_UnknownCommandSuggestion, first, suggestion);
        }

        private static CommandSpec Find(IReadOnlyList<CommandSpec> commands, string name) =>
            commands.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));

        // [ERROR HANDLING AND EDGE CASES] "-5" is a value; "--save" or a known "-o" means that the value was forgotten.
        private static bool LooksLikeOption(string arg, CommandSpec spec) =>
            arg.StartsWith("--", StringComparison.Ordinal) || spec.FindOption(arg) != null;

        private static CommandLineException UnknownOption(string arg, CommandSpec spec)
        {
            string suggestion = TextSuggestion.FindClosest(arg, spec.OptionNames);
            return suggestion == null
                ? Mistake(CoreText.Cli_UnknownOption, arg, spec.Name, spec.Usage)
                : Mistake(CoreText.Cli_UnknownOptionSuggestion, arg, spec.Name, spec.Usage, suggestion);
        }

        private static CommandLineException Mistake(string text, params object[] values) =>
            new CommandLineException(TextFormat.Format(text, values));
    }
}
