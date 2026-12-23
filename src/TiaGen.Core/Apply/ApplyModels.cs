using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Newtonsoft.Json;
using TiaGen.Core.Lad;
using TiaGen.Core.Manifest;
using TiaGen.Core.Planning;
using TiaGen.Core.Reporting;

namespace TiaGen.Core.Apply
{
    /// <summary>
    /// Declarative incremental patch file schema for 'tiagen apply <project.ap17> --patch <patch.json>'.
    /// </summary>
    public sealed class ApplyPatchDocument
    {
        public string SchemaVersion { get; set; } = "1.0";
        /// <summary>Target PLC or HMI device name (optional if project contains a single PLC).</summary>
        public string TargetDevice { get; set; }
        public ApplyPlcPatch Plc { get; set; }
        public HmiOptions Hmi { get; set; }
    }

    public sealed class ApplyPlcPatch
    {
        public bool CleanupExternalSources { get; set; } = true;
        public List<TagTableSpec> TagTables { get; set; } = new List<TagTableSpec>();
        public List<ExternalSourceSpec> Sources { get; set; } = new List<ExternalSourceSpec>();
        public List<InstanceDbSpec> InstanceDbs { get; set; } = new List<InstanceDbSpec>();
        public List<TechnologyObjectSpec> TechnologyObjects { get; set; } = new List<TechnologyObjectSpec>();
        public List<StartValueOverrideSpec> StartValueOverrides { get; set; } = new List<StartValueOverrideSpec>();
        /// <summary>Block names to remove from the target PLC (subject to Safety & Know-How protection guards).</summary>
        public List<string> DeleteBlocks { get; set; } = new List<string>();
    }

    public sealed class ApplyRequest
    {
        public string ProjectPath { get; set; }
        public string DeviceName { get; set; }
        public string PatchFile { get; set; }
        public List<string> SourceFiles { get; set; } = new List<string>();
        public string TargetGroup { get; set; }
        public List<string> CliTags { get; set; } = new List<string>();
        public List<string> CliStartValues { get; set; } = new List<string>();
        public List<string> DeleteBlocks { get; set; } = new List<string>();

        public bool BackupEnabled { get; set; } = true;
        public string BackupPath { get; set; }
        public bool Compile { get; set; } = true;
        public bool Save { get; set; } = true;
        public bool SaveOnCompileError { get; set; } = false;
        public bool AllowProtected { get; set; } = false;
        public bool AllowSafety { get; set; } = false;
        public bool AttachRunning { get; set; } = false;
        public bool ForceUi { get; set; } = false;
        public bool DryRun { get; set; } = false;
        public int? TimeoutSeconds { get; set; }
        public int TiaMajorVersion { get; set; } = 17;
    }

    public sealed class ResolvedApplyPlan
    {
        public string ProjectPathAbsolute { get; set; }
        public string TargetDevice { get; set; }
        public bool HasPlcChanges { get; set; }
        public bool HasHmiChanges { get; set; }
        public ResolvedPlcPlan PlcPlan { get; set; }
        public ResolvedHmiPlan HmiPlan { get; set; }
        public List<string> DeleteBlocks { get; set; } = new List<string>();
        /// <summary>All PLC block names that will be created, overwritten, modified, or deleted (checked against Safety & Know-How guards).</summary>
        public List<string> AffectedBlockNames { get; set; } = new List<string>();
        /// <summary>All PLC UDT/Type names extracted from source files (checked against Know-How protection guards).</summary>
        public List<string> AffectedTypeNames { get; set; } = new List<string>();
    }

