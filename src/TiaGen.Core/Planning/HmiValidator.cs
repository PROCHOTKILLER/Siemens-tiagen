using System;
using System.Collections.Generic;
using TiaGen.Core.Localization;
using TiaGen.Core.Manifest;
using TiaGen.Core.Resources;
using static TiaGen.Core.Planning.PlanningHelpers;

namespace TiaGen.Core.Planning
{
    /// <summary>Plans every HMI configuration ($.hmis).</summary>
    internal static class HmiValidator
    {
        public static List<ResolvedHmiPlan> Validate(
            PlanOutcome outcome,
            List<HmiOptions> hmis,
            HashSet<string> deviceNames,
            HashSet<string> validAliases,
            bool hasAmlImport,
            string manifestDirectory)
        {
            var resolved = new List<ResolvedHmiPlan>();
            if (hmis == null || hmis.Count == 0) return resolved;

            var seenTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < hmis.Count; i++)
            {
                var hmi = hmis[i];
                string basePath = $"$.hmis[{i}]";
                if (hmi == null) continue;

                if (string.IsNullOrWhiteSpace(hmi.TargetDevice))
                {
                    AddError(outcome, "PLAN_HMI_TARGET_REQUIRED",
                        CoreText.Hmi_TargetDeviceRequired,
                        basePath + ".targetDevice");
                }
                else
                {
                    if (!seenTargets.Add(hmi.TargetDevice))
                    {
                        AddError(outcome, "PLAN_HMI_DUP_TARGET",
                            TextFormat.Format(CoreText.Hmi_DuplicateTargetDevice, hmi.TargetDevice),
                            basePath + ".targetDevice");
                    }

                    if (!hasAmlImport && deviceNames.Count > 0 && !deviceNames.Contains(hmi.TargetDevice))
                    {
                        AddError(outcome, "PLAN_HMI_TARGET",
                            TextFormat.Format(CoreText.Hmi_TargetDeviceNotFound, hmi.TargetDevice),
                            basePath + ".targetDevice");
                    }
                }

                // 1. Validate HMI Library Imports
                var resolvedLibs = HmiLibraryImportValidator.ValidateAndOrder(outcome, hmi.LibraryImports, validAliases, basePath);

                // 2. Validate HMI XML Imports
                var resolvedXmls = HmiXmlImportValidator.ValidateAndOrder(outcome, hmi.XmlImports, manifestDirectory, basePath);

                // 3-5. Declarative connections, tag tables and text lists
                HmiDataValidator.Validate(outcome, hmi, basePath);

                // 6. Validate declarative HMI templates, popups, and screens
                HmiScreenValidator.Validate(outcome, hmi.Templates, basePath + ".templates", CoreText.Hmi_KindTemplate);
                HmiScreenValidator.Validate(outcome, hmi.Popups, basePath + ".popups", CoreText.Hmi_KindPopup);
                HmiScreenValidator.Validate(outcome, hmi.Screens, basePath + ".screens", CoreText.Hmi_KindScreen);

                resolved.Add(new ResolvedHmiPlan
                {
                    TargetDevice = hmi.TargetDevice,
                    Options = hmi,
                    ResolvedLibraryImports = resolvedLibs,
                    ResolvedXmlImports = resolvedXmls
                });
            }

            return resolved;
        }
    }
}
