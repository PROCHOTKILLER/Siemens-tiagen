using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TiaGen.Core.Localization;
using TiaGen.Core.Reporting;
using TiaGen.Core.Resources;
using TiaGen.Core.Runtime;

namespace TiaGen.Core.Mcp
{
    /// <summary>
    /// Lightweight Model Context Protocol (MCP) JSON-RPC 2.0 server over stdio.
    /// Answers in the framing of the request (one JSON per line, or Content-Length).
    /// </summary>
    public sealed class McpServer
    {
        public const string ProtocolVersion = "2024-11-05";
        public const string ServerName = "tiagen";

        private const int ParseError = -32700;
        private const int InvalidRequest = -32600;
        private const int MethodNotFound = -32601;
        private const int InvalidParams = -32602;
        private const int InternalError = -32603;

        private readonly Func<string, JObject, ToolResult> _toolDispatcher;
        private readonly McpPermissions _permissions;
        private readonly List<McpToolDefinition> _tools;

        public McpServer(Func<string, JObject, ToolResult> toolDispatcher, McpPermissions permissions = null)
        {
            _toolDispatcher = toolDispatcher ?? throw new ArgumentNullException(nameof(toolDispatcher));
            _permissions = permissions ?? new McpPermissions();
            _tools = McpToolCatalog.Build();
        }

        public IReadOnlyList<McpToolDefinition> Tools => _tools;

        public void RunStdioLoop(Stream input, Stream output)
        {
            if (input == null) throw new ArgumentNullException(nameof(input));
            if (output == null) throw new ArgumentNullException(nameof(output));

            var messages = new McpMessageStream(input, output);
            McpMessage message;
            while ((message = messages.Read()) != null)
            {
                string response = message.Error == null
                    ? HandleJsonRpcMessage(message.Text)
                    : BuildErrorResponse(null, ParseError, "Parse error: " + message.Error);
                if (response != null) messages.Write(response, message.UsesContentLength);
                if (message.IsFatal) return;
            }
        }

        /// <summary>Returns the response, or null for a notification. Never throws because of the message content.</summary>
        public string HandleJsonRpcMessage(string rawJson)
        {
            JToken root;
            try
            {
                root = Parse(rawJson);
            }
            catch (JsonException ex)
            {
                return BuildErrorResponse(null, ParseError, "Parse error: " + ex.Message);
            }

            if (!(root is JObject request))
                return BuildErrorResponse(null, InvalidRequest, "Invalid Request: a single JSON object is expected.");

            JToken id = request["id"];
            if (id != null && id.Type != JTokenType.Null && id.Type != JTokenType.String &&
                id.Type != JTokenType.Integer && id.Type != JTokenType.Float)
                return BuildErrorResponse(null, InvalidRequest, "Invalid Request: 'id' must be a string or a number.");

            // [INTENT AND RATIONALE] Notifications get no answer, so nothing is executed for them either.
            if (id == null || id.Type == JTokenType.Null) return null;

            if (request["method"]?.Type != JTokenType.String || string.IsNullOrWhiteSpace((string)request["method"]))
                return BuildErrorResponse(id, InvalidRequest, "Invalid Request: 'method' must be a non-empty string.");

            try
            {
                return HandleRequest(id, (string)request["method"], request["params"]);
            }
            catch (Exception ex)
            {
                return BuildErrorResponse(id, InternalError, "Internal error: " + ex.Message);
            }
        }

        private string HandleRequest(JToken id, string method, JToken parameters)
        {
            switch (method)
            {
                case "initialize":
                    return BuildSuccessResponse(id, new JObject
                    {
                        ["protocolVersion"] = ProtocolVersion,
                        ["capabilities"] = new JObject { ["tools"] = new JObject { ["listChanged"] = false } },
                        ["serverInfo"] = new JObject { ["name"] = ServerName, ["version"] = ToolVersion.Current }
                    });

                case "ping":
                    return BuildSuccessResponse(id, new JObject());

                case "tools/list":
                    return BuildSuccessResponse(id, new JObject { ["tools"] = JArray.FromObject(_tools) });

                case "tools/call":
                    return HandleToolCall(id, parameters);

                default:
                    return BuildErrorResponse(id, MethodNotFound, $"Method not found: '{method}'.");
            }
        }

