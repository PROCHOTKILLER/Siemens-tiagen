using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace TiaGen.Core.Reporting
{
    [JsonConverter(typeof(StringEnumConverter))]
    public enum DiagnosticSeverity
    {
        Info,
        Warning,
        Error
    }

    public sealed class DiagnosticIssue
    {
        public string Code { get; set; }
        public DiagnosticSeverity Severity { get; set; }
        public string Message { get; set; }
        public string Path { get; set; }
        public List<string> Details { get; set; } = new List<string>();
    }

    public sealed class CompilerMessageItem
    {
        public string Path { get; set; }
        public string State { get; set; }
        public string Description { get; set; }
        public DateTime TimestampLocal { get; set; }
        public int ErrorCount { get; set; }
        public int WarningCount { get; set; }
    }

    public sealed class CompilerSummary
    {
        public string State { get; set; }
        public int ErrorCount { get; set; }
        public int WarningCount { get; set; }
        public List<CompilerMessageItem> Messages { get; set; } = new List<CompilerMessageItem>();
    }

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

        public string ToJson(bool indented = true)
        {
            return JsonConvert.SerializeObject(
                this,
                indented ? Formatting.Indented : Formatting.None,
                new JsonSerializerSettings { NullValueHandling = NullValueHandling.Ignore });
        }
    }
}
