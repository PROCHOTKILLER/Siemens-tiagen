using System;
using System.Collections.Generic;
using System.Linq;
using TiaGen.Core.Localization;

namespace TiaGen.Core.CommandLine
{
    /// <summary>Reads --lang before the command line is parsed, so that usage errors follow the language too.</summary>
    public static class LanguageOption
    {
        /// <summary>Value of --lang, or null when it is not given. The parser reports a missing value.</summary>
        public static string FindValue(IReadOnlyList<string> args)
        {
            for (int i = 0; i < args.Count - 1; i++)
            {
                if (IsLanguageOption(args[i]))
                    return args[i + 1].StartsWith("--", StringComparison.Ordinal) ? null : args[i + 1];
            }
            return null;
        }

        /// <summary>
        /// Turns "--lang de doctor" into "doctor --lang de", because the parser expects the command first.
        /// "--lang de" alone becomes an empty command line.
        /// </summary>
        public static string[] MoveBehindCommand(string[] args)
        {
            if (args.Length < 2 || !IsLanguageOption(args[0])) return args;
            return args.Length == 2 ? Array.Empty<string>() : args.Skip(2).Concat(args.Take(2)).ToArray();
        }

        private static bool IsLanguageOption(string arg) =>
            string.Equals(arg, UiLanguage.OptionName, StringComparison.OrdinalIgnoreCase);
    }
}
