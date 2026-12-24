using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace TiaGen.Core.Hmi
{
    /// <summary>Document-level helpers: project languages and XML serialization.</summary>
    internal static class HmiDocument
    {
        public static List<string> NormalizeLanguages(IEnumerable<string> languages)
        {
            var langs = (languages ?? new[] { "en-US", "pl-PL" })
                .Where(l => !string.IsNullOrWhiteSpace(l))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (langs.Count == 0) langs.Add("en-US");
            return langs;
        }

        public static string SerializeDocument(XElement rootObject, int tiaMajorVersion)
        {
            var doc = new XDocument(
                new XDeclaration("1.0", "utf-8", null),
                new XElement("Document",
                    new XElement("Engineering", new XAttribute("version", $"V{tiaMajorVersion}")),
                    rootObject));

            var sb = new StringBuilder();
            var settings = new XmlWriterSettings
            {
                Encoding = new UTF8Encoding(false),
                Indent = true,
                IndentChars = "  ",
                NewLineChars = "\n",
                OmitXmlDeclaration = false
            };
            using (var writer = XmlWriter.Create(sb, settings))
            {
                doc.Save(writer);
            }

            return sb.ToString().Replace("encoding=\"utf-16\"", "encoding=\"utf-8\"") + "\n";
        }
    }
}
