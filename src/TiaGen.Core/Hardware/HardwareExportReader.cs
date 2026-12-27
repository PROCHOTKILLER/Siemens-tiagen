using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TiaGen.Core.Localization;
using TiaGen.Core.Manifest;
using TiaGen.Core.Resources;

namespace TiaGen.Core.Hardware
{
    /// <summary>Reads device item settings of one device from an exported hardware.json.</summary>
    public static class HardwareExportReader
    {
        /// <param name="file">Full path of hardware.json.</param>
        /// <param name="deviceName">Device to take from the file.</param>
        /// <param name="items">Items that carry at least one attribute that may be applied from a file.</param>
        /// <param name="error">Set when the result is false.</param>
        /// <returns>False when the file cannot be read or does not contain the device.</returns>
        public static bool TryRead(string file, string deviceName, out List<ItemSettingsSpec> items, out string error)
        {
            items = new List<ItemSettingsSpec>();
            error = null;
            JObject root;
            try
            {
                using (var text = File.OpenText(file))
                using (var reader = new JsonTextReader(text) { DateParseHandling = DateParseHandling.None })
                {
                    root = JObject.Load(reader);
                }
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException || ex is UnauthorizedAccessException)
            {
                error = TextFormat.Format(CoreText.Hw_CannotReadFile, file, ex.Message);
                return false;
            }

            var device = (root["devices"] as JArray)?.OfType<JObject>()
                .FirstOrDefault(d => string.Equals(Text(d["name"]), deviceName, StringComparison.OrdinalIgnoreCase));
            if (device == null)
            {
                error = TextFormat.Format(CoreText.Hw_DeviceNotInFile, deviceName, file);
                return false;
            }

            foreach (var source in (device["items"] as JArray)?.OfType<JObject>() ?? Enumerable.Empty<JObject>())
            {
                var item = new ItemSettingsSpec
                {
                    Item = Text(source["path"]) ?? Text(source["name"]),
                    Attributes = ReadAttributes(source["attributes"])
                };
                foreach (var channel in (source["channels"] as JArray)?.OfType<JObject>() ?? Enumerable.Empty<JObject>())
                {
                    var attributes = ReadAttributes(channel["attributes"]);
                    if (attributes.Count == 0 || channel["number"]?.Type != JTokenType.Integer) continue;
                    item.Channels.Add(new ChannelSettingsSpec
                    {
                        Number = (int)channel["number"],
                        Type = Text(channel["type"]),
                        IoType = Text(channel["ioType"]),
                        Attributes = attributes
                    });
                }

                if (!string.IsNullOrEmpty(item.Item) && (item.Attributes.Count > 0 || item.Channels.Count > 0))
                    items.Add(item);
            }
            return true;
        }

        private static string Text(JToken token) => token?.Type == JTokenType.String ? (string)token : null;

        private static Dictionary<string, object> ReadAttributes(JToken token)
        {
            var attributes = new Dictionary<string, object>();
            foreach (var property in (token as JObject)?.Properties() ?? Enumerable.Empty<JProperty>())
            {
                if (property.Value is JValue value && value.Value != null &&
                    ItemSettingsExclusions.MayApplyFromFile(property.Name))
                {
                    attributes[property.Name] = value.Value;
                }
            }
            return attributes;
        }
    }
}
