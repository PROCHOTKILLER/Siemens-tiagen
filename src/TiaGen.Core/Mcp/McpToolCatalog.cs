using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using TiaGen.Core.Export;

namespace TiaGen.Core.Mcp
{
    /// <summary>Tools offered over MCP with their input schemas.</summary>
    public static class McpToolCatalog
    {
        private static readonly string[] Roles = { "PLC", "HMI", "VFD", "IO" };

        public static List<McpToolDefinition> Build()
        {
            return new List<McpToolDefinition>
            {
                Tool("tiagen_doctor", "Check local TIA Portal Openness V17-V20 installation, user group, and whitelist status.",
                    new[] { TiaVersion("Target TIA Portal major version.") }),

                Tool("tiagen_capabilities", "Return TiaGen version, supported commands, exit codes, and implemented features.",
                    Array.Empty<JProperty>()),

                Tool("tiagen_plan", "Validate a TiaGen JSON manifest offline and return the resolved execution plan.",
                    new[] { Text("manifestPath", "Path to manifest.json.") }, "manifestPath"),

                Tool("tiagen_compile_lad", "Validate and compile a declarative .lad.json file into TIA Portal SimaticML XML offline.",
                    new[]
                    {
                        Text("ladPath", "Path to .lad.json file."),
                        Text("outputPath", "Optional output .xml file path."),
                        TiaVersion("Target TIA major version (default: the version the server was started with).")
                    }, "ladPath"),

                Tool("tiagen_diff", "Compare two 'tiagen export' directories offline (hardware, PLC/HMI tags, per-block diffs, SINAMICS drive params).",
                    new[]
                    {
                        Text("baseDir", "Baseline export directory."),
                        Text("targetDir", "Target export directory."),
                        Text("markdownOutputPath", "Optional path to write Markdown diff report.")
                    }, "baseDir", "targetDir"),

                Tool("tiagen_topology", "Inspect TIA Portal project topology (subnets, IO-Systems, PLC/HMI/VFD devices and block counts).",
                    new[] { ProjectPath(), Choice("depth", "Default: summary.", "summary", "tree"), Attach() }, "projectPath"),

                Tool("tiagen_export", "Export AI-friendly context and/or raw SimaticML from a TIA Portal project (PLC, HMI, VFD, Hardware, CAx).",
                    new[]
                    {
                        ProjectPath(),
                        Text("outputDir", "Output directory for exported files."),
                        Choice("format", "Default: ai.", "ai", "raw", "both"),
                        List("devices", "Optional list of device name patterns."),
                        List("roles", "Optional list of device roles.", Roles),
                        List("scopes", "Optional scopes (default: all).", ExportScopes.Names.ToArray()),
                        List("blocks", "Optional PLC block name wildcard patterns."),
                        List("blockGroups", "Optional PLC block group patterns."),
                        Flag("compileBeforeExport", "Compile matched PLCs before export."),
                        Attach()
                    }, "projectPath", "outputDir"),

                Tool("tiagen_build", "Generate or update a full TIA Portal project from a manifest.json (hardware, multi-PLC, HMI, compilation).",
                    new[]
                    {
                        Text("manifestPath", "Path to manifest.json."),
                        Flag("ui", "Launch TIA Portal with UI."),
                        Attach()
                    }, "manifestPath"),

                Tool("tiagen_apply", "Apply incremental changes (files, patch.json, tags, DB start values, block deletions) to an existing TIA project with automatic .zap backup and Safety/Know-How guards.",
                    new[]
                    {
                        ProjectPath(),
                        Text("device", "Target PLC or HMI device name."),
                        Text("patchFile", "Optional path to patch.json."),
                        List("files", "Optional list of .scl/.udt/.db/.xml/.lad.json files."),
                        Text("targetGroup", "Optional PLC target block/type folder."),
                        List("tags", "Optional tags formatted as 'Table:Name:DataType:Address'."),
                        List("startValues", "Optional DB overrides formatted as 'DbName.Member=Value'."),
                        List("deleteBlocks", "Optional block names to delete."),
                        Flag("dryRun", "Validate and preview changes offline without opening TIA Portal."),
                        Flag("backup", "Create automatic .zap backup before editing (default true). False needs a server started with --allow-no-backup."),
                        Flag("compile", "Compile target device after apply (default true)."),
                        Flag("save", "Save project on successful compile (default true)."),
                        Flag("allowProtected", "Allow modifying Know-How Protected blocks/UDTs. Needs a server started with --allow-protected."),
                        Flag("allowSafety", "Allow modifying Safety (F_*) blocks. Needs a server started with --allow-safety."),
                        Number("timeoutSeconds", "Optional Openness execution timeout in seconds.", 1, 86400),
                        Attach()
                    }, "projectPath"),

                Tool("tiagen_verify", "Open a TIA Portal project and compile all PLC stations without modifying the project.",
                    new[] { ProjectPath(), Attach() }, "projectPath")
            };
        }

        private static McpToolDefinition Tool(string name, string description, JProperty[] properties, params string[] required)
        {
            var schema = new JObject
            {
                ["type"] = "object",
                ["properties"] = new JObject(properties.Cast<object>().ToArray()),
                ["additionalProperties"] = false
            };
            if (required.Length > 0) schema["required"] = new JArray(required.Cast<object>().ToArray());
            return new McpToolDefinition { Name = name, Description = description, InputSchema = schema };
        }

        private static JProperty ProjectPath() => Text("projectPath", "Path to .ap17-.ap20 project file.");

        private static JProperty Attach() => Flag("attach", "Attach to a running TIA Portal instance.");

        private static JProperty TiaVersion(string description) => Number("tiaVersion", description, 17, 20);

        private static JProperty Text(string name, string description) => Property(name, "string", description);

        private static JProperty Flag(string name, string description) => Property(name, "boolean", description);

        private static JProperty Choice(string name, string description, params string[] allowed)
        {
            JProperty property = Text(name, description);
            property.Value["enum"] = new JArray(allowed.Cast<object>().ToArray());
            return property;
        }

        private static JProperty Number(string name, string description, int minimum, int maximum)
        {
            JProperty property = Property(name, "integer", description);
            property.Value["minimum"] = minimum;
            property.Value["maximum"] = maximum;
            return property;
        }

        private static JProperty List(string name, string description, params string[] allowed)
        {
            var items = new JObject { ["type"] = "string" };
            if (allowed.Length > 0) items["enum"] = new JArray(allowed.Cast<object>().ToArray());

            JProperty property = Property(name, "array", description);
            property.Value["items"] = items;
            return property;
        }

        private static JProperty Property(string name, string type, string description) =>
            new JProperty(name, new JObject { ["type"] = type, ["description"] = description });
    }
}
