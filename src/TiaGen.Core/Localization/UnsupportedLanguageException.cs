using System;

namespace TiaGen.Core.Localization
{
    /// <summary>The requested language is not one of <see cref="UiLanguage.Supported"/>.</summary>
    public sealed class UnsupportedLanguageException : Exception
    {
        public UnsupportedLanguageException(string requested, string message) : base(message)
        {
            Requested = requested;
        }

        /// <summary>The rejected value as typed by the user.</summary>
        public string Requested { get; }
    }
}
