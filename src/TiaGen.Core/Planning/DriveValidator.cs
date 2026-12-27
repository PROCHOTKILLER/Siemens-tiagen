using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using TiaGen.Core.Localization;
using TiaGen.Core.Manifest;
using TiaGen.Core.Resources;
using static TiaGen.Core.Planning.PlanningHelpers;

namespace TiaGen.Core.Planning
{
    /// <summary>devices[].drive: telegram and writable (p) parameters.</summary>
    internal static class DriveValidator
    {
        private static readonly Regex ParameterName = new Regex(@"^p[0-9]+(\[[0-9]+\])?\z", RegexOptions.Compiled);

        public static void Validate(PlanOutcome outcome, IEnumerable<DeviceSpec> devices)
        {
            foreach (var device in devices ?? new List<DeviceSpec>())
            {
                if (device.Drive == null) continue;
                var path = $"$.hardware.devices[{device.Name}].drive";

                var telegram = device.Drive.Telegram;
                if (telegram != null)
                {
                    if (telegram.Number <= 0)
                        AddError(outcome, "PLAN_DRIVE_TELEGRAM", CoreText.Drive_TelegramNumber, path + ".telegram.number");
                    if (telegram.StartAddressIn < 0 || telegram.StartAddressOut < 0)
                        AddError(outcome, "PLAN_DRIVE_ADDRESS", CoreText.Drive_TelegramAddress, path + ".telegram");
                }

                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var parameter in device.Drive.Parameters ?? new List<DriveParameterSpec>())
                {
                    var name = parameter?.Name;
                    if (name == null || !ParameterName.IsMatch(name))
                    {
                        AddError(outcome, "PLAN_DRIVE_PARAM_NAME",
                            TextFormat.Format(CoreText.Drive_InvalidParameter, name),
                            path + ".parameters");
                    }
                    else if (!seen.Add(name))
                    {
                        AddError(outcome, "PLAN_DRIVE_PARAM_DUP", TextFormat.Format(CoreText.Drive_DuplicateParameter, name), path + ".parameters");
                    }
                    else if (!IsScalar(parameter.Value))
                    {
                        AddError(outcome, "PLAN_DRIVE_PARAM_VALUE",
                            TextFormat.Format(CoreText.Drive_ParameterValue, name), path + ".parameters");
                    }
                }
            }
        }
    }
}
