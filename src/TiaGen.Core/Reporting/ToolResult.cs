using System.Collections.Generic;
using TiaGen.Core.Json;

namespace TiaGen.Core.Reporting
{
    public sealed class ToolResult
    {
        public bool Ok { get; set; }
        public string Command { get; set; }
        public int ExitCode { get; set; }
        public long DurationMs { get; set; }
        public Dictionary<string, object> Data { get; set; } = new Dictionary<string, object>();
        public List<string> Artifacts { get; set; } = new List<string>();
        public List<DiagnosticIssue> Diagnostics { get; set; } = new List<DiagnosticIssue>();
        public CompilerSummary Compiler { get; set; }

        /// <summary>JSON envelope for the console and MCP answers; passwords from the manifest are masked.</summary>
        public string ToJson(bool indented = true) => ReportJson.Serialize(this, indented);
    }
}
