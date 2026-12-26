using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using Siemens.Engineering;
using Siemens.Engineering.HW;
using Siemens.Engineering.MC.Drives;
using TiaGen.Core.Hardware;
using TiaGen.Core.Manifest;
using TiaGen.Core.Reporting;

namespace TiaGen.Openness.Executors
{
    /// <summary>devices[].drive: main telegram and p-parameters of the Startdrive drive object.</summary>
    internal static class DriveConfigurator
    {
        public static void Apply(Device device, DriveSpec spec, List<DiagnosticIssue> warnings)
        {
            List<DriveObject> drives = FindDriveObjects(device);
            if (drives.Count == 0)
            {
                throw new InvalidOperationException(
                    $"Device '{device.Name}' has a 'drive' section but no Startdrive drive object " +
                    "(is Startdrive installed and is this a drive, not a GSD device?).");
            }
            if (drives.Count > 1)
            {
                warnings.AddWarning("DRIVE_OBJECT_AMBIGUOUS",
                    $"Device '{device.Name}' has {drives.Count} drive objects; the 'drive' section was not written.");
                return;
            }

            DriveObject drive = drives[0];
            if (spec.Telegram != null) ApplyTelegram(device.Name, drive, spec.Telegram, warnings);
            ApplyParameters(device.Name, drive, spec.Parameters, warnings);
        }

        private static List<DriveObject> FindDriveObjects(Device device)
        {
            var drives = new List<DriveObject>();
            foreach (DeviceItem item in HardwareExecutor.EnumerateAllDeviceItems(device))
            {
                DriveObjectContainer container = item.GetService<DriveObjectContainer>();
                if (container == null) continue;

                foreach (DriveObject drive in container.DriveObjects)
                {
                    if (!drives.Any(known => known.Equals(drive))) drives.Add(drive);
                }
            }
            return drives;
        }

        private static Telegram FindMainTelegram(DriveObject drive)
        {
            List<Telegram> telegrams = drive.Telegrams.Cast<Telegram>().ToList();
            return telegrams.FirstOrDefault(t => t.Type.ToString().IndexOf("Main", StringComparison.OrdinalIgnoreCase) >= 0)
                ?? telegrams.FirstOrDefault();
        }

        private static void ApplyTelegram(
            string deviceName, DriveObject drive, DriveTelegramSpec spec, List<DiagnosticIssue> warnings)
        {
            Telegram telegram = FindMainTelegram(drive);
            if (telegram == null)
            {
                warnings.AddWarning("DRIVE_TELEGRAM_NOT_SET", $"Device '{deviceName}': the drive has no telegram.");
                return;
            }

            if (telegram.TelegramNumber != spec.Number)
            {
                string error = SetProperty(telegram, "TelegramNumber", spec.Number);
                if (error != null)
                {
                    warnings.AddWarning("DRIVE_TELEGRAM_NOT_SET",
                        $"Device '{deviceName}': telegram {spec.Number} was not set ({error}); addresses were not changed.");
                    return;
                }
                telegram = FindMainTelegram(drive);
            }

            SetStartAddress(deviceName, telegram, AddressIoType.Input, spec.StartAddressIn, warnings);
            SetStartAddress(deviceName, telegram, AddressIoType.Output, spec.StartAddressOut, warnings);
        }

        private static void SetStartAddress(
            string deviceName, Telegram telegram, AddressIoType ioType, int? start, List<DiagnosticIssue> warnings)
        {
            if (!start.HasValue) return;

            Address address = telegram?.Addresses.Cast<Address>().FirstOrDefault(a => a.IoType == ioType);
            string error = address == null ? $"the telegram has no {ioType} address" : null;
            if (address != null && address.StartAddress != start.Value)
            {
                try
                {
                    address.StartAddress = start.Value;
                }
                catch (Exception ex) when (!(ex is NonRecoverableException))
                {
                    error = ex.Message;
                }
            }

            if (error != null)
            {
                warnings.AddWarning("DRIVE_TELEGRAM_NOT_SET",
                    $"Device '{deviceName}': {ioType} start address {start} was not set ({error}).");
            }
        }

        private static void ApplyParameters(
            string deviceName, DriveObject drive, List<DriveParameterSpec> specs, List<DiagnosticIssue> warnings)
        {
            if (specs == null || specs.Count == 0) return;

            var byName = new Dictionary<string, DriveParameter>(StringComparer.OrdinalIgnoreCase);
            foreach (DriveParameter parameter in drive.Parameters)
                byName[parameter.Name] = parameter;

            var present = new List<DriveParameterSpec>();
            foreach (DriveParameterSpec spec in specs)
            {
                if (byName.ContainsKey(spec.Name)) present.Add(spec);
                else
                {
                    warnings.AddWarning("DRIVE_PARAMETER_NOT_FOUND",
                        $"Device '{deviceName}': drive parameter '{spec.Name}' does not exist.");
                }
            }

            // One parameter can unlock or re-range another, hence several passes.
            foreach (var failed in MultiPass.Run(present, spec => Write(byName[spec.Name], spec.Value)))
            {
                warnings.AddWarning("DRIVE_PARAMETER_NOT_SET",
                    $"Device '{deviceName}': '{failed.Key.Name}' = '{failed.Key.Value}' was not set ({failed.Value}).");
            }
        }

        private static string Write(DriveParameter parameter, object wanted)
        {
            try
            {
                object current = parameter.Value;
                if (!AttributeValueConverter.TryConvert(wanted, current?.GetType(), out object value, out string error))
                    return error;
                return Equals(current, value) ? null : SetProperty(parameter, "Value", value);
            }
            catch (Exception ex) when (!(ex is NonRecoverableException))
            {
                return ex.Message;
            }
        }

        /// <summary>
        /// The setters of Telegram and DriveParameter are not in the V17 documentation shipped with TiaGen,
        /// so they are bound at run time; a missing setter becomes a warning instead of a build break.
        /// </summary>
        private static string SetProperty(object target, string name, object value)
        {
            PropertyInfo property = target.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public);
            if (property?.GetSetMethod() == null)
            {
                return EngineeringAttributes.TrySet(target as IEngineeringObject, name, value, out string refused)
                    ? null
                    : refused;
            }

            try
            {
                property.SetValue(target, property.PropertyType.IsInstanceOfType(value)
                    ? value
                    : Convert.ChangeType(value, property.PropertyType, CultureInfo.InvariantCulture));
                return null;
            }
            catch (TargetInvocationException ex) when (ex.InnerException != null)
            {
                if (ex.InnerException is NonRecoverableException)
                    ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
                return ex.InnerException.Message;
            }
            catch (Exception ex) when (!(ex is NonRecoverableException))
            {
                return ex.Message;
            }
        }
    }
}
