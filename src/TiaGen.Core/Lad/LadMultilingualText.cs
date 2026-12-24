using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace TiaGen.Core.Lad
{
    internal static class LadMultilingualText
    {
        public static XElement Build(
            string compositionName,
            Dictionary<string, string> texts,
            List<string> defaultLangs,
            Func<string> allocId)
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
                        new XElement("Text", val))));
            }

            return new XElement("MultilingualText",
                new XAttribute("ID", allocId()),
                new XAttribute("CompositionName", compositionName),
                items);
        }
    }
}
