using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml.Linq;
using TiaGen.Core.Manifest;
using TiaGen.Core.Resources;
using static TiaGen.Core.Hmi.HmiDocument;
using static TiaGen.Core.Hmi.HmiTextElements;

namespace TiaGen.Core.Hmi
{
    /// <summary>Writes a Hmi.TextGraphicList.TextList document.</summary>
    internal static class HmiTextListWriter
    {
        public static string Write(
            HmiTextListSpec list,
            int tiaMajorVersion,
            IEnumerable<string> languages)
        {
            if (list == null) throw new ArgumentNullException(nameof(list));
            if (string.IsNullOrWhiteSpace(list.Name))
                throw new ArgumentException(CoreText.Hmi_TextListNameRequired, nameof(list));

            var langs = NormalizeLanguages(languages);
            int nextId = 0;
            Func<string> allocId = () => (nextId++).ToString("X", CultureInfo.InvariantCulture);

            string listId = allocId(); // "0"
            string listRange = NormalizeListRange(list.ListRange);

            var objList = new XElement("ObjectList");
            if (list.Comment != null && list.Comment.Count > 0)
            {
                objList.Add(BuildMultilingualText("Comment", list.Comment, langs, allocId, wrapXhtmlParagraph: false));
            }

            foreach (var entry in list.Entries ?? new List<HmiTextListEntrySpec>())
            {
                int fromVal = entry.From;
                int toVal = entry.To ?? entry.From;
                string entryType = fromVal == toVal ? "SingleValue" : "Range";

                string entryId = allocId();
                var entryAttrs = new XElement("AttributeList",
                    new XElement("DefaultEntry", entry.DefaultEntry ? "true" : "false"),
                    new XElement("EntryType", entryType),
                    new XElement("From", fromVal.ToString(CultureInfo.InvariantCulture)),
                    new XElement("To", toVal.ToString(CultureInfo.InvariantCulture)));

                var entryObjs = new XElement("ObjectList",
                    BuildMultilingualText("Text", entry.Text, langs, allocId, wrapXhtmlParagraph: true));

                objList.Add(new XElement("Hmi.TextGraphicList.TextListEntry",
                    new XAttribute("ID", entryId),
                    new XAttribute("CompositionName", "Entries"),
                    entryAttrs,
                    entryObjs));
            }

            var listEl = new XElement("Hmi.TextGraphicList.TextList",
                new XAttribute("ID", listId),
                new XElement("AttributeList",
                    new XElement("ListRange", listRange),
                    new XElement("Name", list.Name)),
                objList);

            return SerializeDocument(listEl, tiaMajorVersion);
        }

        private static string NormalizeListRange(string range)
        {
            if (string.IsNullOrWhiteSpace(range)) return "Decimal";
            switch (range.Trim().ToLowerInvariant())
            {
                case "binary": return "Binary";
                case "bitnumber": return "BitNumber";
                default: return "Decimal";
            }
        }
    }
}
