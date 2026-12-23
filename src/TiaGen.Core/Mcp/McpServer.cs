using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TiaGen.Core.Reporting;

namespace TiaGen.Core.Mcp
{
    public sealed class McpToolDefinition
    {
        [JsonProperty("name")]
        public string Name { get; set; }

        [JsonProperty("description")]
        public string Description { get; set; }

        [JsonProperty("inputSchema")]
        public JObject InputSchema { get; set; }
    }

    /// <summary>
    /// Lightweight Model Context Protocol (MCP) JSON-RPC 2.0 server over stdio.
    /// Supports both newline-delimited JSON-RPC (standard MCP 2024-11-05+) and
    /// Content-Length framed messages with automatic reply framing match.
    /// </summary>
    public sealed class McpServer
    {
        public const string ProtocolVersion = "2024-11-05";
        public const string ServerName = "tiagen";
        public const string ServerVersion = "1.1.0";

        private readonly Func<string, JObject, ToolResult> _toolDispatcher;
        private readonly List<McpToolDefinition> _tools;

        public McpServer(Func<string, JObject, ToolResult> toolDispatcher)
        {
            _toolDispatcher = toolDispatcher ?? throw new ArgumentNullException(nameof(toolDispatcher));
            _tools = BuildToolCatalog();
        }

        public IReadOnlyList<McpToolDefinition> Tools => _tools;

        public void RunStdioLoop(TextReader input, TextWriter output)
        {
            if (input == null) throw new ArgumentNullException(nameof(input));
            if (output == null) throw new ArgumentNullException(nameof(output));

            while (TryReadMessage(input, out string payload, out bool useContentLengthFraming))
            {
                if (string.IsNullOrWhiteSpace(payload))
                    continue;

                string response = HandleJsonRpcMessage(payload);
                if (response != null)
                {
                    WriteMessage(output, response, useContentLengthFraming);
                }
            }
        }

        public string HandleJsonRpcMessage(string rawJson)
        {
            JObject req;
            try
            {
                req = JObject.Parse(rawJson);
            }
            catch (Exception ex)
            {
                return BuildErrorResponse(null, -32700, "Parse error: " + ex.Message);
            }

            JToken id = req["id"];
            string method = req.Value<string>("method");
            JObject @params = req["params"] as JObject ?? new JObject();

            if (string.IsNullOrWhiteSpace(method))
            {
                return id == null ? null : BuildErrorResponse(id, -32600, "Invalid Request: missing 'method'.");
            }

            bool isNotification = id == null || id.Type == JTokenType.Null;

            try
            {
                switch (method)
                {
                    case "initialize":
                        return BuildSuccessResponse(id, new JObject
                        {
                            ["protocolVersion"] = ProtocolVersion,
                            ["capabilities"] = new JObject
                            {
                                ["tools"] = new JObject { ["listChanged"] = false }
                            },
                            ["serverInfo"] = new JObject
                            {
                                ["name"] = ServerName,
                                ["version"] = ServerVersion
                            }
                        });

                    case "notifications/initialized":
                    case "notifications/cancelled":
                        return null;

                    case "ping":
                        return isNotification ? null : BuildSuccessResponse(id, new JObject());

                    case "tools/list":
                        return BuildSuccessResponse(id, new JObject
                        {
                            ["tools"] = JArray.FromObject(_tools)
                        });

                    case "tools/call":
                    {
                        string toolName = @params.Value<string>("name");
                        JObject toolArgs = @params["arguments"] as JObject ?? new JObject();
                        if (string.IsNullOrWhiteSpace(toolName))
                            return BuildErrorResponse(id, -32602, "Invalid params: 'name' is required.");

                        ToolResult toolResult;
                        try
                        {
                            toolResult = _toolDispatcher(toolName, toolArgs);
                        }
                        catch (Exception ex)
                        {
                            toolResult = new ToolResult { Command = toolName, Ok = false, ExitCode = 1 };
                            toolResult.Diagnostics.Add(new DiagnosticIssue
                            {
                                Code = "MCP_TOOL_EXCEPTION",
                                Severity = DiagnosticSeverity.Error,
                                Message = ex.Message
                            });
                        }

                        if (toolResult == null)
                        {
                            return BuildErrorResponse(id, -32601, $"Unknown tool '{toolName}'.");
                        }

                        string resultJson = toolResult.ToJson(indented: false);
                        return BuildSuccessResponse(id, new JObject
                        {
                            ["content"] = new JArray
                            {
                                new JObject
                                {
                                    ["type"] = "text",
                                    ["text"] = resultJson
                                }
                            },
                            ["isError"] = !toolResult.Ok
                        });
                    }

                    default:
                        return isNotification ? null : BuildErrorResponse(id, -32601, $"Method not found: '{method}'.");
                }
            }
            catch (Exception ex)
            {
                return isNotification ? null : BuildErrorResponse(id, -32603, "Internal error: " + ex.Message);
            }
        }

