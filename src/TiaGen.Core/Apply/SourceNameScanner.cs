using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using TiaGen.Core.IO;
using TiaGen.Core.Localization;
using TiaGen.Core.Resources;

namespace TiaGen.Core.Apply
{
    /// <summary>
    /// Finds the blocks and types a source file defines, for the Safety and Know-How protection guards.
    /// </summary>
    /// <remarks>
    /// [WARNINGS AND CONSEQUENCES] The guards can only protect what this class finds, so a file that cannot be read or that defines
    /// nothing recognizable is an error, never an empty result.
    /// </remarks>
    public static class SourceNameScanner
    {
        private const string BlockKeyword = @"\b(?:FUNCTION_BLOCK|FUNCTION|DATA_BLOCK|ORGANIZATION_BLOCK)\s+";
        private const string TypeKeyword = @"\bTYPE\s+";
        private const string Name = @"(?:""(?<name>[^""\r\n]+)""|(?<name>(?:FB|FC|DB|OB|UDT)[ \t]+\d+)\b|(?<name>[\p{L}_][\p{L}\p{Nd}_]*))";

        private static readonly Regex BlockHeader = CreateRegex(BlockKeyword + Name);
        private static readonly Regex TypeHeader = CreateRegex(TypeKeyword + Name);
        private static readonly Regex BlockHeaderAtLineStart = CreateRegex(@"^\s*" + BlockKeyword + Name);
        private static readonly Regex TypeHeaderAtLineStart = CreateRegex(@"^\s*" + TypeKeyword + Name);

        // [ERROR HANDLING AND EDGE CASES] Quoted names are matched first and kept: a name may contain "//" or an apostrophe.
        private static readonly Regex NamesCommentsAndStrings = CreateRegex(
            @"(?<keep>""[^""\r\n]*"")|//[^\r\n]*|\(\*[\s\S]*?\*\)|/\*[\s\S]*?\*/|'(?:\$.|[^'$\r\n])*'");

        /// <exception cref="InvalidDataException">The file is unreadable or defines no block and no type.</exception>
        public static SourceNames Scan(string path)
        {
            SourceNames names = string.Equals(Path.GetExtension(path), ".xml", StringComparison.OrdinalIgnoreCase)
                ? ScanXml(path)
                : ScanText(path);

            string fileName = Path.GetFileName(path);
            if (names.Blocks.Count == 0 && names.Types.Count == 0)
                throw new InvalidDataException(TextFormat.Format(CoreText.Apply_NoDefinitionFound, fileName));
            if (names.Blocks.Concat(names.Types).Any(n => n.IndexOf('\uFFFD') >= 0))
                throw new InvalidDataException(TextFormat.Format(CoreText.Apply_UnreadableName, fileName));
            return names;
        }

        private static SourceNames ScanXml(string path)
        {
            string fileName = Path.GetFileName(path);
            XDocument document;
            try
            {
                document = SafeXml.LoadFile(path);
            }
            catch (XmlException ex)
            {
                throw new InvalidDataException(TextFormat.Format(CoreText.Apply_InvalidXml, fileName, ex.Message), ex);
            }

            var blocks = new List<string>();
            var types = new List<string>();
            foreach (XElement element in document.Root.Elements())
            {
                string kind = element.Name.LocalName;
                bool isType = kind.StartsWith("SW.Types.", StringComparison.OrdinalIgnoreCase);
                bool isBlock = kind.StartsWith("SW.Blocks.", StringComparison.OrdinalIgnoreCase) ||
                               kind.StartsWith("SW.TechnologicalObjects.", StringComparison.OrdinalIgnoreCase);
                if (!isType && !isBlock) continue;

                string name = element.Elements().Where(e => e.Name.LocalName == "AttributeList")
                    .Elements().FirstOrDefault(e => e.Name.LocalName == "Name")?.Value.Trim();
                if (string.IsNullOrEmpty(name))
                    throw new InvalidDataException(TextFormat.Format(CoreText.Apply_ElementWithoutName, fileName, kind));
                (isType ? types : blocks).Add(name);
            }
            return Create(blocks, types);
        }

        private static SourceNames ScanText(string path)
        {
            string text = ReadText(path);
            string code = NamesCommentsAndStrings.Replace(text, m => m.Groups["keep"].Success ? m.Value : " ");

            // [ERROR HANDLING AND EDGE CASES] The raw text is searched as well: an unbalanced comment mark in a free-text TITLE line
            // could otherwise hide a header. A name found only in a comment does no harm.
            return Create(
                FindNames(BlockHeader, code).Concat(FindNames(BlockHeaderAtLineStart, text)),
                FindNames(TypeHeader, code).Concat(FindNames(TypeHeaderAtLineStart, text)));
        }

        private static IEnumerable<string> FindNames(Regex header, string text) =>
            header.Matches(text).Cast<Match>().Select(m => Normalize(m.Groups["name"].Value));

        /// <summary>"FC 10" and "FC10" are the same absolute block address.</summary>
        private static string Normalize(string name) =>
            Regex.IsMatch(name, @"^(?:FB|FC|DB|OB|UDT)[ \t]+\d+$", RegexOptions.IgnoreCase)
                ? Regex.Replace(name, @"[ \t]+", string.Empty).ToUpperInvariant()
                : name.Trim();

        private static string ReadText(string path)
        {
            try
            {
                return File.ReadAllText(path, new UTF8Encoding(false, throwOnInvalidBytes: true));
            }
            catch (DecoderFallbackException)
            {
                // [ERROR HANDLING AND EDGE CASES] Sources exported by older tools use the ANSI code page of the system.
                return File.ReadAllText(path, Encoding.Default);
            }
        }

        private static SourceNames Create(IEnumerable<string> blocks, IEnumerable<string> types) =>
            new SourceNames(
                blocks.Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                types.Distinct(StringComparer.OrdinalIgnoreCase).ToList());

        private static Regex CreateRegex(string pattern) =>
            new Regex(pattern, RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.CultureInvariant);
    }
}
