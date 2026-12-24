using System.Collections.Generic;

namespace TiaGen.Core.CommandLine
{
    /// <summary>One option of a command: a switch, or an option followed by a value.</summary>
    public sealed class OptionSpec
    {
        private OptionSpec(bool takesValue, bool isRepeatable, string name, string[] aliases)
        {
            var names = new List<string> { name };
            names.AddRange(aliases);
            Names = names;
            TakesValue = takesValue;
            IsRepeatable = isRepeatable;
        }

        /// <summary>The first name is the one used in code and messages.</summary>
        public IReadOnlyList<string> Names { get; }

        public string Name => Names[0];

        public bool TakesValue { get; }

        public bool IsRepeatable { get; }

        public static OptionSpec Switch(string name, params string[] aliases) => new OptionSpec(false, false, name, aliases);

        public static OptionSpec Value(string name, params string[] aliases) => new OptionSpec(true, false, name, aliases);

        public static OptionSpec Values(string name, params string[] aliases) => new OptionSpec(true, true, name, aliases);
    }
}
