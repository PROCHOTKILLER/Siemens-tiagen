using System.Globalization;

namespace TiaGen.Core.Localization
{
    /// <summary>Fills the placeholders of a resource text.</summary>
    public static class TextFormat
    {
        /// <summary>Numbers and dates look the same in every language, so the output stays comparable.</summary>
        public static string Format(string text, params object[] values) =>
            string.Format(CultureInfo.InvariantCulture, text, values);
    }
}
