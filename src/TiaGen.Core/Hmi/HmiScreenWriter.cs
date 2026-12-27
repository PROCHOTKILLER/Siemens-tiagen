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
    /// <summary>Writes screen, popup and template documents with their single screen layer.</summary>
    internal static class HmiScreenWriter
    {
        public static string GenerateScreenContainerXml(
            HmiScreenSpec screen,
            string containerKind,
            int tiaMajorVersion,
            IEnumerable<string> languages)
        {
            if (screen == null) throw new ArgumentNullException(nameof(screen));
            if (string.IsNullOrWhiteSpace(screen.Name))
                throw new ArgumentException(NameRequiredMessage(containerKind), nameof(screen));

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
                layerItems.Add(HmiScreenItemBuilder.BuildScreenItem(item, itemIdx, langs, allocId));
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

        private static string NameRequiredMessage(string containerKind)
        {
            if (string.Equals(containerKind, "Popup", StringComparison.OrdinalIgnoreCase))
                return CoreText.Hmi_XmlPopupNameRequired;
            if (string.Equals(containerKind, "Template", StringComparison.OrdinalIgnoreCase))
                return CoreText.Hmi_XmlTemplateNameRequired;
            return CoreText.Hmi_XmlScreenNameRequired;
        }
    }
}
