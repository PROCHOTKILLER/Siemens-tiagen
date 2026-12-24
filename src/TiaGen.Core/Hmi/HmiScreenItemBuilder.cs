using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml.Linq;
using TiaGen.Core.Manifest;
using static TiaGen.Core.Hmi.HmiAttributeNormalizer;
using static TiaGen.Core.Hmi.HmiDynamicsBuilder;
using static TiaGen.Core.Hmi.HmiTextElements;

namespace TiaGen.Core.Hmi
{
    /// <summary>Dispatches screen items by kind and builds the static ones (rectangle, text field).</summary>
    internal static class HmiScreenItemBuilder
    {
        public static XElement BuildScreenItem(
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
                    return HmiButtonBuilder.BuildButton(item, objName, itemW, itemH, itemIdx, langs, allocId);
                case "iofield":
                    return HmiIoFieldBuilder.BuildIoField(item, objName, itemW, itemH, itemIdx, langs, allocId);
                case "symboliciofield":
                    return HmiIoFieldBuilder.BuildSymbolicIoField(item, objName, itemW, itemH, itemIdx, langs, allocId);
                case "switch":
                    return HmiButtonBuilder.BuildSwitch(item, objName, itemW, itemH, itemIdx, langs, allocId);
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
    }
}
