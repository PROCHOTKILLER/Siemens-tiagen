using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;

namespace TiaGen.Core.Hmi
{
    /// <summary>MultilingualText and MultiLingualFont elements.</summary>
    internal static class HmiTextElements
    {
        public static XElement BuildMultiLingualFont(
            string compositionName,
            string fontFamily,
            int fontSize,
            string fontStyle,
            List<string> langs,
            Func<string> allocId)
        {
            string family = string.IsNullOrWhiteSpace(fontFamily) ? "Tahoma" : fontFamily.Trim();
            int size = fontSize > 0 ? fontSize : 15;
            string style = string.IsNullOrWhiteSpace(fontStyle) ? "Regular" : fontStyle.Trim();

            var fontItems = new XElement("ObjectList");
            foreach (string lang in langs)
            {
                fontItems.Add(new XElement("Hmi.Globalization.FontItem",
                    new XAttribute("ID", allocId()),
                    new XAttribute("CompositionName", "Items"),
                    new XElement("AttributeList",
                        new XElement("Culture", lang),
                        new XElement("FontFamily", family),
                        new XElement("FontSize", size.ToString(CultureInfo.InvariantCulture)),
                        new XElement("FontStyle", style))));
            }

            return new XElement("Hmi.Globalization.MultiLingualFont",
                new XAttribute("ID", allocId()),
                new XAttribute("CompositionName", compositionName),
                fontItems);
        }

        public static XElement BuildMultilingualText(
            string compositionName,
            Dictionary<string, string> texts,
            List<string> defaultLangs,
            Func<string> allocId,
            bool wrapXhtmlParagraph = false)
        {
            var items = new XElement("ObjectList");
            var effectiveLangs = new List<string>(defaultLangs);
            if (texts != null)
            {
                foreach (string k in texts.Keys)
                {
                    if (!effectiveLangs.Contains(k, StringComparer.OrdinalIgnoreCase))
                        effectiveLangs.Add(k);
                }
            }

            foreach (string lang in effectiveLangs)
            {
                string val = string.Empty;
                if (texts != null)
                {
                    foreach (var kv in texts)
                    {
                        if (string.Equals(kv.Key, lang, StringComparison.OrdinalIgnoreCase))
                        {
                            val = kv.Value ?? string.Empty;
                            break;
                        }
                    }
                }

                items.Add(new XElement("MultilingualTextItem",
                    new XAttribute("ID", allocId()),
                    new XAttribute("CompositionName", "Items"),
                    new XElement("AttributeList",
                        new XElement("Culture", lang),
                        wrapXhtmlParagraph && !string.IsNullOrEmpty(val) ? new XElement("Text", new XElement("body", new XElement("p", val))) : new XElement("Text", val))));
            }

            return new XElement("MultilingualText",
                new XAttribute("ID", allocId()),
                new XAttribute("CompositionName", compositionName),
                items);
        }
    }
}
