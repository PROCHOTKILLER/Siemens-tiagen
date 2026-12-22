using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using TiaGen.Core.Lad;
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
        public const string ProjectLibraryAlias = "ProjectLibrary";

        private static readonly Regex ValidTiaNameRegex = new Regex(@"^[A-Za-z_][A-Za-z0-9_\- ]{0,127}$", RegexOptions.Compiled);
        private static readonly HashSet<string> AllowedSourceExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".scl", ".udt", ".db", ".awl", ".xml", ".json"
        };
        private static readonly HashSet<string> AllowedLibraryExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".al15", ".al15_1", ".al16", ".al17", ".al18", ".al19"
        };
        private static readonly HashSet<string> AllowedLibraryTargetKinds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Udt", "TagTable", "BlockGroup", "Block"
        };
        private static readonly HashSet<string> AllowedIfExistsPolicies = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Replace", "Skip", "Fail"
        };
        private static readonly HashSet<string> AllowedAmlImportOptions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "OverwriteTiaDevice", "RetainTiaDevice", "MoveToParkingLot"
        };

        public PlanOutcome CreatePlan(ProjectManifest manifest, string manifestDirectory)
        {
            var outcome = new PlanOutcome();
            if (manifest == null)
            {
                AddError(outcome, "PLAN_001", "Manifest is null.", "$");
                return outcome;
            }

            // 1. TIA version check (minimum supported: TIA Portal V17)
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

            // 4. Global Libraries validation
            var resolvedLibraries = new List<ResolvedLibraryReference>();
            var libraryAliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                ProjectLibraryAlias
            };

            foreach (var lib in manifest.Libraries ?? new List<LibraryReference>())
            {
                if (string.IsNullOrWhiteSpace(lib.Alias))
                {
                    AddError(outcome, "PLAN_LIB_ALIAS", "Library alias is required.", "$.libraries");
                    continue;
                }

                if (string.Equals(lib.Alias, ProjectLibraryAlias, StringComparison.OrdinalIgnoreCase))
                {
                    AddError(outcome, "PLAN_LIB_ALIAS_RESERVED",
                        $"Library alias '{ProjectLibraryAlias}' is reserved for the active project's built-in ProjectLibrary.",
                        "$.libraries");
                    continue;
                }

                if (!libraryAliases.Add(lib.Alias))
                {
                    AddError(outcome, "PLAN_LIB_ALIAS_DUP", $"Duplicate library alias: '{lib.Alias}'.", "$.libraries");
                    continue;
                }

                string openMode = string.IsNullOrWhiteSpace(lib.OpenMode) ? "ReadOnly" : lib.OpenMode;
                if (!string.Equals(openMode, "ReadOnly", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(openMode, "ReadWrite", StringComparison.OrdinalIgnoreCase))
                {
                    AddError(outcome, "PLAN_LIB_OPENMODE",
                        $"Unsupported library openMode '{openMode}' for '{lib.Alias}'. Allowed: ReadOnly, ReadWrite.",
                        $"$.libraries[{lib.Alias}].openMode");
                }

                if (string.IsNullOrWhiteSpace(lib.Path))
                {
                    AddError(outcome, "PLAN_LIB_PATH", $"Library '{lib.Alias}' is missing path.", $"$.libraries[{lib.Alias}].path");
                    continue;
                }

                string absLibPath = ResolveAbsolute(lib.Path, manifestDirectory);
                string libExt = Path.GetExtension(absLibPath);
                if (!AllowedLibraryExts.Contains(libExt))
                {
                    AddError(outcome, "PLAN_LIB_EXT",
                        $"Unsupported global library extension '{libExt}' for '{lib.Alias}'. Use an unpacked TIA library file (e.g. .al17); extract .zal17 archives first.",
                        $"$.libraries[{lib.Alias}].path");
                    continue;
                }

                if (!File.Exists(absLibPath))
                {
                    AddError(outcome, "PLAN_LIB_MISSING",
                        $"Global library file not found: {absLibPath}",
                        $"$.libraries[{lib.Alias}].path");
                    continue;
                }

                resolvedLibraries.Add(new ResolvedLibraryReference
                {
                    Alias = lib.Alias,
                    AbsolutePath = absLibPath,
                    OpenMode = openMode
                });
            }

            // 5. Hardware validation: CAx/AML strategy, devices, slots, IO overlaps, PROFINET IoSystems
            string hwStrategy = string.IsNullOrWhiteSpace(manifest.Hardware?.Strategy)
                ? "OpennessApi"
                : manifest.Hardware.Strategy;

            bool isAmlStrategy = string.Equals(hwStrategy, "Aml", StringComparison.OrdinalIgnoreCase);
            bool isOpennessStrategy = string.Equals(hwStrategy, "OpennessApi", StringComparison.OrdinalIgnoreCase);
            if (!isAmlStrategy && !isOpennessStrategy)
            {
                AddError(outcome, "PLAN_HW_STRATEGY",
                    $"Unsupported hardware strategy '{hwStrategy}'. Allowed: OpennessApi, Aml.",
                    "$.hardware.strategy");
            }

            string amlImportAbs = null;
            bool hasAmlImport = !string.IsNullOrWhiteSpace(manifest.Hardware?.AmlImportFile);
            if (isAmlStrategy && !hasAmlImport)
            {
                AddError(outcome, "PLAN_HW_AML_REQUIRED",
                    "hardware.amlImportFile is required when hardware.strategy is 'Aml'.",
                    "$.hardware.amlImportFile");
            }
            if (hasAmlImport)
            {
                amlImportAbs = ResolveAbsolute(manifest.Hardware.AmlImportFile, manifestDirectory);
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

                string amlOpt = string.IsNullOrWhiteSpace(manifest.Hardware.AmlImportOptions)
                    ? "OverwriteTiaDevice"
                    : manifest.Hardware.AmlImportOptions;
                if (!AllowedAmlImportOptions.Contains(amlOpt))
                {
                    AddError(outcome, "PLAN_HW_AML_OPTION",
                        $"Invalid amlImportOptions '{amlOpt}'. Allowed: OverwriteTiaDevice, RetainTiaDevice, MoveToParkingLot.",
                        "$.hardware.amlImportOptions");
                }
            }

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

                bool hasTypeId = !string.IsNullOrWhiteSpace(dev.TypeIdentifier);
                bool hasMasterCopy = dev.FromMasterCopy != null;
                if (!hasTypeId && !hasMasterCopy && !hasAmlImport)
                {
                    AddError(outcome, "PLAN_HW_TYPEID",
                        $"Device '{dev.Name}' must specify either typeIdentifier or fromMasterCopy.",
                        $"$.hardware.devices[{dev.Name}]");
                }
                else if (hasMasterCopy)
                {
                    if (string.IsNullOrWhiteSpace(dev.FromMasterCopy.Library) || !libraryAliases.Contains(dev.FromMasterCopy.Library))
                    {
                        AddError(outcome, "PLAN_HW_LIB_REF",
                            $"Device '{dev.Name}' references unknown library alias '{dev.FromMasterCopy.Library}'.",
                            $"$.hardware.devices[{dev.Name}].fromMasterCopy.library");
                    }
                    if (string.IsNullOrWhiteSpace(dev.FromMasterCopy.Path))
                    {
                        AddError(outcome, "PLAN_HW_LIB_PATH",
                            $"Device '{dev.Name}' fromMasterCopy.path is required.",
                            $"$.hardware.devices[{dev.Name}].fromMasterCopy.path");
                    }
                }

                if (dev.Ip != null && !string.IsNullOrWhiteSpace(dev.Ip.Subnet) && !subnetNames.Contains(dev.Ip.Subnet) && !hasAmlImport)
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

            // Validate PROFINET IO-Systems
            ValidateIoSystems(outcome, manifest.Hardware?.IoSystems, deviceNames, subnetNames, hasAmlImport);

            // 6. PLC target, library imports & external sources validation
            if (manifest.Plc != null && !string.IsNullOrWhiteSpace(manifest.Plc.TargetDevice))
            {
                if (!hasAmlImport && deviceNames.Count > 0 && !deviceNames.Contains(manifest.Plc.TargetDevice))
                {
                    AddError(outcome, "PLAN_PLC_TARGET",
                        $"PLC targetDevice '{manifest.Plc.TargetDevice}' not found in hardware.devices.",
                        "$.plc.targetDevice");
                }
            }

            var resolvedLibImports = ValidateAndOrderLibraryImports(outcome, manifest.Plc?.LibraryImports, libraryAliases);
            var resolvedTechObjects = ValidateTechnologyObjects(outcome, manifest.Plc?.TechnologyObjects, libraryAliases, manifestDirectory);

            var resolvedSources = new List<ResolvedSourceItem>();
            foreach (var src in manifest.Plc?.Sources ?? new List<ExternalSourceSpec>())
            {
                string absFile = ResolveAbsolute(src.File, manifestDirectory);
                string ext = Path.GetExtension(absFile);
                bool isLadJson = absFile.EndsWith(".lad.json", StringComparison.OrdinalIgnoreCase);
                bool isXml = string.Equals(ext, ".xml", StringComparison.OrdinalIgnoreCase);

                if (!AllowedSourceExts.Contains(ext) || (string.Equals(ext, ".json", StringComparison.OrdinalIgnoreCase) && !isLadJson))
                {
                    AddError(outcome, "PLAN_SRC_EXT",
                        $"Unsupported source file '{src.File}'. Allowed: .scl, .udt, .db, .awl (ExternalSources), .xml (SimaticML), .lad.json (TiaGen LAD).",
                        "$.plc.sources");
                    continue;
                }
                if (!File.Exists(absFile))
                {
                    AddError(outcome, "PLAN_SRC_MISSING",
                        $"Source file not found: {absFile}",
                        "$.plc.sources");
                    continue;
                }

                string effectiveKind = src.Kind;
                if (string.IsNullOrWhiteSpace(effectiveKind))
                {
                    effectiveKind = isLadJson ? "Lad" : (isXml ? "Xml" : ext.TrimStart('.'));
                }

                if (isLadJson)
                {
                    try
                    {
                        var ladSpec = LadValidator.LoadFromFile(absFile);
                        var ladIssues = LadValidator.Validate(ladSpec, $"$.plc.sources[{Path.GetFileName(absFile)}]");
                        outcome.Diagnostics.AddRange(ladIssues);

                        if (string.IsNullOrWhiteSpace(src.Kind) &&
                            string.Equals(ladSpec.BlockType, "OB", StringComparison.OrdinalIgnoreCase))
                        {
                            effectiveKind = "LadOb";
                        }
                    }
                    catch (Exception ex)
                    {
                        AddError(outcome, "PLAN_LAD_PARSE",
                            $"Failed to parse LAD JSON '{src.File}': {ex.Message}",
                            "$.plc.sources");
                        continue;
                    }
                }

                resolvedSources.Add(new ResolvedSourceItem
                {
                    Kind = effectiveKind,
                    SourceName = Path.GetFileName(absFile),
                    AbsolutePath = absFile,
                    TargetGroup = src.TargetGroup,
                    KeepOnError = src.KeepOnError
                });
            }

            // Ensure UDTs are generated before DBs, SCL/AWL blocks and finally OBs
            resolvedSources = resolvedSources
                .OrderBy(s => SourceOrderRank(s.Kind))
                .ToList();

            // 7. Validate Tag names (no leading/trailing whitespace)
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
                AmlImportFileAbsolute = amlImportAbs,
                Manifest = manifest,
                ResolvedLibraries = resolvedLibraries,
                ResolvedLibraryImports = resolvedLibImports,
                ResolvedSources = resolvedSources,
                ResolvedTechnologyObjects = resolvedTechObjects
            };

            return outcome;
        }

        private static void ValidateIoSystems(
            PlanOutcome outcome,
            List<IoSystemSpec> ioSystems,
            HashSet<string> deviceNames,
            HashSet<string> subnetNames,
            bool hasAmlImport)
        {
            if (ioSystems == null || ioSystems.Count == 0) return;

            var seenIoSys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < ioSystems.Count; i++)
            {
                var io = ioSystems[i];
                string jPath = $"$.hardware.ioSystems[{i}]";

                if (string.IsNullOrWhiteSpace(io.Name))
                {
                    AddError(outcome, "PLAN_HW_IOSYS_NAME", "PROFINET IoSystem name is required.", jPath + ".name");
                }
                else if (!seenIoSys.Add(io.Name))
                {
                    AddError(outcome, "PLAN_HW_IOSYS_DUP", $"Duplicate PROFINET IoSystem name: '{io.Name}'.", jPath + ".name");
                }

                if (!string.IsNullOrWhiteSpace(io.Subnet) && !subnetNames.Contains(io.Subnet) && !hasAmlImport)
                {
                    AddError(outcome, "PLAN_HW_IOSYS_SUBNET",
                        $"IoSystem '{io.Name}' references undefined subnet '{io.Subnet}'.",
                        jPath + ".subnet");
                }

                if (string.IsNullOrWhiteSpace(io.ControllerDevice))
                {
                    AddError(outcome, "PLAN_HW_IOSYS_CTRL",
                        $"IoSystem '{io.Name}' requires controllerDevice.",
                        jPath + ".controllerDevice");
                }
                else if (!hasAmlImport && deviceNames.Count > 0 && !deviceNames.Contains(io.ControllerDevice))
                {
                    AddError(outcome, "PLAN_HW_IOSYS_CTRL_REF",
                        $"IoSystem '{io.Name}' controllerDevice '{io.ControllerDevice}' not found in hardware.devices.",
                        jPath + ".controllerDevice");
                }

                var seenIoDevices = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var link in io.IoDevices ?? new List<IoDeviceLinkSpec>())
                {
                    if (string.IsNullOrWhiteSpace(link.Device))
                    {
                        AddError(outcome, "PLAN_HW_IOSYS_DEV",
                            $"IoSystem '{io.Name}' contains an ioDevice entry with empty device name.",
                            jPath + ".ioDevices");
                        continue;
                    }

                    if (string.Equals(link.Device, io.ControllerDevice, StringComparison.OrdinalIgnoreCase))
                    {
                        AddError(outcome, "PLAN_HW_IOSYS_SELF",
                            $"IoSystem '{io.Name}' cannot attach controller '{link.Device}' as its own IO-Device.",
                            jPath + ".ioDevices");
                    }

                    if (!seenIoDevices.Add(link.Device))
                    {
                        AddError(outcome, "PLAN_HW_IOSYS_DEV_DUP",
                            $"Duplicate IO-Device '{link.Device}' in IoSystem '{io.Name}'.",
                            jPath + ".ioDevices");
                    }

                    if (!hasAmlImport && deviceNames.Count > 0 && !deviceNames.Contains(link.Device))
                    {
                        AddError(outcome, "PLAN_HW_IOSYS_DEV_REF",
                            $"IoSystem '{io.Name}' references unknown IO-Device '{link.Device}'.",
                            jPath + ".ioDevices");
                    }

                    if (link.DeviceNumber.HasValue && (link.DeviceNumber.Value < 1 || link.DeviceNumber.Value > 65535))
                    {
                        AddError(outcome, "PLAN_HW_IOSYS_DEVNUM",
                            $"Invalid PROFINET deviceNumber {link.DeviceNumber.Value} for '{link.Device}' (expected 1..65535).",
                            jPath + ".ioDevices");
                    }
                }
            }
        }

        private static List<ResolvedTechnologyObjectSpec> ValidateTechnologyObjects(
            PlanOutcome outcome,
            List<TechnologyObjectSpec> techObjects,
            HashSet<string> validAliases,
            string manifestDirectory)
        {
            var resolved = new List<ResolvedTechnologyObjectSpec>();
            if (techObjects == null || techObjects.Count == 0) return resolved;

            var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < techObjects.Count; i++)
            {
                var to = techObjects[i];
                string jPath = $"$.plc.technologyObjects[{i}]";

                if (string.IsNullOrWhiteSpace(to.Name) || !ValidTiaNameRegex.IsMatch(to.Name))
                {
                    AddError(outcome, "PLAN_PLC_TO_NAME",
                        $"Invalid Technology Object name: '{to.Name}'.",
                        jPath + ".name");
                }
                else if (!seenNames.Add(to.Name))
                {
                    AddError(outcome, "PLAN_PLC_TO_DUP",
                        $"Duplicate Technology Object name: '{to.Name}'.",
                        jPath + ".name");
                }

                bool hasType = !string.IsNullOrWhiteSpace(to.Type);
                bool hasXml = !string.IsNullOrWhiteSpace(to.ImportXml);
                bool hasCopy = to.FromMasterCopy != null;
                int sourceCount = (hasType ? 1 : 0) + (hasXml ? 1 : 0) + (hasCopy ? 1 : 0);

                string absXml = null;

                if (sourceCount == 0)
                {
                    AddError(outcome, "PLAN_PLC_TO_SOURCE",
                        $"Technology Object '{to.Name}' must specify one of: 'type'+'version', 'importXml', or 'fromMasterCopy'.",
                        jPath);
                }
                else if (sourceCount > 1)
                {
                    AddError(outcome, "PLAN_PLC_TO_SOURCE_AMBIGUOUS",
                        $"Technology Object '{to.Name}' specifies multiple creation sources; choose only one of 'type', 'importXml', or 'fromMasterCopy'.",
                        jPath);
                }
                else if (hasType)
                {
                    if (string.IsNullOrWhiteSpace(to.Version) || !Version.TryParse(to.Version, out _))
                    {
                        AddError(outcome, "PLAN_PLC_TO_VERSION",
                            $"Technology Object '{to.Name}' ('{to.Type}') requires a valid dotted 'version' (e.g. '2.4' or '6.0', got '{to.Version}').",
                            jPath + ".version");
                    }
                }
                else if (hasXml)
                {
                    absXml = ResolveAbsolute(to.ImportXml, manifestDirectory);
                    if (!string.Equals(Path.GetExtension(absXml), ".xml", StringComparison.OrdinalIgnoreCase))
                    {
                        AddError(outcome, "PLAN_PLC_TO_XML_EXT",
                            $"Technology Object '{to.Name}' importXml must have '.xml' extension.",
                            jPath + ".importXml");
                    }
                    else if (!File.Exists(absXml))
                    {
                        AddError(outcome, "PLAN_PLC_TO_XML_MISSING",
                            $"Technology Object XML file not found: {absXml}",
                            jPath + ".importXml");
                    }
                }
                else if (hasCopy)
                {
                    if (string.IsNullOrWhiteSpace(to.FromMasterCopy.Library) || !validAliases.Contains(to.FromMasterCopy.Library))
                    {
                        AddError(outcome, "PLAN_PLC_TO_LIB_REF",
                            $"Technology Object '{to.Name}' references unknown library alias '{to.FromMasterCopy.Library}'.",
                            jPath + ".fromMasterCopy.library");
                    }
                    if (string.IsNullOrWhiteSpace(to.FromMasterCopy.Path))
                    {
                        AddError(outcome, "PLAN_PLC_TO_LIB_PATH",
                            $"Technology Object '{to.Name}' fromMasterCopy.path is required.",
                            jPath + ".fromMasterCopy.path");
                    }
                }

                string ifExists = string.IsNullOrWhiteSpace(to.IfExists) ? "Replace" : to.IfExists;
                if (!AllowedIfExistsPolicies.Contains(ifExists))
                {
                    AddError(outcome, "PLAN_PLC_TO_IFEXISTS",
                        $"Invalid ifExists policy '{ifExists}' for Technology Object '{to.Name}'. Allowed: Replace, Skip, Fail.",
                        jPath + ".ifExists");
                }

                if (to.AutoNumber == false && (!to.Number.HasValue || to.Number.Value <= 0))
                {
                    AddError(outcome, "PLAN_PLC_TO_NUMBER",
                        $"Technology Object '{to.Name}' requires a positive 'number' when autoNumber is false.",
                        jPath + ".number");
                }

                resolved.Add(new ResolvedTechnologyObjectSpec
                {
                    Spec = to,
                    ImportXmlAbsolute = absXml
                });
            }

            return resolved;
        }

        private static List<LibraryImportSpec> ValidateAndOrderLibraryImports(
            PlanOutcome outcome,
            List<LibraryImportSpec> imports,
            HashSet<string> validAliases)
        {
            var valid = new List<LibraryImportSpec>();
            if (imports == null) return valid;

            for (int i = 0; i < imports.Count; i++)
            {
                var imp = imports[i];
                string jsonPath = $"$.plc.libraryImports[{i}]";

                if (string.IsNullOrWhiteSpace(imp.Library) || !validAliases.Contains(imp.Library))
                {
                    AddError(outcome, "PLAN_PLC_LIB_REF",
                        $"Library import references unknown library alias '{imp.Library}'.",
                        jsonPath + ".library");
                }

                if (string.IsNullOrWhiteSpace(imp.Path))
                {
                    AddError(outcome, "PLAN_PLC_LIB_PATH",
                        "Library import path is required.",
                        jsonPath + ".path");
                }

                string sourceKind = string.IsNullOrWhiteSpace(imp.SourceKind) ? "MasterCopy" : imp.SourceKind;
                bool isMasterCopy = string.Equals(sourceKind, "MasterCopy", StringComparison.OrdinalIgnoreCase);
                bool isType = string.Equals(sourceKind, "Type", StringComparison.OrdinalIgnoreCase);
                if (!isMasterCopy && !isType)
                {
                    AddError(outcome, "PLAN_PLC_LIB_SOURCEKIND",
                        $"Invalid sourceKind '{sourceKind}'. Allowed: MasterCopy, Type.",
                        jsonPath + ".sourceKind");
                }

                string targetKind = string.IsNullOrWhiteSpace(imp.TargetKind) ? "Block" : imp.TargetKind;
                if (!AllowedLibraryTargetKinds.Contains(targetKind))
                {
                    AddError(outcome, "PLAN_PLC_LIB_TARGETKIND",
                        $"Invalid targetKind '{targetKind}'. Allowed: Udt, TagTable, BlockGroup, Block.",
                        jsonPath + ".targetKind");
                }
                else if (isType &&
                         !string.Equals(targetKind, "Udt", StringComparison.OrdinalIgnoreCase) &&
                         !string.Equals(targetKind, "Block", StringComparison.OrdinalIgnoreCase))
                {
                    AddError(outcome, "PLAN_PLC_LIB_TYPE_TARGET",
                        $"Library 'Type' imports support only targetKind 'Udt' or 'Block' (got '{targetKind}').",
                        jsonPath + ".targetKind");
                }

                if (isType &&
                    !string.IsNullOrWhiteSpace(imp.Version) &&
                    !string.Equals(imp.Version, "latest", StringComparison.OrdinalIgnoreCase) &&
                    !Version.TryParse(imp.Version, out _))
                {
                    AddError(outcome, "PLAN_PLC_LIB_VER",
                        $"Invalid library type version '{imp.Version}'. Use 'latest' or a dotted version like '1.0.0'.",
                        jsonPath + ".version");
                }

                string ifExists = string.IsNullOrWhiteSpace(imp.IfExists) ? "Replace" : imp.IfExists;
                if (!AllowedIfExistsPolicies.Contains(ifExists))
                {
                    AddError(outcome, "PLAN_PLC_LIB_IFEXISTS",
                        $"Invalid ifExists policy '{ifExists}'. Allowed: Replace, Skip, Fail.",
                        jsonPath + ".ifExists");
                }

                valid.Add(imp);
            }

            // Deterministic dependency order: Udt -> TagTable -> BlockGroup -> Block
            return valid.OrderBy(i => LibraryTargetOrderRank(i.TargetKind)).ToList();
        }

        private static int LibraryTargetOrderRank(string targetKind)
        {
            if (string.Equals(targetKind, "Udt", StringComparison.OrdinalIgnoreCase)) return 0;
            if (string.Equals(targetKind, "TagTable", StringComparison.OrdinalIgnoreCase)) return 1;
            if (string.Equals(targetKind, "BlockGroup", StringComparison.OrdinalIgnoreCase)) return 2;
            return 3;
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
            if (string.Equals(kind, "ob", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(kind, "xmlob", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(kind, "ladob", StringComparison.OrdinalIgnoreCase)) return 3;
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
