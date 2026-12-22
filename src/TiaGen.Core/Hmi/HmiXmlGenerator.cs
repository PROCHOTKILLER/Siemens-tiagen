using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using TiaGen.Core.Manifest;

namespace TiaGen.Core.Hmi
{
    /// <summary>
    /// Compiles declarative HmiTagTableSpec definitions into Siemens TIA Portal V17
    /// SimaticML XML (Hmi.Tag.TagTable / Hmi.Tag.Tag) for WinCC Comfort/Advanced import.
    /// </summary>
    public static class HmiXmlGenerator
    {
        public static string GenerateTagTableXml(
            HmiTagTableSpec table,
            int tiaMajorVersion = 17,
            IEnumerable<string> languages = null)
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (string.IsNullOrWhiteSpace(table.Name))
                throw new ArgumentException("HMI tag table name is required.", nameof(table));

            var langs = (languages ?? new[] { "en-US", "pl-PL" })
                .Where(l => !string.IsNullOrWhiteSpace(l))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (langs.Count == 0) langs.Add("en-US");

            int nextId = 0;
            Func<string> allocId = () => (nextId++).ToString("X", CultureInfo.InvariantCulture);

            string tableId = allocId(); // "0"
            var objList = new XElement("ObjectList");

            foreach (var tag in table.Tags ?? new List<HmiTagSpec>())
            {
                string tagId = allocId();
                bool isExternal = !string.IsNullOrWhiteSpace(tag.Connection);
                string dataType = string.IsNullOrWhiteSpace(tag.DataType) ? "Bool" : tag.DataType.Trim();
                string triggerMode = MapAcquisitionTriggerMode(tag.AcquisitionMode);

                var attrList = new XElement("AttributeList");
                attrList.Add(new XElement("AcquisitionTriggerMode", triggerMode));

                if (isExternal)
                {
                    bool hasAbsolute = string.IsNullOrWhiteSpace(tag.PlcTag) && !string.IsNullOrWhiteSpace(tag.Address);
                    attrList.Add(new XElement("AddressAccessMode", hasAbsolute ? "Absolute" : "Symbolic"));
                    if (hasAbsolute)
                    {
                        attrList.Add(new XElement("LogicalAddress", tag.Address.Trim()));
                    }
                }

                int? length = ResolveTagByteLength(dataType, tag.Length);
                if (length.HasValue)
                {
                    attrList.Add(new XElement("Length", length.Value.ToString(CultureInfo.InvariantCulture)));
                }

                attrList.Add(new XElement("Name", tag.Name));

                if (!string.IsNullOrWhiteSpace(tag.StartValue))
                {
                    attrList.Add(new XElement("StartValue", tag.StartValue));
                }

                var linkList = new XElement("LinkList");
                string acqCycle = string.IsNullOrWhiteSpace(tag.AcquisitionCycle) ? "1 s" : tag.AcquisitionCycle.Trim();
                linkList.Add(new XElement("AcquisitionCycle",
                    new XAttribute("TargetID", "@OpenLink"),
                    new XElement("Name", acqCycle)));

                if (isExternal)
                {
                    linkList.Add(new XElement("Connection",
                        new XAttribute("TargetID", "@OpenLink"),
                        new XElement("Name", tag.Connection.Trim())));

                    if (!string.IsNullOrWhiteSpace(tag.PlcTag))
                    {
                        linkList.Add(new XElement("ControllerTag",
                            new XAttribute("TargetID", "@OpenLink"),
                            new XElement("Name", tag.PlcTag.Trim())));
                    }
                }

                linkList.Add(new XElement("DataType",
                    new XAttribute("TargetID", "@OpenLink"),
                    new XElement("Name", dataType)));

                linkList.Add(new XElement("HmiDataType",
                    new XAttribute("TargetID", "@OpenLink"),
                    new XElement("Name", dataType)));

                var tagEl = new XElement("Hmi.Tag.Tag",
                    new XAttribute("ID", tagId),
                    new XAttribute("CompositionName", "Tags"),
                    attrList,
                    linkList);

                if (tag.Comment != null && tag.Comment.Count > 0)
                {
                    tagEl.Add(new XElement("ObjectList",
                        BuildMultilingualText("Comment", tag.Comment, langs, allocId)));
                }

                objList.Add(tagEl);
            }