        private static bool TryReadMessage(TextReader reader, out string message, out bool useContentLengthFraming)
        {
            message = null;
            useContentLengthFraming = false;

            while (true)
            {
                string line = reader.ReadLine();
                if (line == null) return false;

                string trimmed = line.Trim();
                if (trimmed.Length == 0) continue;

                if (trimmed.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                {
                    useContentLengthFraming = true;
                    string lenPart = trimmed.Substring("Content-Length:".Length).Trim();
                    if (!int.TryParse(lenPart, NumberStyles.Integer, CultureInfo.InvariantCulture, out int contentLength) || contentLength < 0)
                        continue;

                    string headerLine;
                    while ((headerLine = reader.ReadLine()) != null && headerLine.Length > 0) { }

                    char[] buffer = new char[contentLength];
                    int totalRead = 0;
                    while (totalRead < contentLength)
                    {
                        int n = reader.Read(buffer, totalRead, contentLength - totalRead);
                        if (n <= 0) break;
                        totalRead += n;
                    }
                    message = new string(buffer, 0, totalRead);
                    return true;
                }

                message = trimmed;
                return true;
            }
        }

        private static void WriteMessage(TextWriter writer, string json, bool useContentLengthFraming)
        {
            if (useContentLengthFraming)
            {
                int byteCount = Encoding.UTF8.GetByteCount(json);
                writer.Write($"Content-Length: {byteCount}\r\n\r\n{json}");
            }
            else
            {
                writer.WriteLine(json);
            }
            writer.Flush();
        }

        private static string BuildSuccessResponse(JToken id, JToken result)
        {
            return new JObject
            {
                ["jsonrpc"] = "2.0",
                ["id"] = id ?? JValue.CreateNull(),
                ["result"] = result
            }.ToString(Formatting.None);
        }

        private static string BuildErrorResponse(JToken id, int code, string message)
        {
            return new JObject
            {
                ["jsonrpc"] = "2.0",
                ["id"] = id ?? JValue.CreateNull(),
                ["error"] = new JObject
                {
                    ["code"] = code,
                    ["message"] = message
                }
            }.ToString(Formatting.None);
        }

        private static List<McpToolDefinition> BuildToolCatalog()
        {
            return new List<McpToolDefinition>
            {
                Tool("tiagen_doctor", "Check local TIA Portal Openness V17-V20 installation, user group, and whitelist status.",
                    Obj(Props(("tiaVersion", "integer", "Target TIA Portal major version (17-20).")))),

                Tool("tiagen_capabilities", "Return TiaGen version, supported commands, exit codes, and implemented features.",
                    Obj(new JObject())),

                Tool("tiagen_plan", "Validate a TiaGen JSON manifest offline and return the resolved execution plan.",
                    Obj(Props(("manifestPath", "string", "Path to manifest.json.")), "manifestPath")),

                Tool("tiagen_compile_lad", "Validate and compile a declarative .lad.json file into TIA Portal SimaticML XML offline.",
                    Obj(Props(
                        ("ladPath", "string", "Path to .lad.json file."),
                        ("outputPath", "string", "Optional output .xml file path."),
                        ("tiaVersion", "integer", "Target TIA major version (default 17).")), "ladPath")),

                Tool("tiagen_diff", "Compare two 'tiagen export' directories offline (hardware, PLC/HMI tags, per-block diffs, SINAMICS drive params).",
                    Obj(Props(
                        ("baseDir", "string", "Baseline export directory."),
                        ("targetDir", "string", "Target export directory."),
                        ("markdownOutputPath", "string", "Optional path to write Markdown diff report.")), "baseDir", "targetDir")),

                Tool("tiagen_topology", "Inspect TIA Portal project topology (subnets, IO-Systems, PLC/HMI/VFD devices and block counts).",
                    Obj(Props(
                        ("projectPath", "string", "Path to .ap17-.ap20 project file."),
                        ("depth", "string", "summary | tree (default summary)."),
                        ("attach", "boolean", "Attach to running TIA Portal instance.")), "projectPath")),

                Tool("tiagen_export", "Export AI-friendly context and/or raw SimaticML from a TIA Portal project (PLC, HMI, VFD, Hardware, CAx).",
                    Obj(Props(
                        ("projectPath", "string", "Path to .ap17-.ap20 project file."),
                        ("outputDir", "string", "Output directory for exported files."),
                        ("format", "string", "ai | raw | both (default ai)."),
                        ("devices", "array", "Optional list of device name patterns."),
                        ("roles", "array", "Optional list of device roles (PLC, HMI, VFD, IO)."),
                        ("scopes", "array", "Optional scopes (all, hardware, plc-tags, plc-types, program-blocks, technology-objects, hmi-all, hmi-tags, hmi-screens, hmi-scripts, hmi-textlists, hmi-connections, drive-params, cax)."),
                        ("blocks", "array", "Optional PLC block name wildcard patterns."),
                        ("blockGroups", "array", "Optional PLC block group patterns."),
                        ("compileBeforeExport", "boolean", "Compile matched PLCs before export."),
                        ("attach", "boolean", "Attach to running TIA Portal instance.")), "projectPath", "outputDir")),

                Tool("tiagen_build", "Generate or update a full TIA Portal project from a manifest.json (hardware, multi-PLC, HMI, compilation).",
                    Obj(Props(
                        ("manifestPath", "string", "Path to manifest.json."),
                        ("ui", "boolean", "Launch TIA Portal with UI."),
                        ("attach", "boolean", "Attach to running TIA Portal instance.")), "manifestPath")),

                Tool("tiagen_apply", "Apply incremental changes (files, patch.json, tags, DB start values, block deletions) to an existing TIA project with automatic .zap backup and Safety/Know-How guards.",
                    Obj(Props(
                        ("projectPath", "string", "Path to .ap17-.ap20 project file."),
                        ("device", "string", "Target PLC or HMI device name."),
                        ("patchFile", "string", "Optional path to patch.json."),
                        ("files", "array", "Optional list of .scl/.udt/.db/.xml/.lad.json files."),
                        ("targetGroup", "string", "Optional PLC target block/type folder."),
                        ("tags", "array", "Optional tags formatted as 'Table:Name:DataType:Address'."),
                        ("startValues", "array", "Optional DB overrides formatted as 'DbName.Member=Value'."),
                        ("deleteBlocks", "array", "Optional block names to delete."),
                        ("dryRun", "boolean", "Validate and preview changes offline without opening TIA Portal."),
                        ("backup", "boolean", "Create automatic .zap backup before editing (default true)."),
                        ("compile", "boolean", "Compile target device after apply (default true)."),
                        ("save", "boolean", "Save project on successful compile (default true)."),
                        ("allowProtected", "boolean", "Allow modifying Know-How Protected blocks/UDTs."),
                        ("allowSafety", "boolean", "Allow modifying Safety (F_*) blocks."),
                        ("timeoutSeconds", "integer", "Optional Openness execution timeout in seconds."),
                        ("attach", "boolean", "Attach to running TIA Portal instance.")), "projectPath")),

                Tool("tiagen_verify", "Open a TIA Portal project and compile all PLC stations without modifying the project.",
                    Obj(Props(
                        ("projectPath", "string", "Path to .ap17-.ap20 project file."),
                        ("attach", "boolean", "Attach to running TIA Portal instance.")), "projectPath"))
            };
        }

        private static McpToolDefinition Tool(string name, string description, JObject schema) =>
            new McpToolDefinition { Name = name, Description = description, InputSchema = schema };

        private static JObject Obj(JObject props, params string[] required)
        {
            var o = new JObject
            {
                ["type"] = "object",
                ["properties"] = props
            };
            if (required != null && required.Length > 0)
                o["required"] = new JArray(required);
            return o;
        }

        private static JObject Props(params (string name, string type, string desc)[] items)
        {
            var p = new JObject();
            foreach (var it in items)
            {
                var prop = new JObject
                {
                    ["type"] = it.type,
                    ["description"] = it.desc
                };
                if (it.type == "array")
                    prop["items"] = new JObject { ["type"] = "string" };
                p[it.name] = prop;
            }
            return p;
        }
    }
}