    public sealed class ApplyPlanOutcome
    {
        public ResolvedApplyPlan Plan { get; set; }
        public List<DiagnosticIssue> Diagnostics { get; set; } = new List<DiagnosticIssue>();
        public bool HasErrors => Diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error);
    }

    public static class ApplyPatchPlanner
    {
        private static readonly HashSet<string> AllowedSourceExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".scl", ".udt", ".db", ".awl", ".xml", ".json"
        };

        private static readonly Regex SclBlockHeaderRegex = new Regex(
            @"(?:^|\n)\s*(?:FUNCTION_BLOCK|FUNCTION|DATA_BLOCK|ORGANIZATION_BLOCK)\s+""([^""]+)""",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex UdtHeaderRegex = new Regex(
            @"(?:^|\n)\s*TYPE\s+""([^""]+)""",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex UdtUnquotedHeaderRegex = new Regex(
            @"(?:^|\n)\s*TYPE\s+([A-Za-z_][A-Za-z0-9_]*)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex SclUnquotedBlockHeaderRegex = new Regex(
            @"(?:^|\n)\s*(?:FUNCTION_BLOCK|FUNCTION|DATA_BLOCK|ORGANIZATION_BLOCK)\s+([A-Za-z_][A-Za-z0-9_]*)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static bool IsSafetyProgrammingLanguage(string programmingLanguage)
        {
            if (string.IsNullOrWhiteSpace(programmingLanguage)) return false;
            string lang = programmingLanguage.Trim();
            return lang.StartsWith("F_", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(lang, "Failsafe", StringComparison.OrdinalIgnoreCase);
        }

        public static ApplyPlanOutcome BuildPlan(ApplyRequest request)
        {
            var outcome = new ApplyPlanOutcome();
            if (request == null)
            {
                AddError(outcome, "APPLY_001", "Apply request is null.", "$");
                return outcome;
            }

            if (string.IsNullOrWhiteSpace(request.ProjectPath))
            {
                AddError(outcome, "APPLY_PROJECT", "Project path (.ap17) is required.", "$.projectPath");
                return outcome;
            }

            string absProject = Path.GetFullPath(request.ProjectPath);
            if (!File.Exists(absProject))
            {
                AddError(outcome, "APPLY_PROJECT_MISSING", $"TIA project file not found: {absProject}", "$.projectPath");
            }

            ApplyPatchDocument doc = new ApplyPatchDocument();
            string baseDir = Environment.CurrentDirectory;

            if (!string.IsNullOrWhiteSpace(request.PatchFile))
            {
                string absPatch = Path.GetFullPath(request.PatchFile);
                if (!File.Exists(absPatch))
                {
                    AddError(outcome, "APPLY_PATCH_MISSING", $"Patch file not found: {absPatch}", "$.patchFile");
                    return outcome;
                }
                baseDir = Path.GetDirectoryName(absPatch) ?? Environment.CurrentDirectory;
                try
                {
                    doc = JsonConvert.DeserializeObject<ApplyPatchDocument>(File.ReadAllText(absPatch, Encoding.UTF8))
                          ?? new ApplyPatchDocument();
                }
                catch (Exception ex)
                {
                    AddError(outcome, "APPLY_PATCH_PARSE", $"Failed to parse patch file '{absPatch}': {ex.Message}", "$.patchFile");
                    return outcome;
                }
            }

            string targetDevice = !string.IsNullOrWhiteSpace(request.DeviceName)
                ? request.DeviceName.Trim()
                : doc.TargetDevice?.Trim();

            var plcPatch = doc.Plc ?? new ApplyPlcPatch();
            var sources = new List<ExternalSourceSpec>(plcPatch.Sources ?? new List<ExternalSourceSpec>());
            var tagTables = new List<TagTableSpec>(plcPatch.TagTables ?? new List<TagTableSpec>());
            var instanceDbs = new List<InstanceDbSpec>(plcPatch.InstanceDbs ?? new List<InstanceDbSpec>());
            var techObjects = new List<TechnologyObjectSpec>(plcPatch.TechnologyObjects ?? new List<TechnologyObjectSpec>());
            var startValues = new List<StartValueOverrideSpec>(plcPatch.StartValueOverrides ?? new List<StartValueOverrideSpec>());
            var deleteBlocks = new List<string>(plcPatch.DeleteBlocks ?? new List<string>());

            foreach (string rawFile in request.SourceFiles ?? new List<string>())
            {
                if (string.IsNullOrWhiteSpace(rawFile)) continue;
                sources.Add(new ExternalSourceSpec
                {
                    File = Path.GetFullPath(rawFile),
                    TargetGroup = request.TargetGroup
                });
            }

            foreach (string rawTag in request.CliTags ?? new List<string>())
            {
                if (TryParseCliTag(rawTag, out string tblName, out TagSpec tagSpec, out string err))
                {
                    TagTableSpec table = tagTables.FirstOrDefault(t => string.Equals(t.Name, tblName, StringComparison.OrdinalIgnoreCase));
                    if (table == null)
                    {
                        table = new TagTableSpec { Name = tblName };
                        tagTables.Add(table);
                    }
                    table.Tags.Add(tagSpec);
                }
                else
                {
                    AddError(outcome, "APPLY_CLI_TAG", err, "--tag");
                }
            }

            foreach (string rawSv in request.CliStartValues ?? new List<string>())
            {
                if (TryParseCliStartValue(rawSv, out StartValueOverrideSpec ov, out string err))
                    startValues.Add(ov);
                else
                    AddError(outcome, "APPLY_CLI_STARTVAL", err, "--set-start-value");
            }

            foreach (string del in request.DeleteBlocks ?? new List<string>())
            {
                if (!string.IsNullOrWhiteSpace(del))
                    deleteBlocks.Add(del.Trim());
            }

            var resolvedSources = new List<ResolvedSourceItem>();
            var affectedBlocks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var affectedTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string del in deleteBlocks)
                affectedBlocks.Add(del);
            foreach (var idb in instanceDbs)
                if (!string.IsNullOrWhiteSpace(idb.Name)) affectedBlocks.Add(idb.Name);
            foreach (var sv in startValues)
                if (!string.IsNullOrWhiteSpace(sv.DbName)) affectedBlocks.Add(sv.DbName);

            foreach (var src in sources)
            {
                if (string.IsNullOrWhiteSpace(src.File))
                {
                    AddError(outcome, "APPLY_SRC_EMPTY", "Source file path is empty.", "$.plc.sources");
                    continue;
                }

                string absFile = Path.IsPathRooted(src.File)
                    ? Path.GetFullPath(src.File)
                    : Path.GetFullPath(Path.Combine(baseDir, src.File));

                string ext = Path.GetExtension(absFile);
                bool isLadJson = absFile.EndsWith(".lad.json", StringComparison.OrdinalIgnoreCase);
                bool isXml = string.Equals(ext, ".xml", StringComparison.OrdinalIgnoreCase);

                if (!AllowedSourceExts.Contains(ext) || (string.Equals(ext, ".json", StringComparison.OrdinalIgnoreCase) && !isLadJson))
                {
                    AddError(outcome, "APPLY_SRC_EXT",
                        $"Unsupported source extension '{ext}' for '{src.File}'. Allowed: .scl, .udt, .db, .awl, .xml, .lad.json.",
                        "$.plc.sources");
                    continue;
                }

                if (!File.Exists(absFile))
                {
                    AddError(outcome, "APPLY_SRC_MISSING", $"Source file not found: {absFile}", "$.plc.sources");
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
                        LadBlockSpec ladSpec = LadValidator.LoadFromFile(absFile);
                        var issues = LadValidator.Validate(ladSpec, Path.GetFileName(absFile));
                        outcome.Diagnostics.AddRange(issues);

                        if (!string.IsNullOrWhiteSpace(ladSpec.Name))
                            affectedBlocks.Add(ladSpec.Name);

                        if (string.IsNullOrWhiteSpace(src.Kind) &&
                            string.Equals(ladSpec.BlockType, "OB", StringComparison.OrdinalIgnoreCase))
                        {
                            effectiveKind = "LadOb";
                        }
                    }
                    catch (Exception ex)
                    {
                        AddError(outcome, "APPLY_LAD_PARSE", $"Failed to parse LAD JSON '{absFile}': {ex.Message}", "$.plc.sources");
                        continue;
                    }
                }
                else
                {
                    foreach (string bn in ExtractBlockNamesFromSourceFile(absFile))
                        affectedBlocks.Add(bn);
                    foreach (string tn in ExtractTypeNamesFromSourceFile(absFile))
                        affectedTypes.Add(tn);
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

            resolvedSources = resolvedSources.OrderBy(s => SourceOrderRank(s.Kind)).ToList();

            var resolvedTos = new List<ResolvedTechnologyObjectSpec>();
            foreach (var to in techObjects)
            {
                string absXml = null;
                if (!string.IsNullOrWhiteSpace(to.ImportXml))
                {
                    absXml = Path.IsPathRooted(to.ImportXml)
                        ? Path.GetFullPath(to.ImportXml)
                        : Path.GetFullPath(Path.Combine(baseDir, to.ImportXml));
                    if (!File.Exists(absXml))
                        AddError(outcome, "APPLY_TO_XML_MISSING", $"Technology Object XML not found: {absXml}", "$.plc.technologyObjects");
                }
                resolvedTos.Add(new ResolvedTechnologyObjectSpec { Spec = to, ImportXmlAbsolute = absXml });
            }

            ResolvedHmiPlan resolvedHmi = null;
            bool hasHmi = false;
            if (doc.Hmi != null)
            {
                var xmlImports = new List<ResolvedHmiXmlImport>();
                foreach (var x in doc.Hmi.XmlImports ?? new List<HmiXmlImportSpec>())
                {
                    string abs = Path.IsPathRooted(x.File)
                        ? Path.GetFullPath(x.File)
                        : Path.GetFullPath(Path.Combine(baseDir, x.File));
                    if (!File.Exists(abs))
                    {
                        AddError(outcome, "APPLY_HMI_XML_MISSING", $"HMI XML not found: {abs}", "$.hmi.xmlImports");
                        continue;
                    }
                    xmlImports.Add(new ResolvedHmiXmlImport
                    {
                        Kind = x.Kind,
                        SourceName = Path.GetFileName(abs),
                        AbsolutePath = abs,
                        TargetFolder = x.TargetFolder
                    });
                }

                hasHmi = xmlImports.Count > 0 ||
                         (doc.Hmi.TagTables != null && doc.Hmi.TagTables.Count > 0) ||
                         (doc.Hmi.TextLists != null && doc.Hmi.TextLists.Count > 0) ||
                         (doc.Hmi.Templates != null && doc.Hmi.Templates.Count > 0) ||
                         (doc.Hmi.Popups != null && doc.Hmi.Popups.Count > 0) ||
                         (doc.Hmi.Screens != null && doc.Hmi.Screens.Count > 0) ||
                         (doc.Hmi.Connections != null && doc.Hmi.Connections.Count > 0);

                if (hasHmi)
                {
                    resolvedHmi = new ResolvedHmiPlan
                    {
                        TargetDevice = !string.IsNullOrWhiteSpace(doc.Hmi.TargetDevice) ? doc.Hmi.TargetDevice : targetDevice,
                        Options = doc.Hmi,
                        ResolvedXmlImports = xmlImports
                    };
                }
            }

            bool hasPlc = resolvedSources.Count > 0 ||
                          tagTables.Count > 0 ||
                          instanceDbs.Count > 0 ||
                          resolvedTos.Count > 0 ||
                          startValues.Count > 0 ||
                          deleteBlocks.Count > 0;

            if (!hasPlc && !hasHmi && !outcome.HasErrors)
            {
                AddError(outcome, "APPLY_EMPTY",
                    "No changes specified. Provide --patch <file.json> and/or --file, --tag, --set-start-value, or --delete-block.",
                    "$");
            }

            var plcOptions = new PlcOptions
            {
                TargetDevice = targetDevice,
                CleanupExternalSources = plcPatch.CleanupExternalSources,
                TagTables = tagTables,
                Sources = sources,
                InstanceDbs = instanceDbs,
                TechnologyObjects = techObjects,
                StartValueOverrides = startValues
            };

            outcome.Plan = new ResolvedApplyPlan
            {
                ProjectPathAbsolute = absProject,
                TargetDevice = targetDevice,
                HasPlcChanges = hasPlc,
                HasHmiChanges = hasHmi,
                PlcPlan = hasPlc
                    ? new ResolvedPlcPlan
                    {
                        TargetDevice = targetDevice,
                        Options = plcOptions,
                        ResolvedSources = resolvedSources,
                        ResolvedTechnologyObjects = resolvedTos
                    }
                    : null,
                HmiPlan = resolvedHmi,
                DeleteBlocks = deleteBlocks.Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                AffectedBlockNames = affectedBlocks.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList(),
                AffectedTypeNames = affectedTypes.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList()
            };

            return outcome;
        }

        public static List<string> ExtractBlockNamesFromSourceFile(string filePath)
        {
            var names = new List<string>();
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) return names;

            string ext = Path.GetExtension(filePath);
            string content = File.ReadAllText(filePath, Encoding.UTF8);

            if (string.Equals(ext, ".xml", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    var doc = XDocument.Parse(content);
                    foreach (var attrList in doc.Descendants().Where(e => e.Name.LocalName == "AttributeList"))
                    {
                        if (attrList.Parent == null) continue;
                        string parentName = attrList.Parent.Name.LocalName;
                        if (parentName.StartsWith("SW.Blocks.", StringComparison.OrdinalIgnoreCase))
                        {
                            string name = attrList.Elements().FirstOrDefault(e => e.Name.LocalName == "Name")?.Value;
                            if (!string.IsNullOrWhiteSpace(name))
                                names.Add(name.Trim());
                        }
                    }
                }
                catch { }
                return names.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            }

            if (string.Equals(ext, ".scl", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(ext, ".db", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(ext, ".awl", StringComparison.OrdinalIgnoreCase))
            {
                foreach (Match m in SclBlockHeaderRegex.Matches(content))
                    names.Add(m.Groups[1].Value.Trim());
                foreach (Match m in SclUnquotedBlockHeaderRegex.Matches(content))
                    names.Add(m.Groups[1].Value.Trim());
            }

            return names.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }


        public static List<string> ExtractTypeNamesFromSourceFile(string filePath)
        {
            var names = new List<string>();
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) return names;

            string ext = Path.GetExtension(filePath);
            string content = File.ReadAllText(filePath, Encoding.UTF8);

            if (string.Equals(ext, ".xml", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    var doc = XDocument.Parse(content);
                    foreach (var attrList in doc.Descendants().Where(e => e.Name.LocalName == "AttributeList"))
                    {
                        if (attrList.Parent == null) continue;
                        string parentName = attrList.Parent.Name.LocalName;
                        if (parentName.StartsWith("SW.Types.", StringComparison.OrdinalIgnoreCase))
                        {
                            string name = attrList.Elements().FirstOrDefault(e => e.Name.LocalName == "Name")?.Value;
                            if (!string.IsNullOrWhiteSpace(name))
                                names.Add(name.Trim());
                        }
                    }
                }
                catch { }
                return names.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            }

            if (string.Equals(ext, ".udt", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(ext, ".scl", StringComparison.OrdinalIgnoreCase))
            {
                foreach (Match m in UdtHeaderRegex.Matches(content))
                    names.Add(m.Groups[1].Value.Trim());
                foreach (Match m in UdtUnquotedHeaderRegex.Matches(content))
                    names.Add(m.Groups[1].Value.Trim());
            }

            return names.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        public static int InferTiaMajorVersionFromPath(string path, int fallback = 17)
        {
            if (string.IsNullOrWhiteSpace(path)) return fallback;
            string ext = Path.GetExtension(path);
            if (string.IsNullOrWhiteSpace(ext)) return fallback;
            var m = Regex.Match(ext, @"^\.(?:ap|zap|al|zal)(1[7-9]|2[0-9])$", RegexOptions.IgnoreCase);
            return m.Success && int.TryParse(m.Groups[1].Value, out int ver) ? ver : fallback;
        }

        public static bool TryParseCliTag(string raw, out string tableName, out TagSpec tag, out string error)
        {
            tableName = "Default tag table";
            tag = null;
            error = null;

            if (string.IsNullOrWhiteSpace(raw))
            {
                error = "Empty --tag value. Expected 'Table:Name:DataType:Address' or 'Name:DataType:Address'.";
                return false;
            }

            string[] parts = raw.Split(':');
            if (parts.Length == 3)
            {
                tag = new TagSpec { Name = parts[0].Trim(), DataType = parts[1].Trim(), Address = parts[2].Trim() };
            }
            else if (parts.Length == 4)
            {
                tableName = parts[0].Trim();
                tag = new TagSpec { Name = parts[1].Trim(), DataType = parts[2].Trim(), Address = parts[3].Trim() };
            }
            else
            {
                error = $"Invalid --tag syntax '{raw}'. Expected 'Table:Name:DataType:Address' or 'Name:DataType:Address'.";
                return false;
            }

            if (string.IsNullOrWhiteSpace(tag.Name) || string.IsNullOrWhiteSpace(tag.DataType) || string.IsNullOrWhiteSpace(tag.Address))
            {
                error = $"Incomplete --tag definition '{raw}'. Name, DataType, and Address are required.";
                return false;
            }

            return true;
        }

        public static bool TryParseCliStartValue(string raw, out StartValueOverrideSpec spec, out string error)
        {
            spec = null;
            error = null;

            if (string.IsNullOrWhiteSpace(raw))
            {
                error = "Empty --set-start-value argument. Expected 'DbName.MemberPath=Value'.";
                return false;
            }

            int eq = raw.IndexOf('=');
            if (eq <= 0)
            {
                error = $"Invalid --set-start-value syntax '{raw}'. Expected 'DbName.MemberPath=Value'.";
                return false;
            }

            string lhs = raw.Substring(0, eq).Trim();
            string rhs = raw.Substring(eq + 1).Trim();
            int dot = lhs.IndexOf('.');
            if (dot <= 0 || dot == lhs.Length - 1)
            {
                error = $"Invalid DB member path '{lhs}' in --set-start-value. Expected 'DbName.MemberPath=Value'.";
                return false;
            }

            spec = new StartValueOverrideSpec
            {
                DbName = lhs.Substring(0, dot).Trim(),
                MemberPath = lhs.Substring(dot + 1).Trim(),
                Value = rhs
            };
            return true;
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

        private static void AddError(ApplyPlanOutcome outcome, string code, string message, string path)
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
