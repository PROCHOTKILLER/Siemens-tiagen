using System;
using System.Collections.Generic;
using System.IO;
using TiaGen.Core.Localization;
using TiaGen.Core.Manifest;
using TiaGen.Core.Resources;
using static TiaGen.Core.Planning.PlanningHelpers;

namespace TiaGen.Core.Planning
{
    /// <summary>Hardware strategy and CAx/AML import settings.</summary>
    internal static class HardwareStrategyValidator
    {
        private static readonly HashSet<string> AllowedAmlImportOptions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "OverwriteTiaDevice", "RetainTiaDevice", "MoveToParkingLot"
        };

        /// <summary>Returns the absolute AML import path, or null when no file is configured.</summary>
        public static string Validate(
            PlanOutcome outcome,
            HardwareOptions hardware,
            string manifestDirectory,
            out bool hasAmlImport)
        {
            string hwStrategy = string.IsNullOrWhiteSpace(hardware?.Strategy)
                ? "OpennessApi"
                : hardware.Strategy;

            bool isAmlStrategy = string.Equals(hwStrategy, "Aml", StringComparison.OrdinalIgnoreCase);
            bool isOpennessStrategy = string.Equals(hwStrategy, "OpennessApi", StringComparison.OrdinalIgnoreCase);
            if (!isAmlStrategy && !isOpennessStrategy)
            {
                AddError(outcome, "PLAN_HW_STRATEGY",
                    TextFormat.Format(CoreText.Plan_UnsupportedHardwareStrategy, hwStrategy),
                    "$.hardware.strategy");
            }

            string amlImportAbs = null;
            hasAmlImport = !string.IsNullOrWhiteSpace(hardware?.AmlImportFile);
            if (isAmlStrategy && !hasAmlImport)
            {
                AddError(outcome, "PLAN_HW_AML_REQUIRED",
                    CoreText.Plan_AmlFileRequired,
                    "$.hardware.amlImportFile");
            }
            if (hasAmlImport)
            {
                amlImportAbs = ResolveAbsolute(hardware.AmlImportFile, manifestDirectory);
                if (!string.Equals(Path.GetExtension(amlImportAbs), ".aml", StringComparison.OrdinalIgnoreCase))
                {
                    AddError(outcome, "PLAN_HW_AML_EXT",
                        TextFormat.Format(CoreText.Plan_AmlExtension, Path.GetExtension(amlImportAbs)),
                        "$.hardware.amlImportFile");
                }
                else if (!File.Exists(amlImportAbs))
                {
                    AddError(outcome, "PLAN_HW_AML_MISSING",
                        TextFormat.Format(CoreText.Plan_AmlNotFound, amlImportAbs),
                        "$.hardware.amlImportFile");
                }

                string amlOpt = string.IsNullOrWhiteSpace(hardware.AmlImportOptions)
                    ? "OverwriteTiaDevice"
                    : hardware.AmlImportOptions;
                if (!AllowedAmlImportOptions.Contains(amlOpt))
                {
                    AddError(outcome, "PLAN_HW_AML_OPTION",
                        TextFormat.Format(CoreText.Plan_AmlImportOptions, amlOpt),
                        "$.hardware.amlImportOptions");
                }
            }

            return amlImportAbs;
        }
    }
}
