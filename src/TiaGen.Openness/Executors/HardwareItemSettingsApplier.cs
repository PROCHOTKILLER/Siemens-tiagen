using System;
using System.Collections.Generic;
using System.Linq;
using Siemens.Engineering;
using Siemens.Engineering.HW;
using TiaGen.Core.Hardware;
using TiaGen.Core.Localization;
using TiaGen.Core.Manifest;
using TiaGen.Core.Planning;
using TiaGen.Core.Reporting;
using TiaGen.Core.Resources;

namespace TiaGen.Openness.Executors
{
    /// <summary>Writes devices[].itemSettings and the settings taken from an exported hardware.json.</summary>
    internal static class HardwareItemSettingsApplier
    {
        public static void Apply(
            IReadOnlyDictionary<string, Device> devices,
            IEnumerable<ResolvedDeviceSettings> settings,
            List<DiagnosticIssue> warnings)
        {
            foreach (ResolvedDeviceSettings deviceSettings in settings ?? Enumerable.Empty<ResolvedDeviceSettings>())
            {
                if (!devices.TryGetValue(deviceSettings.Device, out Device device)) continue;

                var writes = new List<AttributeWrite>();
                var index = new Dictionary<string, int>(StringComparer.Ordinal);
                List<KeyValuePair<DeviceItem, string>> items = HardwareExecutor.EnumerateDeviceItemPaths(device).ToList();
                List<string> paths = items.Select(i => i.Value).ToList();

                // [INTENT AND RATIONALE] Inline entries come second and replace file values of the same attribute.
                Collect(deviceSettings.Device, items, paths, deviceSettings.FileItems, true, writes, index, warnings);
                Collect(deviceSettings.Device, items, paths, deviceSettings.InlineItems, false, writes, index, warnings);

                Report(MultiPass.Run(writes, Write), warnings);
            }
        }

        private static void Collect(
            string deviceName,
            List<KeyValuePair<DeviceItem, string>> items,
            List<string> paths,
            List<ItemSettingsSpec> entries,
            bool fromFile,
            List<AttributeWrite> writes,
            Dictionary<string, int> index,
            List<DiagnosticIssue> warnings)
        {
            foreach (ItemSettingsSpec entry in entries)
            {
                List<int> found = HardwareItemMatcher.FindItems(paths, entry.Item, preferExactPath: fromFile);
                string owner = TextFormat.Format(OpennessText.Hardware_ItemOwner, deviceName, entry.Item);
                if (found.Count != 1)
                {
                    warnings.AddWarning(
                        found.Count == 0 ? "HARDWARE_ITEM_NOT_FOUND" : "HARDWARE_ITEM_AMBIGUOUS",
                        found.Count == 0
                            ? TextFormat.Format(OpennessText.Hardware_SettingsItemNotFound, owner)
                            : TextFormat.Format(OpennessText.Hardware_SettingsItemAmbiguous, owner, string.Join(", ", found.Select(i => paths[i]))));
                    continue;
                }

                DeviceItem item = items[found[0]].Key;
                Add((IEngineeringObject)item, found[0].ToString(), owner, entry.Attributes, fromFile, writes, index);
                if (entry.Channels == null || entry.Channels.Count == 0) continue;

                List<Channel> channels = item.Channels.Cast<Channel>().ToList();
                foreach (ChannelSettingsSpec spec in entry.Channels)
                {
                    List<int> matches = Enumerable.Range(0, channels.Count)
                        .Where(i => HardwareItemMatcher.ChannelMatches(
                            spec, channels[i].Number, channels[i].Type.ToString(), channels[i].IoType.ToString()))
                        .ToList();
                    string channelOwner = TextFormat.Format(OpennessText.Hardware_ChannelOwner, owner, spec.Number, spec.Type, spec.IoType).TrimEnd();
                    if (matches.Count != 1)
                    {
                        warnings.AddWarning(
                            matches.Count == 0 ? "HARDWARE_CHANNEL_NOT_FOUND" : "HARDWARE_CHANNEL_AMBIGUOUS",
                            matches.Count == 0
                                ? TextFormat.Format(OpennessText.Hardware_ChannelNotFound, channelOwner)
                                : TextFormat.Format(OpennessText.Hardware_ChannelAmbiguous, channelOwner, matches.Count));
                        continue;
                    }
                    Add((IEngineeringObject)channels[matches[0]], $"{found[0]}:{matches[0]}", channelOwner,
                        spec.Attributes, fromFile, writes, index);
                }
            }
        }

        private static void Add(
            IEngineeringObject target,
            string elementKey,
            string owner,
            Dictionary<string, object> attributes,
            bool fromFile,
            List<AttributeWrite> writes,
            Dictionary<string, int> index)
        {
            foreach (KeyValuePair<string, object> pair in attributes ?? new Dictionary<string, object>())
            {
                if (fromFile && !ItemSettingsExclusions.MayApplyFromFile(pair.Key)) continue;

                var write = new AttributeWrite
                {
                    Target = target,
                    Owner = owner,
                    Name = pair.Key,
                    Value = pair.Value,
                    FromFile = fromFile
                };
                string key = elementKey + "|" + pair.Key;
                if (index.TryGetValue(key, out int position))
                {
                    writes[position] = write;
                }
                else
                {
                    index[key] = writes.Count;
                    writes.Add(write);
                }
            }
        }

        /// <returns>Null when the attribute has the wanted value, otherwise the reason it has not.</returns>
        private static string Write(AttributeWrite write)
        {
            try
            {
                object current = write.Target.GetAttribute(write.Name);
                if (!AttributeValueConverter.TryConvert(write.Value, current?.GetType(), out object value, out string error))
                    return error;
                if (Equals(current, value)) return null;
                return EngineeringAttributes.TrySet(write.Target, write.Name, value, out error) ? null : error;
            }
            catch (Exception ex) when (!(ex is NonRecoverableException))
            {
                return ex.Message;
            }
        }

        private static void Report(List<KeyValuePair<AttributeWrite, string>> failed, List<DiagnosticIssue> warnings)
        {
            foreach (var entry in failed.Where(f => !f.Key.FromFile))
                EngineeringAttributes.WarnNotSet(entry.Key.Name, entry.Key.Value, entry.Key.Owner, entry.Value, warnings);

            // [INTENT AND RATIONALE] A settings file lists every writable attribute, so its failures are summarised per element.
            foreach (var element in failed.Where(f => f.Key.FromFile).GroupBy(f => f.Key.Owner))
            {
                warnings.AddWarning("ATTRIBUTE_NOT_SET",
                    TextFormat.Format(OpennessText.Hardware_SettingsNotSet,
                        element.Key, string.Join(", ", element.Select(f => f.Key.Name)), element.First().Value));
            }
        }
    }
}
