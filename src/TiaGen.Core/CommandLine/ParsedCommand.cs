using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace TiaGen.Core.CommandLine
{
    /// <summary>A command line that matches its <see cref="CommandSpec"/>.</summary>
    public sealed class ParsedCommand
    {
        private readonly Dictionary<string, List<string>> _values;

        internal ParsedCommand(CommandSpec spec, List<string> positionals, Dictionary<string, List<string>> values)
        {
            Spec = spec;
            Positionals = positionals;
            _values = values;
        }

        public CommandSpec Spec { get; }

        public string Name => Spec.Name;

        public IReadOnlyList<string> Positionals { get; }

        public string Positional(int index) => index < Positionals.Count ? Positionals[index] : null;

        public bool Has(string option) => _values.ContainsKey(Known(option));

        public string Get(string option) => _values.TryGetValue(Known(option), out List<string> values) ? values[0] : null;

        public List<string> GetAll(string option) =>
            _values.TryGetValue(Known(option), out List<string> values) ? values.ToList() : new List<string>();

        public int? GetInt32(string option, int minimum, int maximum)
        {
            string text = Get(option);
            if (text == null) return null;
            if (!int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int number) ||
                number < minimum || number > maximum)
                throw new CommandLineException($"Option '{option}' needs a whole number from {minimum} to {maximum}, not '{text}'.");
            return number;
        }

        public T GetChoice<T>(string option, T defaultValue) where T : struct
        {
            string text = Get(option);
            if (text == null) return defaultValue;

            // Enum.TryParse would also accept "7".
            string name = Enum.GetNames(typeof(T)).FirstOrDefault(n => string.Equals(n, text, StringComparison.OrdinalIgnoreCase));
            if (name == null)
                throw new CommandLineException(
                    $"Invalid value '{text}' for option '{option}'. Allowed: {string.Join(", ", Enum.GetNames(typeof(T)))}.");
            return (T)Enum.Parse(typeof(T), name);
        }

        // Asking for an option that is not in the catalog would always answer "not given".
        private string Known(string option) =>
            Spec.FindOption(option)?.Name
            ?? throw new InvalidOperationException($"Option '{option}' is not declared for command '{Spec.Name}'.");
    }
}
