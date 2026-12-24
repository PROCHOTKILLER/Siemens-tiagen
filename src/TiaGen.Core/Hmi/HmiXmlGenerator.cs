using System.Collections.Generic;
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
            return HmiTagTableWriter.Write(table, tiaMajorVersion, languages);
        }

        public static string GenerateTextListXml(
            HmiTextListSpec list,
            int tiaMajorVersion = 17,
            IEnumerable<string> languages = null)
        {
            return HmiTextListWriter.Write(list, tiaMajorVersion, languages);
        }

        public static string GenerateScreenXml(
            HmiScreenSpec screen,
            int tiaMajorVersion = 17,
            IEnumerable<string> languages = null)
        {
            return HmiScreenWriter.GenerateScreenContainerXml(screen, "Screen", tiaMajorVersion, languages);
        }

        public static string GeneratePopupXml(
            HmiScreenSpec popup,
            int tiaMajorVersion = 17,
            IEnumerable<string> languages = null)
        {
            return HmiScreenWriter.GenerateScreenContainerXml(popup, "Popup", tiaMajorVersion, languages);
        }

        public static string GenerateTemplateXml(
            HmiScreenSpec template,
            int tiaMajorVersion = 17,
            IEnumerable<string> languages = null)
        {
            return HmiScreenWriter.GenerateScreenContainerXml(template, "Template", tiaMajorVersion, languages);
        }
    }
}
