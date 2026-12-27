using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using TiaGen.Core.Manifest;
using static TiaGen.Core.Hmi.HmiAttributeNormalizer;
using static TiaGen.Core.Hmi.HmiDynamicsBuilder;
using static TiaGen.Core.Hmi.HmiEventBuilder;
using static TiaGen.Core.Hmi.HmiTextElements;

namespace TiaGen.Core.Hmi
{
    /// <summary>Value fields: numeric IO field and symbolic IO field.</summary>
    internal static class HmiIoFieldBuilder
    {
        public static XElement BuildIoField(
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

        public static XElement BuildSymbolicIoField(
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
            // [INTENT AND RATIONALE] Exports always list both texts with these defaults, also when a text list is used.
            objs.Add(BuildMultilingualText("TextOff", langs.ToDictionary(l => l, l => "0"), langs, allocId, wrapXhtmlParagraph: true));
            objs.Add(BuildMultilingualText("TextOn", langs.ToDictionary(l => l, l => "1"), langs, allocId, wrapXhtmlParagraph: true));
            el.Add(objs);
            return el;
        }
    }
}
