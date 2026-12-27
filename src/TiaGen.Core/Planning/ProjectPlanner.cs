using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TiaGen.Core.Manifest;
using TiaGen.Core.Resources;
using static TiaGen.Core.Planning.PlanningHelpers;

namespace TiaGen.Core.Planning
{
    public sealed class ProjectPlanner
    {
        public const string ProjectLibraryAlias = "ProjectLibrary";

        public PlanOutcome CreatePlan(ProjectManifest manifest, string manifestDirectory)
        {
            var outcome = new PlanOutcome();
            if (manifest == null)
            {
                AddError(outcome, "PLAN_001", CoreText.Plan_ManifestNull, "$");
                return outcome;
            }

            // [WARNINGS AND CONSEQUENCES] Validators run in this order; it defines the order of the diagnostics.

            // 1-3. TIA version, project and languages
            ProjectSettingsValidator.Validate(outcome, manifest, manifestDirectory,
                out string targetDirAbs, out string templateAbs, out List<string> graphicsFiles);

            // 4. Global Libraries validation
            var resolvedLibraries = GlobalLibraryValidator.Validate(outcome, manifest.Libraries, manifestDirectory, out HashSet<string> libraryAliases);

            // 5. Hardware validation: CAx/AML strategy, devices, groups, slots, IO overlaps, PROFINET IoSystems
            string amlImportAbs = HardwareStrategyValidator.Validate(outcome, manifest.Hardware, manifestDirectory, out bool hasAmlImport);

            var subnetNames = new HashSet<string>(
                (manifest.Hardware?.Subnets ?? new List<SubnetSpec>())
                    .Where(s => !string.IsNullOrWhiteSpace(s.Name))
                    .Select(s => s.Name),
                StringComparer.OrdinalIgnoreCase);

            var deviceNames = DeviceValidator.Validate(outcome, manifest.Hardware?.Devices, libraryAliases, subnetNames, hasAmlImport);

            var deviceSettings = DeviceSettingsValidator.Validate(outcome, manifest.Hardware?.Devices, manifestDirectory);
            DriveValidator.Validate(outcome, manifest.Hardware?.Devices);

            // Validate PROFINET IO-Systems
            IoSystemValidator.Validate(outcome, manifest.Hardware?.IoSystems, deviceNames, subnetNames, hasAmlImport);

            // 6. Multi-PLC planning (combines legacy $.plc and $.plcs)
            var resolvedPlcs = PlcValidator.Validate(outcome, manifest, deviceNames, libraryAliases, hasAmlImport, manifestDirectory);

            // 7. HMI planning ($.hmis)
            var resolvedHmis = HmiValidator.Validate(outcome, manifest.Hmis, deviceNames, libraryAliases, hasAmlImport, manifestDirectory);

            string extAp = $".ap{manifest.Tia.MajorVersion}";
            string projectFile = (targetDirAbs != null && !string.IsNullOrWhiteSpace(manifest.Project?.Name))
                ? Path.Combine(targetDirAbs, manifest.Project.Name, manifest.Project.Name + extAp)
                : null;

            ResolvedPlcPlan primaryPlc = resolvedPlcs.FirstOrDefault();

            outcome.Plan = new ExecutionPlan
            {
                TiaMajorVersion = manifest.Tia.MajorVersion,
                ProjectName = manifest.Project?.Name,
                TargetDirectoryAbsolute = targetDirAbs,
                ExpectedProjectFileAbsolute = projectFile,
                TemplateArchiveAbsolute = templateAbs,
                AmlImportFileAbsolute = amlImportAbs,
                Manifest = manifest,
                GraphicsFiles = graphicsFiles,
                ResolvedDeviceSettings = deviceSettings,
                ResolvedLibraries = resolvedLibraries,
                ResolvedLibraryImports = primaryPlc?.ResolvedLibraryImports ?? new List<LibraryImportSpec>(),
                ResolvedSources = primaryPlc?.ResolvedSources ?? new List<ResolvedSourceItem>(),
                ResolvedTechnologyObjects = primaryPlc?.ResolvedTechnologyObjects ?? new List<ResolvedTechnologyObjectSpec>(),
                ResolvedPlcs = resolvedPlcs,
                ResolvedHmis = resolvedHmis
            };

            return outcome;
        }
    }
}
