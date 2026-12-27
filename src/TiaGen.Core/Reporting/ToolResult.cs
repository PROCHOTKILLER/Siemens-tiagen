using System.Collections.Generic;
using TiaGen.Core.Json;
using TiaGen.Core.Localization;
using TiaGen.Core.Runtime;

namespace TiaGen.Core.Reporting
{
    /// <summary>Result of one command: the JSON contract for scripts and MCP clients.</summary>
    /// <remarks>
    /// [ARCHITECTURE AND ADR] The names are written in camelCase. New properties may be added at any time. Renaming or
    /// removing one breaks callers and needs a new <see cref="SchemaVersion"/>. Results without a schema version come
    /// from 1.1.0 or older and use PascalCase. Only messages, details and action lines follow the language.
    /// </remarks>
    public sealed class ToolResult
    {
        public int SchemaVersion => 1;
        public string Tool => "tiagen";
        public string Version => ToolVersion.Current;

        /// <summary>Language of the messages in this result: en, de or pl.</summary>
        public string Language { get; } = UiLanguage.ActiveCode;

        public bool Ok { get; set; }
        public string Command { get; set; }
        public int ExitCode { get; set; }
        public long DurationMs { get; set; }
        public Dictionary<string, object> Data { get; set; } = new Dictionary<string, object>();
        public List<string> Artifacts { get; set; } = new List<string>();
        public List<DiagnosticIssue> Diagnostics { get; set; } = new List<DiagnosticIssue>();
        public CompilerSummary Compiler { get; set; }

        /// <summary>JSON envelope for the console and MCP answers; passwords from the manifest are masked.</summary>
        public string ToJson(bool indented = true, bool asciiOnly = false) =>
            ReportJson.Serialize(this, indented, asciiOnly: asciiOnly);
    }
}
