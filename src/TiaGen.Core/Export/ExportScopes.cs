using System;
using System.Collections.Generic;
using System.Linq;
using TiaGen.Core.Localization;
using TiaGen.Core.Resources;

namespace TiaGen.Core.Export
{
    /// <summary>
    /// Names of the export scopes. The CLI options ("--plc-tags"), the MCP argument "scopes" and
    /// the help text all come from this list.
    /// </summary>
    public static class ExportScopes
    {
        public const string All = "all";

        private static readonly KeyValuePair<string, Action<ExportRequest>>[] Scopes =
        {
            Scope(All, r => r.AllScopes = true),
            Scope("hardware", r => r.ExportHardware = true),
            Scope("plc-tags", r => r.ExportPlcTags = true),
            Scope("plc-types", r => r.ExportPlcTypes = true),
            Scope("program-blocks", r => r.ExportProgramBlocks = true),
            Scope("technology-objects", r => r.ExportTechnologyObjects = true),
            Scope("hmi-all", r => r.ExportHmiTags = r.ExportHmiConnections = r.ExportHmiScreens =
                r.ExportHmiScripts = r.ExportHmiTextLists = r.ExportHmiAlarms = true),
            Scope("hmi-tags", r => r.ExportHmiTags = true),
            Scope("hmi-connections", r => r.ExportHmiConnections = true),
            Scope("hmi-screens", r => r.ExportHmiScreens = true),
            Scope("hmi-scripts", r => r.ExportHmiScripts = true),
            Scope("hmi-textlists", r => r.ExportHmiTextLists = true),
            Scope("hmi-alarms", r => r.ExportHmiAlarms = true),
            Scope("drive-params", r => r.ExportDriveParams = true),
            Scope("cax", r => r.ExportCax = true),
            Scope("graphics", r => r.ExportGraphics = true)
        };

        public static IReadOnlyList<string> Names { get; } = Scopes.Select(s => s.Key).ToArray();

        public static void Enable(ExportRequest request, IEnumerable<string> names)
        {
            foreach (string name in names)
            {
                Action<ExportRequest> enable = Scopes
                    .Where(s => string.Equals(s.Key, name, StringComparison.OrdinalIgnoreCase))
                    .Select(s => s.Value).FirstOrDefault()
                    ?? throw new ArgumentException(TextFormat.Format(CoreText.Export_UnknownScope, name, string.Join(", ", Names)));
                enable(request);
            }
        }

        private static KeyValuePair<string, Action<ExportRequest>> Scope(string name, Action<ExportRequest> enable) =>
            new KeyValuePair<string, Action<ExportRequest>>(name, enable);
    }
}
