using System;
using System.Collections.Generic;
using Siemens.Engineering;
using Siemens.Engineering.HW;
using TiaGen.Core.Hardware;

namespace TiaGen.Openness.Export
{
    /// <summary>Writable attributes of device items and channels, as the items of hardware.json carry them.</summary>
    internal static class HardwareAttributeReader
    {
        public static Dictionary<string, object> ReadAttributes(IEngineeringObject target)
        {
            var attributes = new Dictionary<string, object>();
            IEnumerable<EngineeringAttributeInfo> infos;
            try
            {
                infos = target.GetAttributeInfos();
            }
            catch (Exception ex) when (!(ex is NonRecoverableException))
            {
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
                    // Some attributes are listed but cannot be read in the current configuration.
                }
            }
            return attributes;
        }

        public static List<Dictionary<string, object>> ReadChannels(DeviceItem item)
        {
            var channels = new List<Dictionary<string, object>>();
            try
            {
                foreach (Channel channel in item.Channels)
                {
                    Dictionary<string, object> attributes = ReadAttributes((IEngineeringObject)channel);
                    if (attributes.Count == 0) continue;

                    channels.Add(new Dictionary<string, object>
                    {
                        ["number"] = channel.Number,
                        ["type"] = channel.Type.ToString(),
                        ["ioType"] = channel.IoType.ToString(),
                        ["attributes"] = attributes
                    });
                }
            }
            catch (Exception ex) when (!(ex is NonRecoverableException))
            {
                // Items without channels may refuse the composition; the rest of the export stands.
            }
            return channels;
        }

        /// <returns>Null for values that are not a boolean, number, string or enum.</returns>
        private static object ToSimpleValue(object value)
        {
            if (value is Enum) return value.ToString();
            return value is string || value is decimal || (value != null && value.GetType().IsPrimitive) ? value : null;
        }
    }
}
