using System;
using System.Collections.Generic;
using Siemens.Engineering;
using Siemens.Engineering.HW;
using TiaGen.Core.Hardware;
using TiaGen.Core.Localization;
using TiaGen.Core.Resources;

namespace TiaGen.Openness.Export
{
    /// <summary>Writable attributes of device items and channels, as the items of hardware.json carry them.</summary>
    internal sealed class HardwareAttributeReader
    {
        /// <summary>What could not be read at all, each entry with the item and the reason.</summary>
        public List<string> Failures { get; } = new List<string>();

        public Dictionary<string, object> ReadItem(DeviceItem item, string path)
        {
            return ReadAttributes((IEngineeringObject)item, path, reportValues: false);
        }

        /// <summary>
        /// All channels of the item. A channel without the entry "attributes" has none that Openness can write,
        /// which has to be distinguishable from an item without channels.
        /// </summary>
        public List<Dictionary<string, object>> ReadChannels(DeviceItem item, string path)
        {
            var channels = new List<Dictionary<string, object>>();
            try
            {
                foreach (Channel channel in item.Channels)
                {
                    var entry = new Dictionary<string, object>
                    {
                        ["number"] = channel.Number,
                        ["type"] = channel.Type.ToString(),
                        ["ioType"] = channel.IoType.ToString()
                    };
                    Dictionary<string, object> attributes = ReadAttributes(
                        (IEngineeringObject)channel, TextFormat.Format(OpennessText.Export_HardwareChannel, path, channel.Number), reportValues: true);
                    if (attributes.Count > 0) entry["attributes"] = attributes;
                    channels.Add(entry);
                }
            }
            catch (Exception ex) when (!(ex is NonRecoverableException))
            {
                Failures.Add(TextFormat.Format(OpennessText.Export_HardwareChannels, path, ex.Message));
            }
            return channels;
        }

        /// <param name="reportValues">
        /// False for device items: some of their attributes are listed but have no value in the current configuration.
        /// </param>
        private Dictionary<string, object> ReadAttributes(IEngineeringObject target, string path, bool reportValues)
        {
            var attributes = new Dictionary<string, object>();
            IEnumerable<EngineeringAttributeInfo> infos;
            try
            {
                infos = target.GetAttributeInfos();
            }
            catch (Exception ex) when (!(ex is NonRecoverableException))
            {
                Failures.Add($"{path}: {ex.Message}");
                return attributes;
            }

            foreach (EngineeringAttributeInfo info in infos)
            {
                if ((info.AccessMode & EngineeringAttributeAccessMode.Write) == 0 ||
                    !ItemSettingsExclusions.IsExportable(info.Name))
                    continue;

                try
                {
                    object value = ToSimpleValue(target.GetAttribute(info.Name));
                    if (value != null) attributes[info.Name] = value;
                }
                catch (Exception ex) when (!(ex is NonRecoverableException))
                {
                    if (reportValues) Failures.Add($"{path}, {info.Name}: {ex.Message}");
                }
            }
            return attributes;
        }

        /// <returns>Null for values that are not a boolean, number, string or enum.</returns>
        private static object ToSimpleValue(object value)
        {
            if (value is Enum) return value.ToString();
            return value is string || value is decimal || (value != null && value.GetType().IsPrimitive) ? value : null;
        }
    }
}
