using System.Collections.Generic;

namespace TiaGen.Core.Manifest
{
    public sealed class LanguageOptions
    {
        public List<string> Active { get; set; } = new List<string> { "en-US" };
        public string Editing { get; set; } = "en-US";
        public string Reference { get; set; } = "en-US";
    }
}
