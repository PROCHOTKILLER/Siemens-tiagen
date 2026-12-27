using System.Collections.Generic;
using System.IO;
using TiaGen.Core.Hardware;
using TiaGen.Core.Localization;
using TiaGen.Core.Manifest;
using TiaGen.Core.Reporting;
using TiaGen.Core.Resources;
using static TiaGen.Core.Planning.PlanningHelpers;

namespace TiaGen.Core.Planning
{
    /// <summary>devices[].itemSettings and devices[].itemSettingsFile.</summary>
    internal static class DeviceSettingsValidator
    {
        public static List<ResolvedDeviceSettings> Validate(
            PlanOutcome outcome, IEnumerable<DeviceSpec> devices, string manifestDirectory)
        {
            var resolved = new List<ResolvedDeviceSettings>();
            foreach (var device in devices ?? new List<DeviceSpec>())
            {
                var path = $"$.hardware.devices[{device.Name}]";
                var settings = new ResolvedDeviceSettings { Device = device.Name };

                foreach (var item in device.ItemSettings ?? new List<ItemSettingsSpec>())
                {
                    if (ValidateItem(outcome, item, path + ".itemSettings"))
                        settings.InlineItems.Add(item);
                }

                if (!string.IsNullOrWhiteSpace(device.ItemSettingsFile))
                {
                    ReadFile(outcome, device, manifestDirectory, path, settings);
                }
                else if (!string.IsNullOrWhiteSpace(device.ItemSettingsDevice))
                {
                    AddError(outcome, "PLAN_HW_SETTINGS_DEVICE",
                        CoreText.Device_SettingsDeviceWithoutFile, path + ".itemSettingsDevice");
                }

                if (settings.InlineItems.Count > 0 || settings.FileItems.Count > 0)
                    resolved.Add(settings);
            }
            return resolved;
        }

        private static void ReadFile(
            PlanOutcome outcome, DeviceSpec device, string manifestDirectory, string path, ResolvedDeviceSettings settings)
        {
            var file = ResolveAbsolute(device.ItemSettingsFile, manifestDirectory);
            if (!File.Exists(file))
            {
                AddError(outcome, "PLAN_HW_SETTINGS_FILE",
                    TextFormat.Format(CoreText.Device_SettingsFileNotFound, device.ItemSettingsFile), path + ".itemSettingsFile");
                return;
            }

            var source = string.IsNullOrWhiteSpace(device.ItemSettingsDevice) ? device.Name : device.ItemSettingsDevice;
            if (!HardwareExportReader.TryRead(file, source, out var items, out var error))
            {
                AddError(outcome, "PLAN_HW_SETTINGS_FILE", TextFormat.Format(CoreText.Device_SettingsReadError, error), path + ".itemSettingsFile");
                return;
            }

            settings.SourceFile = file;
            settings.SourceDevice = source;
            settings.FileItems = items;
            if (items.Count == 0)
            {
                outcome.Diagnostics.AddWarning("PLAN_HW_SETTINGS_EMPTY",
                    TextFormat.Format(CoreText.Device_SettingsNoAttributes, source),
                    path + ".itemSettingsFile");
            }
        }

        private static bool ValidateItem(PlanOutcome outcome, ItemSettingsSpec item, string path)
        {
            if (string.IsNullOrWhiteSpace(item?.Item))
            {
                AddError(outcome, "PLAN_HW_SETTINGS_ITEM", CoreText.Device_SettingsItemRequired, path);
                return false;
            }

            bool valid = ValidateAttributes(outcome, item.Attributes, path);
            foreach (var channel in item.Channels ?? new List<ChannelSettingsSpec>())
            {
                if (channel?.Number == null || channel.Number < 0)
                {
                    AddError(outcome, "PLAN_HW_SETTINGS_CHANNEL",
                        TextFormat.Format(CoreText.Device_SettingsChannelNumber, item.Item), path);
                    valid = false;
                    continue;
                }
                valid &= ValidateAttributes(outcome, channel.Attributes, path);
            }
            return valid;
        }

        private static bool ValidateAttributes(PlanOutcome outcome, Dictionary<string, object> attributes, string path)
        {
            bool valid = true;
            foreach (var pair in attributes ?? new Dictionary<string, object>())
            {
                if (ItemSettingsExclusions.IsSecret(pair.Key))
                {
                    AddError(outcome, "PLAN_HW_SETTINGS_SECRET",
                        TextFormat.Format(CoreText.Device_SettingsSecretAttribute, pair.Key), path);
                    valid = false;
                }
                else if (!IsScalar(pair.Value))
                {
                    AddError(outcome, "PLAN_HW_SETTINGS_VALUE",
                        TextFormat.Format(CoreText.Device_SettingsAttributeValue, pair.Key), path);
                    valid = false;
                }
            }
            return valid;
        }
    }
}