            var tableEl = new XElement("Hmi.Tag.TagTable",
                new XAttribute("ID", tableId),
                new XElement("AttributeList",
                    new XElement("Name", table.Name)),
                objList);

            var doc = new XDocument(
                new XDeclaration("1.0", "utf-8", null),
                new XElement("Document",
                    new XElement("Engineering", new XAttribute("version", $"V{tiaMajorVersion}")),
                    tableEl));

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


        public static string GenerateTextListXml(
            HmiTextListSpec list,
            int tiaMajorVersion = 17,
            IEnumerable<string> languages = null)
        {
            if (list == null) throw new ArgumentNullException(nameof(list));
            if (string.IsNullOrWhiteSpace(list.Name))
                throw new ArgumentException("HMI text list name is required.", nameof(list));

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

        public static string GenerateScreenXml(
            HmiScreenSpec screen,
            int tiaMajorVersion = 17,
            IEnumerable<string> languages = null)
        {
            if (screen == null) throw new ArgumentNullException(nameof(screen));
            if (string.IsNullOrWhiteSpace(screen.Name))
                throw new ArgumentException("HMI screen name is required.", nameof(screen));

            var langs = NormalizeLanguages(languages);
            int nextId = 0;
            Func<string> allocId = () => (nextId++).ToString("X", CultureInfo.InvariantCulture);

            string screenId = allocId(); // "0"
            int width = screen.Width > 0 ? screen.Width : 800;
            int height = screen.Height > 0 ? screen.Height : 480;
            string backColor = string.IsNullOrWhiteSpace(screen.BackColor) ? "182, 182, 182" : screen.BackColor.Trim();

            var screenAttrs = new XElement("AttributeList",
                new XElement("ActiveLayer", "0"),
                new XElement("BackColor", backColor),
                new XElement("Height", height.ToString(CultureInfo.InvariantCulture)),
                new XElement("Name", screen.Name));

            if (screen.Number.HasValue && screen.Number.Value > 0)
            {
                screenAttrs.Add(new XElement("Number", screen.Number.Value.ToString(CultureInfo.InvariantCulture)));
            }

            screenAttrs.Add(new XElement("Width", width.ToString(CultureInfo.InvariantCulture)));

            string layerId = allocId(); // "1"
            var layerItems = new XElement("ObjectList");
            int itemIdx = 0;

            foreach (var item in screen.Items ?? new List<HmiScreenItemSpec>())
            {
                itemIdx++;
                string kind = string.IsNullOrWhiteSpace(item.Kind) ? "TextField" : item.Kind.Trim();
                string objName = string.IsNullOrWhiteSpace(item.Name) ? $"{kind}_{itemIdx}" : item.Name.Trim();
                int itemW = item.Width > 0 ? item.Width : 200;
                int itemH = item.Height > 0 ? item.Height : 32;

                if (string.Equals(kind, "Rectangle", StringComparison.OrdinalIgnoreCase))
                {
                    string rectId = allocId();
                    string fill = string.IsNullOrWhiteSpace(item.BackColor) ? "0, 0, 128" : item.BackColor.Trim();
                    layerItems.Add(new XElement("Hmi.Screen.Rectangle",
                        new XAttribute("ID", rectId),
                        new XAttribute("CompositionName", "ScreenItems"),
                        new XElement("AttributeList",
                            new XElement("BackColor", fill),
                            new XElement("BackFillStyle", "Solid"),
                            new XElement("BorderWidth", "1"),
                            new XElement("Height", itemH.ToString(CultureInfo.InvariantCulture)),
                            new XElement("Left", item.Left.ToString(CultureInfo.InvariantCulture)),
                            new XElement("ObjectName", objName),
                            new XElement("Top", item.Top.ToString(CultureInfo.InvariantCulture)),
                            new XElement("UseDesignColorSchema", "false"),
                            new XElement("Width", itemW.ToString(CultureInfo.InvariantCulture)))));
                }
                else
                {
                    string tfId = allocId();
                    bool hasBack = !string.IsNullOrWhiteSpace(item.BackColor);
                    string fore = string.IsNullOrWhiteSpace(item.ForeColor) ? "0, 0, 0" : item.ForeColor.Trim();

                    var tfAttrs = new XElement("AttributeList",
                        new XElement("BackColor", hasBack ? item.BackColor.Trim() : "255, 255, 255"),
                        new XElement("BackFillStyle", hasBack ? "Solid" : "Transparent"),
                        new XElement("BorderWidth", "0"),
                        new XElement("ForeColor", fore),
                        new XElement("Height", itemH.ToString(CultureInfo.InvariantCulture)),
                        new XElement("Left", item.Left.ToString(CultureInfo.InvariantCulture)),
                        new XElement("ObjectName", objName),
                        new XElement("Top", item.Top.ToString(CultureInfo.InvariantCulture)),
                        new XElement("UseDesignColorSchema", "false"),
                        new XElement("Width", itemW.ToString(CultureInfo.InvariantCulture)));

                    var tfObjs = new XElement("ObjectList");
                    if (item.FontSize.HasValue || !string.IsNullOrWhiteSpace(item.FontStyle))
                    {
                        int fSize = item.FontSize.HasValue && item.FontSize.Value > 0 ? item.FontSize.Value : 15;
                        string fStyle = string.IsNullOrWhiteSpace(item.FontStyle) ? "Regular" : item.FontStyle.Trim();
                        var fontItems = new XElement("ObjectList");
                        foreach (string lang in langs)
                        {
                            fontItems.Add(new XElement("Hmi.Globalization.FontItem",
                                new XAttribute("ID", allocId()),
                                new XAttribute("CompositionName", "Items"),
                                new XElement("AttributeList",
                                    new XElement("Culture", lang),
                                    new XElement("FontFamily", "Tahoma"),
                                    new XElement("FontSize", fSize.ToString(CultureInfo.InvariantCulture)),
                                    new XElement("FontStyle", fStyle))));
                        }

                        tfObjs.Add(new XElement("Hmi.Globalization.MultiLingualFont",
                            new XAttribute("ID", allocId()),
                            new XAttribute("CompositionName", "Font"),
                            fontItems));
                    }

                    tfObjs.Add(BuildMultilingualText("Text", item.Text, langs, allocId, wrapXhtmlParagraph: true));

                    layerItems.Add(new XElement("Hmi.Screen.TextField",
                        new XAttribute("ID", tfId),
                        new XAttribute("CompositionName", "ScreenItems"),
                        tfAttrs,
                        tfObjs));
                }
            }

            var layerEl = new XElement("Hmi.Screen.ScreenLayer",
                new XAttribute("ID", layerId),
                new XAttribute("CompositionName", "Layers"),
                new XElement("AttributeList",
                    new XElement("Index", "0"),
                    new XElement("Name", string.Empty),
                    new XElement("VisibleES", "true")));

            if (layerItems.HasElements)
            {
                layerEl.Add(layerItems);
            }

            var screenEl = new XElement("Hmi.Screen.Screen",
                new XAttribute("ID", screenId),
                screenAttrs,
                new XElement("ObjectList", layerEl));

            return SerializeDocument(screenEl, tiaMajorVersion);
        }

        private static List<string> NormalizeLanguages(IEnumerable<string> languages)
        {
            var langs = (languages ?? new[] { "en-US", "pl-PL" })
                .Where(l => !string.IsNullOrWhiteSpace(l))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (langs.Count == 0) langs.Add("en-US");
            return langs;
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

        private static string SerializeDocument(XElement rootObject, int tiaMajorVersion)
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

        private static string MapAcquisitionTriggerMode(string mode)
        {
            if (string.IsNullOrWhiteSpace(mode)) return "Visible";
            switch (mode.Trim().ToLowerInvariant())
            {
                case "cycliccontinuous":
                case "continuous":
                    return "Continuous";
                case "ondemand":
                    return "OnDemand";
                case "cycliconuse":
                case "visible":
                default:
                    return "Visible";
            }
        }

        private static int? ResolveTagByteLength(string dataType, int? explicitLength)
        {
            if (explicitLength.HasValue && explicitLength.Value > 0)
                return explicitLength.Value;

            if (string.IsNullOrWhiteSpace(dataType))
                return null;

            switch (dataType.Trim().ToLowerInvariant())
            {
                case "bool":
                case "byte":
                case "sint":
                case "usint":
                case "char":
                    return 1;
                case "int":
                case "uint":
                case "word":
                case "wchar":
                    return 2;
                case "dint":
                case "udint":
                case "dword":
                case "real":
                case "time":
                    return 4;
                case "lint":
                case "ulint":
                case "lword":
                case "lreal":
                    return 8;
                case "string":
                case "wstring":
                    return 10;
                default:
                    return null;
            }
        }

        private static XElement BuildMultilingualText(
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
