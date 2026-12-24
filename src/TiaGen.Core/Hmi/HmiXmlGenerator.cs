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

                bool hasAbsolute = isExternal && string.IsNullOrWhiteSpace(tag.PlcTag) && !string.IsNullOrWhiteSpace(tag.Address);
                if (isExternal)
                {
                    attrList.Add(new XElement("AddressAccessMode", hasAbsolute ? "Absolute" : "Symbolic"));
                }

                // TIA Portal assumes Binary when Coding is missing and then rejects floating-point tags.
                attrList.Add(new XElement("Coding", ResolveTagCoding(dataType)));

                int? length = ResolveTagByteLength(dataType, tag.Length);
                if (length.HasValue)
                {
                    attrList.Add(new XElement("Length", length.Value.ToString(CultureInfo.InvariantCulture)));
                }

                if (hasAbsolute)
                {
                    attrList.Add(new XElement("LogicalAddress", tag.Address.Trim()));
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

                // DataType is the PLC type; an internal tag has no PLC side, so both links name the HMI type.
                string hmiDataType = MapHmiDataType(dataType);
                linkList.Add(new XElement("DataType",
                    new XAttribute("TargetID", "@OpenLink"),
                    new XElement("Name", isExternal ? dataType : hmiDataType)));

                linkList.Add(new XElement("HmiDataType",
                    new XAttribute("TargetID", "@OpenLink"),
                    new XElement("Name", hmiDataType)));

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
            return GenerateScreenContainerXml(screen, "Screen", tiaMajorVersion, languages);
        }

        public static string GeneratePopupXml(
            HmiScreenSpec popup,
            int tiaMajorVersion = 17,
            IEnumerable<string> languages = null)
        {
            return GenerateScreenContainerXml(popup, "Popup", tiaMajorVersion, languages);
        }

        public static string GenerateTemplateXml(
            HmiScreenSpec template,
            int tiaMajorVersion = 17,
            IEnumerable<string> languages = null)
        {
            return GenerateScreenContainerXml(template, "Template", tiaMajorVersion, languages);
        }

        private static string GenerateScreenContainerXml(
            HmiScreenSpec screen,
            string containerKind,
            int tiaMajorVersion,
            IEnumerable<string> languages)
        {
            if (screen == null) throw new ArgumentNullException(nameof(screen));
            if (string.IsNullOrWhiteSpace(screen.Name))
                throw new ArgumentException($"HMI {containerKind} name is required.", nameof(screen));

            var langs = NormalizeLanguages(languages);
            int nextId = 0;
            Func<string> allocId = () => (nextId++).ToString("X", CultureInfo.InvariantCulture);

            string screenId = allocId(); // "0"
            int width = screen.Width > 0 ? screen.Width : 800;
            int height = screen.Height > 0 ? screen.Height : 480;
            string backColor = string.IsNullOrWhiteSpace(screen.BackColor) ? "182, 182, 182" : screen.BackColor.Trim();
            string gridColor = string.IsNullOrWhiteSpace(screen.GridColor) ? "0, 0, 0" : screen.GridColor.Trim();

            bool isPopup = string.Equals(containerKind, "Popup", StringComparison.OrdinalIgnoreCase);
            bool isTemplate = string.Equals(containerKind, "Template", StringComparison.OrdinalIgnoreCase);
            bool isScreen = !isPopup && !isTemplate;

            var screenAttrs = new XElement("AttributeList",
                new XElement("ActiveLayer", "0"),
                new XElement("BackColor", backColor),
                new XElement("GridColor", gridColor),
                new XElement("Height", height.ToString(CultureInfo.InvariantCulture)),
                new XElement("Name", screen.Name));

            if (isScreen && screen.Number.HasValue && screen.Number.Value > 0)
            {
                screenAttrs.Add(new XElement("Number", screen.Number.Value.ToString(CultureInfo.InvariantCulture)));
            }

            if (isPopup)
            {
                screenAttrs.Add(new XElement("ScrollbarBackgroundColor", "230, 230, 232"));
                screenAttrs.Add(new XElement("ScrollbarForegroundColor", "24, 28, 49"));
            }

            if (isScreen)
            {
                screenAttrs.Add(new XElement("Visible", "true"));
            }

            screenAttrs.Add(new XElement("Width", width.ToString(CultureInfo.InvariantCulture)));

            var rootObjects = new XElement("ObjectList");
            if (isScreen)
            {
                rootObjects.Add(BuildMultilingualText("HelpText", null, langs, allocId, wrapXhtmlParagraph: false));
            }

            string layerId = allocId();
            var layerItems = new XElement("ObjectList");
            int itemIdx = 0;

            foreach (var item in screen.Items ?? new List<HmiScreenItemSpec>())
            {
                itemIdx++;
                layerItems.Add(BuildScreenItem(item, itemIdx, langs, allocId));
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

            rootObjects.Add(layerEl);

            string rootTag = isPopup
                ? "Hmi.Screen.ScreenPopup"
                : (isTemplate ? "Hmi.Screen.ScreenTemplate" : "Hmi.Screen.Screen");

            var screenEl = new XElement(rootTag,
                new XAttribute("ID", screenId),
                screenAttrs);

            if (isScreen && !string.IsNullOrWhiteSpace(screen.Template))
            {
                screenEl.Add(new XElement("LinkList",
                    new XElement("Template",
                        new XAttribute("TargetID", "@OpenLink"),
                        new XElement("Name", screen.Template.Trim()))));
            }

            screenEl.Add(rootObjects);
            return SerializeDocument(screenEl, tiaMajorVersion);
        }

        private static XElement BuildScreenItem(
            HmiScreenItemSpec item,
            int itemIdx,
            List<string> langs,
            Func<string> allocId)
        {
            string kind = string.IsNullOrWhiteSpace(item.Kind) ? "TextField" : item.Kind.Trim();
            string objName = string.IsNullOrWhiteSpace(item.Name) ? $"{kind}_{itemIdx}" : item.Name.Trim();
            int itemW = item.Width > 0 ? item.Width : 200;
            int itemH = item.Height > 0 ? item.Height : 32;

            switch (kind.ToLowerInvariant())
            {
                case "rectangle":
                    return BuildRectangle(item, objName, itemW, itemH, allocId);
                case "button":
                    return BuildButton(item, objName, itemW, itemH, itemIdx, langs, allocId);
                case "iofield":
                    return BuildIoField(item, objName, itemW, itemH, itemIdx, langs, allocId);
                case "symboliciofield":
                    return BuildSymbolicIoField(item, objName, itemW, itemH, itemIdx, langs, allocId);
                case "switch":
                    return BuildSwitch(item, objName, itemW, itemH, itemIdx, langs, allocId);
                case "textfield":
                default:
                    return BuildTextField(item, objName, itemW, itemH, langs, allocId);
            }
        }

        private static XElement BuildRectangle(
            HmiScreenItemSpec item,
            string objName,
            int itemW,
            int itemH,
            Func<string> allocId)
        {
            string rectId = allocId();
            string fill = string.IsNullOrWhiteSpace(item.BackColor) ? "0, 0, 128" : item.BackColor.Trim();
            string borderCol = string.IsNullOrWhiteSpace(item.BorderColor) ? "71, 73, 87" : item.BorderColor.Trim();
            int borderW = item.BorderWidth ?? 1;

            var attrs = new XElement("AttributeList",
                new XElement("BackColor", fill),
                new XElement("BackFillStyle", "Solid"),
                new XElement("BorderColor", borderCol),
                new XElement("BorderWidth", borderW.ToString(CultureInfo.InvariantCulture)),
                new XElement("Height", itemH.ToString(CultureInfo.InvariantCulture)),
                new XElement("Left", item.Left.ToString(CultureInfo.InvariantCulture)),
                new XElement("ObjectName", objName),
                new XElement("Top", item.Top.ToString(CultureInfo.InvariantCulture)),
                new XElement("UseDesignColorSchema", "false"),
                new XElement("Width", itemW.ToString(CultureInfo.InvariantCulture)));

            var el = new XElement("Hmi.Screen.Rectangle",
                new XAttribute("ID", rectId),
                new XAttribute("CompositionName", "ScreenItems"),
                attrs);

            var objs = new XElement("ObjectList");
            AddAppearanceAnimation(objs, item.Appearance, allocId);
            if (objs.HasElements) el.Add(objs);
            return el;
        }

        private static XElement BuildTextField(
            HmiScreenItemSpec item,
            string objName,
            int itemW,
            int itemH,
            List<string> langs,
            Func<string> allocId)
        {
            string tfId = allocId();
            bool hasBack = !string.IsNullOrWhiteSpace(item.BackColor);
            string fore = string.IsNullOrWhiteSpace(item.ForeColor) ? "0, 0, 0" : item.ForeColor.Trim();
            int borderW = item.BorderWidth ?? 0;
            string hAlign = NormalizeHAlign(item.HorizontalAlignment, "Left");
            string vAlign = NormalizeVAlign(item.VerticalAlignment, "Middle");

            var tfAttrs = new XElement("AttributeList",
                new XElement("BackColor", hasBack ? item.BackColor.Trim() : "255, 255, 255"),
                new XElement("BackFillStyle", hasBack ? "Solid" : "Transparent"),
                new XElement("BorderWidth", borderW.ToString(CultureInfo.InvariantCulture)),
                new XElement("ForeColor", fore),
                new XElement("Height", itemH.ToString(CultureInfo.InvariantCulture)),
                new XElement("HorizontalAlignment", hAlign),
                new XElement("Left", item.Left.ToString(CultureInfo.InvariantCulture)),
                new XElement("ObjectName", objName),
                new XElement("Top", item.Top.ToString(CultureInfo.InvariantCulture)),
                new XElement("UseDesignColorSchema", "false"),
                new XElement("VerticalAlignment", vAlign),
                new XElement("Width", itemW.ToString(CultureInfo.InvariantCulture)));

            if (!string.IsNullOrWhiteSpace(item.BorderColor))
                tfAttrs.Add(new XElement("BorderColor", item.BorderColor.Trim()));

            var tfObjs = new XElement("ObjectList");
            AddAppearanceAnimation(tfObjs, item.Appearance, allocId);
            if (item.FontSize.HasValue || !string.IsNullOrWhiteSpace(item.FontStyle))
            {
                tfObjs.Add(BuildMultiLingualFont("Font", item.FontFamily, item.FontSize ?? 15, item.FontStyle ?? "Regular", langs, allocId));
            }
            tfObjs.Add(BuildMultilingualText("Text", item.Text, langs, allocId, wrapXhtmlParagraph: true));

            return new XElement("Hmi.Screen.TextField",
                new XAttribute("ID", tfId),
                new XAttribute("CompositionName", "ScreenItems"),
                tfAttrs,
                tfObjs);
        }

        private static XElement BuildButton(
            HmiScreenItemSpec item,
            string objName,
            int itemW,
            int itemH,
            int tabIndex,
            List<string> langs,
            Func<string> allocId)
        {
            string btnId = allocId();
            string back = string.IsNullOrWhiteSpace(item.BackColor) ? "99, 101, 113" : item.BackColor.Trim();
            string fore = string.IsNullOrWhiteSpace(item.ForeColor) ? "255, 255, 255" : item.ForeColor.Trim();
            string border = string.IsNullOrWhiteSpace(item.BorderColor) ? "71, 73, 87" : item.BorderColor.Trim();
            int borderW = item.BorderWidth ?? 2;
            int radius = item.CornerRadius ?? 3;
            string hAlign = NormalizeHAlign(item.HorizontalAlignment, "Center");
            string vAlign = NormalizeVAlign(item.VerticalAlignment, "Middle");

            var attrs = new XElement("AttributeList",
                new XElement("BackColor", back),
                new XElement("BackFillStyle", "Solid"),
                new XElement("BitNumber", "0"),
                new XElement("BorderBackColor", "105, 105, 105"),
                new XElement("BorderColor", border),
                new XElement("BorderWidth", borderW.ToString(CultureInfo.InvariantCulture)),
                new XElement("CornerRadius", radius.ToString(CultureInfo.InvariantCulture)),
                new XElement("CornerStyle", "Pointed"),
                new XElement("EdgeStyle", "Solid"),
                new XElement("Enabled", "true"),
                new XElement("FitToLargest", "false"),
                new XElement("Flashing", "None"),
                new XElement("FocusColor", "148, 182, 231"),
                new XElement("FocusWidth", "2"),
                new XElement("ForeColor", fore),
                new XElement("Height", itemH.ToString(CultureInfo.InvariantCulture)),
                new XElement("HorizontalAlignment", hAlign),
                new XElement("HotKey", "0"),
                new XElement("Left", item.Left.ToString(CultureInfo.InvariantCulture)),
                new XElement("Mode", "Text"),
                new XElement("ObjectName", objName),
                new XElement("TabIndex", tabIndex.ToString(CultureInfo.InvariantCulture)),
                new XElement("TextOrientation", "Horizontal"),
                new XElement("Top", item.Top.ToString(CultureInfo.InvariantCulture)),
                new XElement("UseDesignColorSchema", "false"),
                new XElement("UseTwoHandOperation", "false"),
                new XElement("VerticalAlignment", vAlign),
                new XElement("Width", itemW.ToString(CultureInfo.InvariantCulture)));

            var objs = new XElement("ObjectList");
            AddAppearanceAnimation(objs, item.Appearance, allocId);
            AddEvents(objs, item.Events, allocId);
            objs.Add(BuildMultiLingualFont("Font", item.FontFamily, item.FontSize ?? 16, item.FontStyle ?? "Bold", langs, allocId));
            objs.Add(BuildMultilingualText("HelpText", null, langs, allocId, wrapXhtmlParagraph: false));
            objs.Add(BuildMultilingualText("TextOff", item.Text, langs, allocId, wrapXhtmlParagraph: true));
            objs.Add(BuildMultilingualText("TextOn", (item.TextOn != null && item.TextOn.Count > 0) ? item.TextOn : item.Text, langs, allocId, wrapXhtmlParagraph: true));

            return new XElement("Hmi.Screen.Button",
                new XAttribute("ID", btnId),
                new XAttribute("CompositionName", "ScreenItems"),
                attrs,
                objs);
        }

        private static XElement BuildIoField(
            HmiScreenItemSpec item,
            string objName,
            int itemW,
            int itemH,
            int tabIndex,
            List<string> langs,
            Func<string> allocId)
        {
            string ioId = allocId();
            string back = string.IsNullOrWhiteSpace(item.BackColor) ? "255, 255, 255" : item.BackColor.Trim();
            string fore = string.IsNullOrWhiteSpace(item.ForeColor) ? "49, 52, 74" : item.ForeColor.Trim();
            string border = string.IsNullOrWhiteSpace(item.BorderColor) ? "71, 73, 87" : item.BorderColor.Trim();
            int borderW = item.BorderWidth ?? 2;
            int radius = item.CornerRadius ?? 3;
            string mode = NormalizeIoMode(item.Mode, "InOutput");
            string dataFormat = string.IsNullOrWhiteSpace(item.DataFormat) ? "Decimal" : item.DataFormat.Trim();
            string pattern = string.IsNullOrWhiteSpace(item.FormatPattern) ? "s999.9" : item.FormatPattern.Trim();
            int fieldLen = pattern.Length;
            string hAlign = NormalizeHAlign(item.HorizontalAlignment, "Center");
            string vAlign = NormalizeVAlign(item.VerticalAlignment, "Middle");

            var attrs = new XElement("AttributeList",
                new XElement("AboveUpperLimitColor", "237, 88, 97"),
                new XElement("BackColor", back),
                new XElement("BackFillStyle", "Solid"),
                new XElement("BelowLowerLimitColor", "241, 161, 44"),
                new XElement("BorderBackColor", "101, 103, 115"),
                new XElement("BorderColor", border),
                new XElement("BorderWidth", borderW.ToString(CultureInfo.InvariantCulture)),
                new XElement("BottomMargin", "2"),
                new XElement("CornerRadius", radius.ToString(CultureInfo.InvariantCulture)),
                new XElement("DataFormat", dataFormat),
                new XElement("EdgeStyle", "Double"),
                new XElement("Enabled", "true"),
                new XElement("FieldLength", fieldLen.ToString(CultureInfo.InvariantCulture)),
                new XElement("FitToLargest", "false"),
                new XElement("Flashing", "None"),
                new XElement("ForeColor", fore),
                new XElement("FormatPattern", pattern),
                new XElement("Height", itemH.ToString(CultureInfo.InvariantCulture)),
                new XElement("HiddenInput", "false"),
                new XElement("HorizontalAlignment", hAlign),
                new XElement("Left", item.Left.ToString(CultureInfo.InvariantCulture)),
                new XElement("LeftMargin", "3"),
                new XElement("Mode", mode),
                new XElement("ObjectName", objName),
                new XElement("RightMargin", "2"),
                new XElement("ShiftDecimalPoint", (item.ShiftDecimalPoint ?? 0).ToString(CultureInfo.InvariantCulture)),
                new XElement("ShowLeadingZeros", "false"),
                new XElement("TabIndex", tabIndex.ToString(CultureInfo.InvariantCulture)),
                new XElement("TextOrientation", "Horizontal"),
                new XElement("Top", item.Top.ToString(CultureInfo.InvariantCulture)),
                new XElement("TopMargin", "2"),
                new XElement("Unit", item.Unit ?? string.Empty),
                new XElement("UseDesignColorSchema", "false"),
                new XElement("UseTwoHandOperation", "false"),
                new XElement("VerticalAlignment", vAlign),
                new XElement("Width", itemW.ToString(CultureInfo.InvariantCulture)));

            var objs = new XElement("ObjectList");
            AddAppearanceAnimation(objs, item.Appearance, allocId);
            AddEvents(objs, item.Events, allocId);
            objs.Add(BuildMultiLingualFont("Font", item.FontFamily, item.FontSize ?? 16, item.FontStyle ?? "Bold", langs, allocId));
            objs.Add(BuildMultilingualText("HelpText", null, langs, allocId, wrapXhtmlParagraph: false));
            AddProcessValueTagBinding(objs, item.Tag, allocId);

            return new XElement("Hmi.Screen.IOField",
                new XAttribute("ID", ioId),
                new XAttribute("CompositionName", "ScreenItems"),
                attrs,
                objs);
        }

        private static XElement BuildSymbolicIoField(
            HmiScreenItemSpec item,
            string objName,
            int itemW,
            int itemH,
            int tabIndex,
            List<string> langs,
            Func<string> allocId)
        {
            string symId = allocId();
            string back = string.IsNullOrWhiteSpace(item.BackColor) ? "255, 255, 255" : item.BackColor.Trim();
            string fore = string.IsNullOrWhiteSpace(item.ForeColor) ? "49, 52, 74" : item.ForeColor.Trim();
            string border = string.IsNullOrWhiteSpace(item.BorderColor) ? "71, 73, 87" : item.BorderColor.Trim();
            int borderW = item.BorderWidth ?? 2;
            int radius = item.CornerRadius ?? 3;
            string mode = NormalizeIoMode(item.Mode, "InOutput");
            bool isOutputOnly = string.Equals(mode, "Output", StringComparison.OrdinalIgnoreCase);
            string hAlign = NormalizeHAlign(item.HorizontalAlignment, "Left");
            string vAlign = NormalizeVAlign(item.VerticalAlignment, "Middle");

            var attrs = new XElement("AttributeList",
                new XElement("AboveUpperLimitColor", "237, 88, 97"),
                new XElement("BackColor", back),
                new XElement("BackFillStyle", "Solid"),
                new XElement("BelowLowerLimitColor", "241, 161, 44"),
                new XElement("BitNumber", "0"),
                new XElement("BorderBackColor", "101, 103, 115"),
                new XElement("BorderColor", border),
                new XElement("BorderWidth", borderW.ToString(CultureInfo.InvariantCulture)),
                new XElement("BottomMargin", "2"),
                new XElement("CornerRadius", radius.ToString(CultureInfo.InvariantCulture)),
                new XElement("CountVisibleItems", (item.CountVisibleItems ?? 4).ToString(CultureInfo.InvariantCulture)),
                new XElement("EdgeStyle", "Double"),
                new XElement("Enabled", "true"),
                new XElement("EvenRowBackColor", "230, 230, 232"),
                new XElement("FitToLargest", "false"),
                new XElement("Flashing", "None"),
                new XElement("FlashingOnLimitViolation", "false"),
                new XElement("ForeColor", fore),
                new XElement("Height", itemH.ToString(CultureInfo.InvariantCulture)),
                new XElement("HorizontalAlignment", hAlign),
                new XElement("Left", item.Left.ToString(CultureInfo.InvariantCulture)),
                new XElement("LeftMargin", "3"),
                new XElement("Mode", mode),
                new XElement("ObjectName", objName),
                new XElement("OnValue", "1"),
                new XElement("RightMargin", "2"),
                new XElement("SelectBackColor", "0, 0, 0"),
                new XElement("SelectForeColor", "255, 255, 255"),
                new XElement("ShowDropDownButton", isOutputOnly ? "false" : "true"),
                new XElement("ShowDropDownList", isOutputOnly ? "false" : "true"),
                new XElement("TabIndex", tabIndex.ToString(CultureInfo.InvariantCulture)),
                new XElement("TextOrientation", "Horizontal"),
                new XElement("Top", item.Top.ToString(CultureInfo.InvariantCulture)),
                new XElement("TopMargin", "2"),
                new XElement("UseDesignColorSchema", "false"),
                new XElement("VerticalAlignment", vAlign),
                new XElement("Width", itemW.ToString(CultureInfo.InvariantCulture)));

            var el = new XElement("Hmi.Screen.SymbolicIOField",
                new XAttribute("ID", symId),
                new XAttribute("CompositionName", "ScreenItems"),
                attrs);

            if (!string.IsNullOrWhiteSpace(item.TextList))
            {
                el.Add(new XElement("LinkList",
                    new XElement("TextList",
                        new XAttribute("TargetID", "@OpenLink"),
                        new XElement("Name", item.TextList.Trim()))));
            }

            var objs = new XElement("ObjectList");
            AddAppearanceAnimation(objs, item.Appearance, allocId);
            AddEvents(objs, item.Events, allocId);
            objs.Add(BuildMultiLingualFont("Font", item.FontFamily, item.FontSize ?? 16, item.FontStyle ?? "Bold", langs, allocId));
            objs.Add(BuildMultilingualText("HelpText", null, langs, allocId, wrapXhtmlParagraph: false));
            AddProcessValueTagBinding(objs, item.Tag, allocId);
            // Exports always list both texts with these defaults, also when a text list is used.
            objs.Add(BuildMultilingualText("TextOff", langs.ToDictionary(l => l, l => "0"), langs, allocId, wrapXhtmlParagraph: true));
            objs.Add(BuildMultilingualText("TextOn", langs.ToDictionary(l => l, l => "1"), langs, allocId, wrapXhtmlParagraph: true));
            el.Add(objs);
            return el;
        }

        private static XElement BuildSwitch(
            HmiScreenItemSpec item,
            string objName,
            int itemW,
            int itemH,
            int tabIndex,
            List<string> langs,
            Func<string> allocId)
        {
            string swId = allocId();
            string back = string.IsNullOrWhiteSpace(item.BackColor) ? "99, 101, 113" : item.BackColor.Trim();
            string fore = string.IsNullOrWhiteSpace(item.ForeColor) ? "255, 255, 255" : item.ForeColor.Trim();
            string border = string.IsNullOrWhiteSpace(item.BorderColor) ? "71, 73, 87" : item.BorderColor.Trim();
            int borderW = item.BorderWidth ?? 2;
            int radius = item.CornerRadius ?? 3;
            string mode = string.IsNullOrWhiteSpace(item.Mode) ? "TextSwitchButton" : item.Mode.Trim();

            var attrs = new XElement("AttributeList",
                new XElement("AboveUpperLimitColor", "239, 97, 99"),
                new XElement("BackColor", back),
                new XElement("BackFillStyle", "Solid"),
                new XElement("BelowLowerLimitColor", "255, 219, 41"),
                new XElement("BorderBackColor", "105, 105, 105"),
                new XElement("BorderColor", border),
                new XElement("BorderWidth", borderW.ToString(CultureInfo.InvariantCulture)),
                new XElement("CaptionColor", "89, 91, 104"),
                new XElement("CornerRadius", radius.ToString(CultureInfo.InvariantCulture)),
                new XElement("EdgeStyle", "Solid"),
                new XElement("Enabled", "true"),
                new XElement("FitToLargest", "false"),
                new XElement("Flashing", "None"),
                new XElement("FlashingOnLimitViolation", "false"),
                new XElement("FocusColor", "148, 182, 231"),
                new XElement("FocusWidth", "2"),
                new XElement("ForeColor", fore),
                new XElement("Height", itemH.ToString(CultureInfo.InvariantCulture)),
                new XElement("HorizontalAlignment", "Center"),
                new XElement("InnerBackColorOff", "241, 241, 242"),
                new XElement("InnerBackColorOn", "241, 241, 242"),
                new XElement("Left", item.Left.ToString(CultureInfo.InvariantCulture)),
                new XElement("Mode", mode),
                new XElement("ObjectName", objName),
                new XElement("OnValue", "1"),
                new XElement("ShowCaption", "false"),
                new XElement("SwitchOrientation", "LeftToRight"),
                new XElement("TabIndex", tabIndex.ToString(CultureInfo.InvariantCulture)),
                new XElement("TextOrientation", "Horizontal"),
                new XElement("Top", item.Top.ToString(CultureInfo.InvariantCulture)),
                new XElement("UseDesignColorSchema", "false"),
                new XElement("VerticalAlignment", "Middle"),
                new XElement("Width", itemW.ToString(CultureInfo.InvariantCulture)));

            var objs = new XElement("ObjectList");
            AddAppearanceAnimation(objs, item.Appearance, allocId);
            objs.Add(BuildMultiLingualFont("CaptionFont", item.FontFamily, item.FontSize ?? 15, item.FontStyle ?? "Bold", langs, allocId));
            objs.Add(BuildMultilingualText("CaptionText", null, langs, allocId, wrapXhtmlParagraph: false));

            // If Switch has a bound Tag and no explicit events, auto-wire SwitchOn->SetBit and SwitchOff->ResetBit
            var effectiveEvents = item.Events;
            if ((effectiveEvents == null || effectiveEvents.Count == 0) && !string.IsNullOrWhiteSpace(item.Tag))
            {
                effectiveEvents = new List<HmiEventSpec>
                {
                    new HmiEventSpec { Event = "SwitchOn",  Actions = new List<HmiActionSpec> { new HmiActionSpec { Function = "SetBit",   Target = item.Tag } } },
                    new HmiEventSpec { Event = "SwitchOff", Actions = new List<HmiActionSpec> { new HmiActionSpec { Function = "ResetBit", Target = item.Tag } } }
                };
            }
            AddEvents(objs, effectiveEvents, allocId);

            objs.Add(BuildMultiLingualFont("Font", item.FontFamily, item.FontSize ?? 15, item.FontStyle ?? "Bold", langs, allocId));
            objs.Add(BuildMultilingualText("HelpText", null, langs, allocId, wrapXhtmlParagraph: false));
            AddProcessValueTagBinding(objs, item.Tag, allocId);
            objs.Add(BuildMultilingualText("TextOff", item.Text, langs, allocId, wrapXhtmlParagraph: true));
            objs.Add(BuildMultilingualText("TextOn", (item.TextOn != null && item.TextOn.Count > 0) ? item.TextOn : item.Text, langs, allocId, wrapXhtmlParagraph: true));

            return new XElement("Hmi.Screen.Switch",
                new XAttribute("ID", swId),
                new XAttribute("CompositionName", "ScreenItems"),
                attrs,
                objs);
        }

        private static void AddProcessValueTagBinding(XElement parentObjectList, string tagName, Func<string> allocId)
        {
            if (string.IsNullOrWhiteSpace(tagName)) return;

            parentObjectList.Add(new XElement("Hmi.Screen.Property",
                new XAttribute("ID", allocId()),
                new XAttribute("CompositionName", "Properties"),
                new XElement("AttributeList",
                    new XElement("Name", "ProcessValue")),
                new XElement("ObjectList",
                    new XElement("Hmi.Dynamic.TagConnectionDynamic",
                        new XAttribute("ID", allocId()),
                        new XAttribute("CompositionName", "Dynamic"),
                        new XElement("AttributeList",
                            new XElement("Indirect", "false")),
                        new XElement("LinkList",
                            new XElement("Tag",
                                new XAttribute("TargetID", "@OpenLink"),
                                new XElement("Name", tagName.Trim())))))));
        }

        private static void AddAppearanceAnimation(XElement parentObjectList, HmiAppearanceAnimationSpec anim, Func<string> allocId)
        {
            if (anim == null || string.IsNullOrWhiteSpace(anim.Tag) || anim.Ranges == null || anim.Ranges.Count == 0)
                return;

            var animChildren = new XElement("ObjectList",
                new XElement("Hmi.Dynamic.TagElementTrigger",
                    new XAttribute("ID", allocId()),
                    new XAttribute("CompositionName", "RangeTag"),
                    new XElement("LinkList",
                        new XElement("Tag",
                            new XAttribute("TargetID", "@OpenLink"),
                            new XElement("Name", anim.Tag.Trim())))));

            foreach (var r in anim.Ranges)
            {
                animChildren.Add(new XElement("Hmi.Dynamic.Range",
                    new XAttribute("ID", allocId()),
                    new XAttribute("CompositionName", "RangeValues"),
                    new XElement("AttributeList",
                        new XElement("BackColor", string.IsNullOrWhiteSpace(r.BackColor) ? "0, 255, 0" : r.BackColor.Trim()),
                        new XElement("FlashingType", string.IsNullOrWhiteSpace(r.Flashing) ? "No" : r.Flashing.Trim()),
                        new XElement("ForeColor", string.IsNullOrWhiteSpace(r.ForeColor) ? "0, 0, 0" : r.ForeColor.Trim()),
                        new XElement("LowerLimit", r.From.ToString(CultureInfo.InvariantCulture)),
                        new XElement("UpperLimit", r.To.ToString(CultureInfo.InvariantCulture)))));
            }

            parentObjectList.Add(new XElement("Hmi.Dynamic.RangeAppearanceAnimation",
                new XAttribute("ID", allocId()),
                new XAttribute("CompositionName", "Animations"),
                new XElement("AttributeList",
                    new XElement("Name", "RangeAppearanceAnimation")),
                animChildren));
        }

        private static void AddEvents(XElement parentObjectList, List<HmiEventSpec> events, Func<string> allocId)
        {
            if (events == null || events.Count == 0) return;

            foreach (var ev in events)
            {
                if (ev == null || ev.Actions == null || ev.Actions.Count == 0) continue;

                string evName = string.IsNullOrWhiteSpace(ev.Event) ? "Click" : ev.Event.Trim();
                var entriesEl = new XElement("ObjectList");

                foreach (var act in ev.Actions)
                {
                    XElement entry = BuildFunctionListEntry(act, allocId);
                    if (entry != null) entriesEl.Add(entry);
                }

                if (!entriesEl.HasElements) continue;

                parentObjectList.Add(new XElement("Hmi.Event.Event",
                    new XAttribute("ID", allocId()),
                    new XAttribute("CompositionName", "Events"),
                    new XElement("AttributeList",
                        new XElement("Name", evName)),
                    new XElement("ObjectList",
                        new XElement("Hmi.Event.FunctionListEventHandler",
                            new XAttribute("ID", allocId()),
                            new XAttribute("CompositionName", "EventHandler"),
                            entriesEl))));
            }
        }

        private static XElement BuildFunctionListEntry(HmiActionSpec act, Func<string> allocId)
        {
            if (act == null || string.IsNullOrWhiteSpace(act.Function)) return null;

            string fn = act.Function.Trim();
            var paramList = new XElement("ObjectList");
            string tiaFuncName;

            switch (fn.ToLowerInvariant())
            {
                case "activatescreen":
                    tiaFuncName = "ActivateScreen";
                    paramList.Add(BuildLinkParam("Screen name", act.Target, allocId));
                    paramList.Add(BuildIntParam("Object number", act.ObjectNumber, allocId));
                    break;

                case "showpopupscreen":
                case "closepopup":
                {
                    tiaFuncName = "ShowPopupScreen";
                    bool isCloseSelf = string.Equals(fn, "closepopup", StringComparison.OrdinalIgnoreCase) &&
                                       (string.IsNullOrWhiteSpace(act.Target) || string.Equals(act.Target, "self", StringComparison.OrdinalIgnoreCase));
                    bool isTargetSelf = string.Equals(act.Target, "self", StringComparison.OrdinalIgnoreCase);

                    if (isCloseSelf || isTargetSelf)
                    {
                        paramList.Add(new XElement("Hmi.Event.FunctionListEntryParameter",
                            new XAttribute("ID", allocId()),
                            new XAttribute("CompositionName", "Parameters"),
                            new XElement("AttributeList", new XElement("Name", "Name of the screen")),
                            new XElement("LinkList", new XElement("Value", new XAttribute("TargetID", "#0")))));
                    }
                    else
                    {
                        paramList.Add(BuildLinkParam("Name of the screen", act.Target, allocId));
                    }

                    int mode = act.DisplayMode ?? (string.Equals(fn, "closepopup", StringComparison.OrdinalIgnoreCase) ? 0 : -1);
                    int anim = mode == 0 ? -1 : 1;
                    paramList.Add(BuildIntParam("X coordinate", act.X, allocId));
                    paramList.Add(BuildIntParam("Y coordinate", act.Y, allocId));
                    paramList.Add(BuildIntParam("Display mode", mode, allocId));
                    paramList.Add(BuildIntParam("Animation", anim, allocId));
                    paramList.Add(BuildIntParam("Animation speed", 1, allocId));
                    break;
                }

                case "setbit":
                    tiaFuncName = "SetBit";
                    paramList.Add(BuildLinkParam("Tag", act.Target, allocId));
                    break;

                case "resetbit":
                    tiaFuncName = "ResetBit";
                    paramList.Add(BuildLinkParam("Tag", act.Target, allocId));
                    break;

                case "invertbit":
                    tiaFuncName = "InvertBit";
                    paramList.Add(BuildLinkParam("Tag", act.Target, allocId));
                    break;

                case "settag":
                    tiaFuncName = "SetTag";
                    paramList.Add(BuildLinkParam("Tag", act.Target, allocId));
                    paramList.Add(BuildTypedValueParam("Value", act.Value ?? "0", allocId));
                    break;

                case "increasetag":
                    tiaFuncName = "IncreaseTag";
                    paramList.Add(BuildLinkParam("Tag", act.Target, allocId));
                    paramList.Add(BuildTypedValueParam("Value", act.Value ?? "1", allocId));
                    break;

                case "decreasetag":
                    tiaFuncName = "DecreaseTag";
                    paramList.Add(BuildLinkParam("Tag", act.Target, allocId));
                    paramList.Add(BuildTypedValueParam("Value", act.Value ?? "1", allocId));
                    break;

                default:
                    throw new ArgumentException(
                        $"Unsupported HMI event action function '{act.Function}'. Allowed: ActivateScreen, ShowPopupScreen, ClosePopup, SetBit, ResetBit, InvertBit, SetTag, IncreaseTag, DecreaseTag.");
            }

            return new XElement("Hmi.Event.FunctionListEntry",
                new XAttribute("ID", allocId()),
                new XAttribute("CompositionName", "FunctionListEntries"),
                new XElement("AttributeList",
                    new XElement("Name", tiaFuncName),
                    new XElement("Type", "SystemFunction")),
                paramList);
        }

        private static XElement BuildLinkParam(string paramName, string linkTargetName, Func<string> allocId)
        {
            return new XElement("Hmi.Event.FunctionListEntryParameter",
                new XAttribute("ID", allocId()),
                new XAttribute("CompositionName", "Parameters"),
                new XElement("AttributeList",
                    new XElement("Name", paramName)),
                new XElement("LinkList",
                    new XElement("Value",
                        new XAttribute("TargetID", "@OpenLink"),
                        new XElement("Name", (linkTargetName ?? string.Empty).Trim()))));
        }

        private static XElement BuildIntParam(string paramName, int value, Func<string> allocId)
        {
            return new XElement("Hmi.Event.FunctionListEntryParameter",
                new XAttribute("ID", allocId()),
                new XAttribute("CompositionName", "Parameters"),
                new XElement("AttributeList",
                    new XElement("Name", paramName),
                    new XElement("Value",
                        new XAttribute("Type", "System.Int32"),
                        value.ToString(CultureInfo.InvariantCulture))));
        }

        private static XElement BuildTypedValueParam(string paramName, string rawValue, Func<string> allocId)
        {
            string val = (rawValue ?? "0").Trim();
            // WinCC exports every numeric value as System.Double, whole numbers included.
            string clrType = double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out _)
                ? "System.Double"
                : "System.String";

            return new XElement("Hmi.Event.FunctionListEntryParameter",
                new XAttribute("ID", allocId()),
                new XAttribute("CompositionName", "Parameters"),
                new XElement("AttributeList",
                    new XElement("Name", paramName),
                    new XElement("Value",
                        new XAttribute("Type", clrType),
                        val)));
        }

        private static XElement BuildMultiLingualFont(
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

        private static string NormalizeHAlign(string value, string fallback)
        {
            if (string.IsNullOrWhiteSpace(value)) return fallback;
            switch (value.Trim().ToLowerInvariant())
            {
                case "left": return "Left";
                case "center": return "Center";
                case "right": return "Right";
                default: return fallback;
            }
        }

        private static string NormalizeVAlign(string value, string fallback)
        {
            if (string.IsNullOrWhiteSpace(value)) return fallback;
            switch (value.Trim().ToLowerInvariant())
            {
                case "top": return "Top";
                case "middle": return "Middle";
                case "bottom": return "Bottom";
                default: return fallback;
            }
        }

        private static string NormalizeIoMode(string value, string fallback)
        {
            if (string.IsNullOrWhiteSpace(value)) return fallback;
            switch (value.Trim().ToLowerInvariant())
            {
                case "input": return "Input";
                case "output": return "Output";
                case "inoutput":
                case "inputoutput": return "InOutput";
                default: return fallback;
            }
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
                case "date_and_time":
                case "datetime":
                    return 8;
                case "string":
                case "wstring":
                    return 254;
                default:
                    return null;
            }
        }

        private static string ResolveTagCoding(string dataType)
        {
            switch (dataType.ToLowerInvariant())
            {
                case "real":
                case "lreal":
                    return "IEEE754Float";
                default:
                    return "Binary";
            }
        }

        // WinCC Comfort/Advanced has no bit-string, Time or String types of its own.
        // DWord, Char and WChar follow the pattern of the other types; no export confirms them yet.
        private static string MapHmiDataType(string dataType)
        {
            switch (dataType.ToLowerInvariant())
            {
                case "byte": return "USInt";
                case "word": return "UInt";
                case "dword": return "UDInt";
                case "time": return "DInt";
                case "char":
                case "wchar":
                case "string": return "WString";
                case "date_and_time": return "DateTime";
                default: return dataType;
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
