using System;
using System.Collections.Generic;
using System.IO;
using TiaGen.Core.Manifest;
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
                    $"Unsupported hardware strategy '{hwStrategy}'. Allowed: OpennessApi, Aml.",
                    "$.hardware.strategy");
            }

            string amlImportAbs = null;
            hasAmlImport = !string.IsNullOrWhiteSpace(hardware?.AmlImportFile);
            if (isAmlStrategy && !hasAmlImport)
            {
                AddError(outcome, "PLAN_HW_AML_REQUIRED",
                    "hardware.amlImportFile is required when hardware.strategy is 'Aml'.",
                    "$.hardware.amlImportFile");
            }
            if (hasAmlImport)
            {
                amlImportAbs = ResolveAbsolute(hardware.AmlImportFile, manifestDirectory);
                if (!string.Equals(Path.GetExtension(amlImportAbs), ".aml", StringComparison.OrdinalIgnoreCase))
                {
                    AddError(outcome, "PLAN_HW_AML_EXT",
                        $"Unsupported CAx/AML file extension '{Path.GetExtension(amlImportAbs)}'. Expected '.aml'.",
                        "$.hardware.amlImportFile");
                }
                else if (!File.Exists(amlImportAbs))
                {
                    AddError(outcome, "PLAN_HW_AML_MISSING",
                        $"CAx/AML file not found: {amlImportAbs}",
                        "$.hardware.amlImportFile");
                }

                string amlOpt = string.IsNullOrWhiteSpace(hardware.AmlImportOptions)
                    ? "OverwriteTiaDevice"
                    : hardware.AmlImportOptions;
                if (!AllowedAmlImportOptions.Contains(amlOpt))
                {
                    AddError(outcome, "PLAN_HW_AML_OPTION",
                        $"Invalid amlImportOptions '{amlOpt}'. Allowed: OverwriteTiaDevice, RetainTiaDevice, MoveToParkingLot.",
                        "$.hardware.amlImportOptions");
                }
            }

            return amlImportAbs;
        }
    }
}
