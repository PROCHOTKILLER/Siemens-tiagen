using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace TiaGen.Core.Tests
{
    /// <summary>Guards the translations: every language has the same keys and placeholders as the English text.</summary>
    public sealed class ResourceParityTests
    {
        private static readonly Regex PlaceholderPattern = new Regex(@"\{(\d+)[^}]*\}");

        // Doubled braces are literal text for string.Format.
        private static readonly Regex EscapedBrace = new Regex(@"\{\{|\}\}");

        [Theory]
        [InlineData("CoreText", "de")]
        [InlineData("CoreText", "pl")]
        [InlineData("OpennessText", "de")]
        [InlineData("OpennessText", "pl")]
        [InlineData("CliText", "de")]
        [InlineData("CliText", "pl")]
        public void Translation_Has_The_Same_Keys_And_Placeholders_As_English(string name, string language)
        {
            Dictionary<string, string> english = Load(name + ".resx");
            Dictionary<string, string> translated = Load(name + "." + language + ".resx");

            Assert.Equal(english.Keys.OrderBy(k => k, StringComparer.Ordinal), translated.Keys.OrderBy(k => k, StringComparer.Ordinal));
            foreach (string key in english.Keys)
            {
                Assert.False(string.IsNullOrWhiteSpace(english[key]), $"'{key}' is empty in {name}.resx.");
                Assert.False(string.IsNullOrWhiteSpace(translated[key]), $"'{key}' is empty in {name}.{language}.resx.");
                Assert.True(
                    Placeholders(english[key]).SequenceEqual(Placeholders(translated[key])),
                    $"The placeholders of '{key}' differ between en and {language}.");
            }
        }

        [Theory]
        [InlineData("CoreText")]
        [InlineData("OpennessText")]
        [InlineData("CliText")]
        public void Every_Text_Is_Used_In_The_Code(string name)
        {
            string code = string.Concat(Directory
                .GetFiles(Path.Combine(RepositoryFiles.Root, "src"), "*.cs", SearchOption.AllDirectories)
                .Where(file => !file.Split(Path.DirectorySeparatorChar).Contains("obj"))
                .Select(File.ReadAllText));

            string[] unused = Load(name + ".resx").Keys
                .Where(key => !Regex.IsMatch(code, $@"\b{name}\.{key}\b"))
                .ToArray();
            Assert.Empty(unused);
        }

        private static int[] Placeholders(string value) =>
            PlaceholderPattern.Matches(EscapedBrace.Replace(value, string.Empty))
                .Select(match => int.Parse(match.Groups[1].Value))
                .Distinct().OrderBy(number => number).ToArray();

        // ToDictionary also fails on a key that is given twice.
        private static Dictionary<string, string> Load(string fileName) =>
            XDocument.Load(Path.Combine(RepositoryFiles.Root, "src", "TiaGen.Core", "Resources", fileName)).Root
                .Elements("data")
                .ToDictionary(data => (string)data.Attribute("name"), data => (string)data.Element("value") ?? string.Empty);
    }
}