        private string HandleToolCall(JToken id, JToken parameters)
        {
            if (!(parameters is JObject call) || call["name"]?.Type != JTokenType.String)
                return BuildErrorResponse(id, InvalidParams, "Invalid params: 'name' must be a string.");

            string toolName = (string)call["name"];
            McpToolDefinition tool = _tools.FirstOrDefault(t => t.Name == toolName);
            if (tool == null)
                return BuildErrorResponse(id, MethodNotFound, $"Unknown tool '{toolName}'.");

            JToken rawArguments = call["arguments"];
            if (rawArguments != null && rawArguments.Type != JTokenType.Null && !(rawArguments is JObject))
                return BuildErrorResponse(id, InvalidParams, "Invalid params: 'arguments' must be an object.");

            ToolResult result = Execute(tool, rawArguments as JObject ?? new JObject());
            return BuildSuccessResponse(id, new JObject
            {
                ["content"] = new JArray
                {
                    new JObject { ["type"] = "text", ["text"] = result.ToJson(indented: false) }
                },
                ["isError"] = !result.Ok
            });
        }

        // [ARCHITECTURE AND ADR] Refusals are tool results, not protocol errors: the client's model can read and correct them.
        private ToolResult Execute(McpToolDefinition tool, JObject arguments)
        {
            List<string> problems = McpArgumentValidator.Validate(tool.InputSchema, arguments);
            if (problems.Count > 0) return Refuse(tool.Name, "MCP_INVALID_ARGUMENT", problems);

            List<string> violations = _permissions.FindViolations(tool.Name, arguments);
            if (violations.Count > 0) return Refuse(tool.Name, "MCP_NOT_PERMITTED", violations);

            try
            {
                return _toolDispatcher(tool.Name, arguments)
                    ?? Refuse(tool.Name, "MCP_TOOL_EXCEPTION", new[] { TextFormat.Format(CoreText.Mcp_ToolNoResult, tool.Name) });
            }
            catch (Exception ex)
            {
                return Refuse(tool.Name, "MCP_TOOL_EXCEPTION", new[] { ex.Message });
            }
        }

        private static ToolResult Refuse(string toolName, string code, IEnumerable<string> messages)
        {
            var result = new ToolResult { Command = toolName, Ok = false, ExitCode = 1 };
            foreach (string message in messages)
            {
                result.Diagnostics.Add(new DiagnosticIssue
                {
                    Code = code,
                    Severity = DiagnosticSeverity.Error,
                    Message = message
                });
            }
            return result;
        }

        private static JToken Parse(string rawJson)
        {
            // [ERROR HANDLING AND EDGE CASES] Without DateParseHandling.None a string that looks like a date stops being a string.
            using (var reader = new JsonTextReader(new StringReader(rawJson)) { DateParseHandling = DateParseHandling.None })
            {
                JToken root = JToken.Load(reader, new JsonLoadSettings
                {
                    DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error
                });
                if (reader.Read()) throw new JsonReaderException("Unexpected content after the JSON document.");
                return root;
            }
        }

        private static string BuildSuccessResponse(JToken id, JToken result) =>
            new JObject { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result }.ToString(Formatting.None);

        private static string BuildErrorResponse(JToken id, int code, string message) =>
            new JObject
            {
                ["jsonrpc"] = "2.0",
                ["id"] = id ?? JValue.CreateNull(),
                ["error"] = new JObject { ["code"] = code, ["message"] = message }
            }.ToString(Formatting.None);
    }
}
