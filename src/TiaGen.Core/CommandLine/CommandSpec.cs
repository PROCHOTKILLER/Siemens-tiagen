using System;
using System.Collections.Generic;
using System.Linq;

namespace TiaGen.Core.CommandLine
{
    /// <summary>Syntax of one command: number of positional arguments and every option it understands.</summary>
    public sealed class CommandSpec
    {
        private readonly Dictionary<string, OptionSpec> _options;

        public CommandSpec(string name, string usage, int minPositionals, int maxPositionals, params OptionSpec[] options)
        {
            Name = name;
            Usage = usage;
            MinPositionals = minPositionals;
            MaxPositionals = maxPositionals;
            _options = options
                .SelectMany(o => o.Names.Select(n => new { Name = n, Option = o }))
                .ToDictionary(x => x.Name, x => x.Option, StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>One word, or two for commands with a subcommand ("cax import").</summary>
        public string Name { get; }

        public string Usage { get; }

        public int MinPositionals { get; }

        public int MaxPositionals { get; }

        public IEnumerable<string> OptionNames => _options.Keys;

        public OptionSpec FindOption(string name) => _options.TryGetValue(name, out OptionSpec option) ? option : null;
    }
}
