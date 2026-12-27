using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using TiaGen.Core.Localization;
using TiaGen.Core.Resources;

namespace TiaGen.Core.Mcp
{
    /// <summary>
    /// What the person who starts the server allows its client to do.
    /// </summary>
    /// <remarks>
    /// [INTENT AND RATIONALE] The client is usually a language model. It may ask for these switches, but only a command-line
    /// option of <c>tiagen mcp</c> can grant them.
    /// </remarks>
    public sealed class McpPermissions
    {
        public bool AllowSafety { get; set; }

        public bool AllowProtected { get; set; }

        public bool AllowNoBackup { get; set; }

        /// <summary>Returns one message per argument that this server was not started for.</summary>
        public List<string> FindViolations(string toolName, JObject arguments)
        {
            var violations = new List<string>();
            if (toolName != "tiagen_apply" || IsTrue(arguments, "dryRun")) return violations;

            if (!AllowSafety && IsTrue(arguments, "allowSafety"))
                violations.Add(Refusal("allowSafety", "--allow-safety"));
            if (!AllowProtected && IsTrue(arguments, "allowProtected"))
                violations.Add(Refusal("allowProtected", "--allow-protected"));
            if (!AllowNoBackup && arguments["backup"]?.Type == JTokenType.Boolean && !(bool)arguments["backup"])
                violations.Add(Refusal("backup=false", "--allow-no-backup"));
            return violations;
        }

        private static bool IsTrue(JObject arguments, string name) =>
            arguments[name]?.Type == JTokenType.Boolean && (bool)arguments[name];

        private static string Refusal(string argument, string option) =>
            TextFormat.Format(CoreText.Mcp_NotPermitted, argument, option);
    }
}
