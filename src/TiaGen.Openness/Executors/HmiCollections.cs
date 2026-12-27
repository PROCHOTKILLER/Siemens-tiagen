using System;
using System.Linq;
using TiaGen.Core.Localization;
using TiaGen.Core.Resources;

namespace TiaGen.Openness.Executors
{
    /// <summary>Maps the item kinds of the manifest to the collections of the HMI software.</summary>
    internal static class HmiCollections
    {
        public static object Require(object hmi, string kind, string folder, bool isUnified)
        {
            string key = (kind ?? string.Empty).Trim().ToLowerInvariant();
            return (isUnified ? FindUnified(hmi, key) : FindComfort(hmi, key, folder))
                ?? throw new NotSupportedException(TextFormat.Format(OpennessText.Hmi_NoCollection, hmi.GetType().Name, kind));
        }

        private static object FindUnified(object hmi, string key)
        {
            switch (key)
            {
                case "connection": return HmiReflection.GetProperty(hmi, "Connections");
                case "tagtable": return HmiReflection.GetProperty(hmi, "TagTables");
                case "tag": return HmiReflection.GetProperty(hmi, "Tags");
                case "screen": return HmiReflection.GetProperty(hmi, "Screens");
                case "script": return HmiReflection.GetProperty(hmi, "Scripts") ?? HmiReflection.GetProperty(hmi, "ScriptModules");
                case "textlist": return HmiReflection.GetProperty(hmi, "TextLists");
                default: return null;
            }
        }

        private static object FindComfort(object hmi, string key, string folder)
        {
            switch (key)
            {
                case "connection": return HmiReflection.GetProperty(hmi, "Connections");
                case "cycle": return HmiReflection.GetProperty(hmi, "Cycles");
                case "textlist": return HmiReflection.GetProperty(hmi, "TextLists");
                case "graphic":
                case "graphiclist":
                    return HmiReflection.GetProperty(hmi, "GraphicLists") ?? HmiReflection.GetProperty(hmi, "MultiLingualGraphics");
                case "slidein":
                    return HmiReflection.GetProperty(HmiReflection.GetProperty(hmi, "ScreenSlideinFolder"), "ScreenSlideins");
                case "tag":
                    object defaultTable = HmiReflection.GetProperty(HmiReflection.GetProperty(hmi, "TagFolder"), "DefaultTagTable");
                    return HmiReflection.GetProperty(defaultTable, "Tags");
                case "tagtable": return InFolder(hmi, "TagFolder", folder, "TagTables");
                case "screen": return InFolder(hmi, "ScreenFolder", folder, "Screens");
                case "template": return InFolder(hmi, "ScreenTemplateFolder", folder, "ScreenTemplates");
                case "popup": return InFolder(hmi, "ScreenPopupFolder", folder, "ScreenPopups");
                case "script": return InFolder(hmi, "VBScriptFolder", folder, "VBScripts");
                default: return null;
            }
        }

        private static object InFolder(object hmi, string rootFolder, string path, string collection)
        {
            object current = HmiReflection.GetProperty(hmi, rootFolder);
            if (current == null) return null;

            string[] parts = (path ?? string.Empty).Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string part in parts.Select(p => p.Trim()))
            {
                object subFolders = HmiReflection.GetProperty(current, "Folders")
                    ?? throw new NotSupportedException(TextFormat.Format(OpennessText.Hmi_NoSubFolders, current.GetType().Name));
                current = HmiReflection.FindOrCreate(subFolders, part, OpennessText.Hmi_SubfolderNotCreated);
            }
            return HmiReflection.GetProperty(current, collection);
        }
    }
}
