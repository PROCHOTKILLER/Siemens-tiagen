using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TiaGen.Core.Resources;

namespace TiaGen.Core.Localization
{
    /// <summary>Selects the language of the messages for people: en (default), de or pl.</summary>
    /// <remarks>
    /// [ARCHITECTURE AND ADR] Order: --lang, then TIAGEN_LANG, then the Windows display language, then English.
    /// Only the UI culture changes. CurrentCulture stays as it is and numbers are formatted with the invariant
    /// culture. Commands, options, diagnostic codes, JSON names, exit codes and generated files are never translated.
    /// </remarks>
    public static class UiLanguage
    {
        public const string English = "en";
        public const string German = "de";
        public const string Polish = "pl";

        public const string OptionName = "--lang";
        public const string EnvironmentVariable = "TIAGEN_LANG";

        private static volatile string _activeCode = English;

        /// <summary>Supported codes in display order.</summary>
        public static IReadOnlyList<string> Supported { get; } = new[] { English, German, Polish };

        /// <summary>Language set by <see cref="Apply"/>; the "Language" field of the JSON result.</summary>
        public static string ActiveCode => _activeCode;

        /// <param name="requested">Value of --lang, or null when the option is not given.</param>
        /// <param name="environmentValue">Value of TIAGEN_LANG, or null.</param>
        /// <param name="systemCulture">UI culture of the process at startup.</param>
        /// <exception cref="UnsupportedLanguageException"><paramref name="requested"/> is not a supported code.</exception>
        public static string Resolve(string requested, string environmentValue, CultureInfo systemCulture)
        {
            if (systemCulture == null) throw new ArgumentNullException(nameof(systemCulture));
            if (requested != null)
                return Normalize(requested) ?? throw new UnsupportedLanguageException(requested, DescribeUnsupported(requested));

            // [ERROR HANDLING AND EDGE CASES] A wrong value in the environment must not stop the tool, so it is ignored.
            return Normalize(environmentValue) ?? Normalize(systemCulture.TwoLetterISOLanguageName) ?? English;
        }

        /// <summary>Sets the UI culture of this thread and of all threads started later.</summary>
        public static void Apply(string code)
        {
            string normalized = Normalize(code) ?? throw new ArgumentException(DescribeUnsupported(code), nameof(code));
            CultureInfo culture = CultureInfo.CurrentUICulture;

            // [INTENT AND RATIONALE] A matching regional culture (de-AT, en-GB) is kept, so TIA Openness, which runs
            // in this process, sees the same UI culture as before.
            if (culture.TwoLetterISOLanguageName != normalized)
            {
                try
                {
                    culture = CultureInfo.CreateSpecificCulture(normalized);
                }
                catch (CultureNotFoundException)
                {
                    // [ERROR HANDLING AND EDGE CASES] A host in invariant-globalization mode knows no other cultures.
                    normalized = English;
                    culture = CultureInfo.InvariantCulture;
                }
            }

            CultureInfo.CurrentUICulture = culture;
            CultureInfo.DefaultThreadCurrentUICulture = culture;
            _activeCode = normalized;
        }

        private static string Normalize(string value)
        {
            string trimmed = value?.Trim();
            return Supported.FirstOrDefault(code => string.Equals(code, trimmed, StringComparison.OrdinalIgnoreCase));
        }

        // [INTENT AND RATIONALE] Always English: the message is needed before a valid language is known.
        private static string DescribeUnsupported(string value) => TextFormat.Format(
            CoreText.ResourceManager.GetString(nameof(CoreText.Language_Unsupported), CultureInfo.InvariantCulture),
            value, string.Join(", ", Supported));
    }
}
