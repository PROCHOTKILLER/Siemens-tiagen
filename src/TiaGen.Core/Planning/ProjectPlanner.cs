using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using TiaGen.Core.Manifest;
using TiaGen.Core.Reporting;

namespace TiaGen.Core.Planning
{
    public sealed class PlanOutcome
    {
        public ExecutionPlan Plan { get; set; }
        public List<DiagnosticIssue> Diagnostics { get; set; } = new List<DiagnosticIssue>();
        public bool HasErrors => Diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error);
    }

    public sealed class ProjectPlanner
    {
        private static readonly Regex ValidTiaNameRegex = new Regex(@"^[A-Za-z_][A-Za-z0-9_\- ]{0,127}$", RegexOptions.Compiled);
        private static readonly HashSet<string> AllowedSourceExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".scl", ".udt", ".db", ".awl"
        };

        public PlanOutcome CreatePlan(ProjectManifest manifest, string manifestDirectory)
        {
            var outcome = new PlanOutcome();
            if (manifest == null)
            {
                AddError(outcome, "PLAN_001", "Manifest is null.", "$");
                return outcome;
            }

            // 1. TIA version check (Sprint 1 targets V17+)
            if (manifest.Tia.MajorVersion < 17)
            {
                AddError(outcome, "PLAN_TIA_VERSION",
                    $"TIA Portal major version V{manifest.Tia.MajorVersion} is not supported (minimum V17).",
                    "$.tia.majorVersion");
            }

            // 2. Project validation
            if (string.IsNullOrWhiteSpace(manifest.Project?.Name) || !ValidTiaNameRegex.IsMatch(manifest.Project.Name))
            {
                AddError(outcome, "PLAN_PROJECT_NAME",
                    $"Invalid TIA project name: '{manifest.Project?.Name}'.",
                    "$.project.name");
            }

            string targetDirAbs = null;
            if (string.IsNullOrWhiteSpace(manifest.Project?.TargetDirectory))
            {
                AddError(outcome, "PLAN_TARGET_DIR", "TargetDirectory is required.", "$.project.targetDirectory");
            }
            else
            {
                targetDirAbs = ResolveAbsolute(manifest.Project.TargetDirectory, manifestDirectory);
            }

            string templateAbs = null;
            if (!string.IsNullOrWhiteSpace(manifest.Project?.TemplateArchive))
            {
                templateAbs = ResolveAbsolute(manifest.Project.TemplateArchive, manifestDirectory);
                if (!File.Exists(templateAbs))
                {
                    AddError(outcome, "PLAN_TEMPLATE_MISSING",
                        $"Template archive not found: {templateAbs}",
                        "$.project.templateArchive");
                }
            }

            // 3. Languages validation
            if (manifest.Project?.Languages?.Active == null || manifest.Project.Languages.Active.Count == 0)
            {
                AddError(outcome, "PLAN_LANG_EMPTY", "At least one active project language is required.", "$.project.languages.active");
            }

            // 4. Hardware validation: duplicate device names, duplicate slots, overlapping IO start addresses
            var deviceNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var subnetNames = new HashSet<string>(
                (manifest.Hardware?.Subnets ?? new List<SubnetSpec>())
                    .Where(s => !string.IsNullOrWhiteSpace(s.Name))
                    .Select(s => s.Name),
                StringComparer.OrdinalIgnoreCase);

            foreach (var dev in manifest.Hardware?.Devices ?? new List<DeviceSpec>())
            {
                if (string.IsNullOrWhiteSpace(dev.Name) || !ValidTiaNameRegex.IsMatch(dev.Name))
                {
                    AddError(outcome, "PLAN_HW_DEV_NAME", $"Invalid device name: '{dev.Name}'.", "$.hardware.devices");
                }
                else if (!deviceNames.Add(dev.Name))
                {
                    AddError(outcome, "PLAN_HW_DEV_DUP", $"Duplicate device name: '{dev.Name}'.", "$.hardware.devices");
                }

                if (string.IsNullOrWhiteSpace(dev.TypeIdentifier))
                {
                    AddError(outcome, "PLAN_HW_TYPEID", $"Device '{dev.Name}' is missing TypeIdentifier.", $"$.hardware.devices[{dev.Name}]");
                }

                if (dev.Ip != null && !string.IsNullOrWhiteSpace(dev.Ip.Subnet) && !subnetNames.Contains(dev.Ip.Subnet))
                {
                    AddError(outcome, "PLAN_HW_SUBNET_REF",
                        $"Device '{dev.Name}' references undefined subnet '{dev.Ip.Subnet}'.",
                        $"$.hardware.devices[{dev.Name}].ip.subnet");
                }

                if (dev.Security != null)
                {
                    ValidateDeviceSecurity(outcome, dev);
                }

                var usedSlots = new HashSet<int>();
                var inputRanges = new List<(int start, int end, string module)>();
                var outputRanges = new List<(int start, int end, string module)>();

                foreach (var mod in dev.Modules ?? new List<ModuleSpec>())
                {
                    if (!usedSlots.Add(mod.Slot))
                    {
                        AddError(outcome, "PLAN_HW_SLOT_CONFLICT",
                            $"Duplicate slot {mod.Slot} on device '{dev.Name}' (module '{mod.Name}').",
                            $"$.hardware.devices[{dev.Name}].modules");
                    }

                    if (mod.StartAddressIn.HasValue)
                    {
                        int len = Math.Max(1, mod.ByteLengthIn ?? 2);
                        inputRanges.Add((mod.StartAddressIn.Value, mod.StartAddressIn.Value + len - 1, mod.Name));
                    }
                    if (mod.StartAddressOut.HasValue)
                    {
                        int len = Math.Max(1, mod.ByteLengthOut ?? 2);
                        outputRanges.Add((mod.StartAddressOut.Value, mod.StartAddressOut.Value + len - 1, mod.Name));
                    }
                }

                CheckAddressOverlaps(outcome, dev.Name, "Input", inputRanges);
                CheckAddressOverlaps(outcome, dev.Name, "Output", outputRanges);
            }

            // 5. PLC target and external sources validation (ordered: UDT -> DB -> SCL/AWL)
            if (manifest.Plc != null && !string.IsNullOrWhiteSpace(manifest.Plc.TargetDevice))
            {
                if (deviceNames.Count > 0 && !deviceNames.Contains(manifest.Plc.TargetDevice))
                {
                    AddError(outcome, "PLAN_PLC_TARGET",
                        $"PLC targetDevice '{manifest.Plc.TargetDevice}' not found in hardware.devices.",
                        "$.plc.targetDevice");
                }
            }

            var resolvedSources = new List<ResolvedSourceItem>();
            foreach (var src in manifest.Plc?.Sources ?? new List<ExternalSourceSpec>())
            {
                string absFile = ResolveAbsolute(src.File, manifestDirectory);
                string ext = Path.GetExtension(absFile);
                if (!AllowedSourceExts.Contains(ext))
                {
                    AddError(outcome, "PLAN_SRC_EXT",
                        $"Unsupported external source extension '{ext}' for '{src.File}'. TIA Openness allows only .scl, .udt, .db, .awl.",
                        "$.plc.sources");
                    continue;
                }
                if (!File.Exists(absFile))
                {
                    AddError(outcome, "PLAN_SRC_MISSING",
                        $"External source file not found: {absFile}",
                        "$.plc.sources");
                    continue;
                }

                resolvedSources.Add(new ResolvedSourceItem
                {
                    Kind = src.Kind ?? ext.TrimStart('.'),
                    SourceName = Path.GetFileName(absFile),
                    AbsolutePath = absFile,
                    TargetGroup = src.TargetGroup,
                    KeepOnError = src.KeepOnError
                });
            }

            // Ensure UDTs are generated before DBs and SCL blocks
            resolvedSources = resolvedSources
                .OrderBy(s => SourceOrderRank(s.Kind))
                .ToList();

            // 6. Validate Tag names (no leading/trailing whitespace)
            var seenTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var table in manifest.Plc?.TagTables ?? new List<TagTableSpec>())
            {
                foreach (var tag in table.Tags ?? new List<TagSpec>())
                {
                    if (string.IsNullOrWhiteSpace(tag.Name) || tag.Name.Trim() != tag.Name)
                    {
                        AddError(outcome, "PLAN_TAG_NAME", $"Invalid PLC tag name: '{tag.Name}'.", $"$.plc.tagTables[{table.Name}]");
                    }
                    else if (!seenTags.Add(tag.Name))
                    {
                        AddError(outcome, "PLAN_TAG_DUP", $"Duplicate PLC tag name: '{tag.Name}'.", $"$.plc.tagTables[{table.Name}]");
                    }
                }
            }

            string extAp = $".ap{manifest.Tia.MajorVersion}";
            string projectFile = (targetDirAbs != null && !string.IsNullOrWhiteSpace(manifest.Project?.Name))
                ? Path.Combine(targetDirAbs, manifest.Project.Name, manifest.Project.Name + extAp)
                : null;

            outcome.Plan = new ExecutionPlan
            {
                TiaMajorVersion = manifest.Tia.MajorVersion,
                ProjectName = manifest.Project?.Name,
                TargetDirectoryAbsolute = targetDirAbs,
                ExpectedProjectFileAbsolute = projectFile,
                TemplateArchiveAbsolute = templateAbs,
                Manifest = manifest,
                ResolvedSources = resolvedSources
            };

            return outcome;
        }

        private static void ValidateDeviceSecurity(PlanOutcome outcome, DeviceSpec dev)
        {
            var sec = dev.Security;
            string access = sec.AccessLevel ?? "FullAccess";
            bool isOpenAccess =
                string.Equals(access, "FullAccess", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(access, "FullAccessIncludingFailsafe", StringComparison.OrdinalIgnoreCase);

            if (!isOpenAccess && string.IsNullOrWhiteSpace(sec.FullAccessPassword))
            {
                AddError(outcome, "PLAN_HW_SEC_PWD",
                    $"Device '{dev.Name}' uses accessLevel '{access}', which requires a non-empty fullAccessPassword in TIA V17.",
                    $"$.hardware.devices[{dev.Name}].security.fullAccessPassword");
            }

            if (string.Equals(sec.MasterSecretMode, "Protect", StringComparison.OrdinalIgnoreCase) &&
                string.IsNullOrWhiteSpace(sec.MasterSecretPassword))
            {
                AddError(outcome, "PLAN_HW_MASTER_SECRET_PWD",
                    $"Device '{dev.Name}' uses masterSecretMode 'Protect', which requires a non-empty masterSecretPassword.",
                    $"$.hardware.devices[{dev.Name}].security.masterSecretPassword");
            }
        }

        private static int SourceOrderRank(string kind)
        {
            if (string.Equals(kind, "udt", StringComparison.OrdinalIgnoreCase)) return 0;
            if (string.Equals(kind, "db", StringComparison.OrdinalIgnoreCase)) return 1;
            if (string.Equals(kind, "ob", StringComparison.OrdinalIgnoreCase)) return 3;
            return 2;
        }

        private static void CheckAddressOverlaps(
            PlanOutcome outcome,
            string deviceName,
            string direction,
            List<(int start, int end, string module)> ranges)
        {
            var sorted = ranges.OrderBy(r => r.start).ToList();
            for (int i = 1; i < sorted.Count; i++)
            {
                var prev = sorted[i - 1];
                var curr = sorted[i];
                if (curr.start <= prev.end)
                {
                    AddError(outcome, "PLAN_HW_IO_OVERLAP",
                        $"Overlapping {direction} IO address on '{deviceName}': '{prev.module}' ({prev.start}..{prev.end}) overlaps '{curr.module}' ({curr.start}..{curr.end}).",
                        $"$.hardware.devices[{deviceName}].modules");
                }
            }
        }

        private static string ResolveAbsolute(string path, string baseDir)
        {
            if (Path.IsPathRooted(path)) return Path.GetFullPath(path);
            return Path.GetFullPath(Path.Combine(baseDir ?? Environment.CurrentDirectory, path));
        }

        private static void AddError(PlanOutcome outcome, string code, string message, string path)
        {
            outcome.Diagnostics.Add(new DiagnosticIssue
            {
                Code = code,
                Severity = DiagnosticSeverity.Error,
                Message = message,
                Path = path
            });
        }
    }
}
