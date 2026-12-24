using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml.Linq;
using TiaGen.Core.Manifest;
using static TiaGen.Core.Hmi.HmiAttributeNormalizer;
using static TiaGen.Core.Hmi.HmiDynamicsBuilder;
using static TiaGen.Core.Hmi.HmiEventBuilder;
using static TiaGen.Core.Hmi.HmiTextElements;

namespace TiaGen.Core.Hmi
{
    /// <summary>Operator controls: push button and switch.</summary>
    internal static class HmiButtonBuilder
    {
        public static XElement BuildButton(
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

        public static XElement BuildSwitch(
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
    }
}
