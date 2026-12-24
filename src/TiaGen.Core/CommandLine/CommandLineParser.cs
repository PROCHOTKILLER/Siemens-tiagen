using System;
using System.Collections.Generic;
using System.Linq;
using TiaGen.Core.Json;

namespace TiaGen.Core.CommandLine
{
    /// <summary>
    /// Matches the arguments against the command catalog and rejects everything it does not know.
    /// </summary>
    /// <remarks>
    /// A mistyped "--dry-rn" must stop the command: ignoring it would write to the PLC project.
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
                    throw new CommandLineException($"Option '{option.Name}' is given more than once.");

                if (!option.TakesValue) continue;
                if (i + 1 >= args.Count || LooksLikeOption(args[i + 1], spec))
                    throw new CommandLineException($"Option '{arg}' needs a value.");
                given.Add(args[++i]);
            }

            if (positionals.Count < spec.MinPositionals)
                throw new CommandLineException($"Missing argument. Usage: {spec.Usage}");
            if (positionals.Count > spec.MaxPositionals)
                throw new CommandLineException(
                    $"Unexpected argument '{positionals[spec.MaxPositionals]}'. Wrap a path that contains spaces in quotes. Usage: {spec.Usage}");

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
                throw new CommandLineException($"Command '{first}' needs a subcommand: {string.Join(", ", subcommands)}.");

            string suggestion = TextSuggestion.FindClosest(first, commands.Select(c => c.Name));
            throw new CommandLineException(
                $"Unknown command '{first}'" + (suggestion == null ? "." : $", did you mean '{suggestion}'?") +
                " Run 'tiagen --help'.");
        }

        private static CommandSpec Find(IReadOnlyList<CommandSpec> commands, string name) =>
            commands.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));

        // "-5" is a value; "--save" or a known "-o" means that the value was forgotten.
        private static bool LooksLikeOption(string arg, CommandSpec spec) =>
            arg.StartsWith("--", StringComparison.Ordinal) || spec.FindOption(arg) != null;

        private static CommandLineException UnknownOption(string arg, CommandSpec spec)
        {
            string suggestion = TextSuggestion.FindClosest(arg, spec.OptionNames);
            return new CommandLineException(
                $"Unknown option '{arg}' for command '{spec.Name}'" +
                (suggestion == null ? "." : $", did you mean '{suggestion}'?") + $" Usage: {spec.Usage}");
        }
    }
}
