using System.Collections.Generic;

namespace TiaGen.Core.Schema
{
    public static class CapabilitiesProvider
    {
        public static Dictionary<string, object> GetCapabilities()
        {
            return new Dictionary<string, object>
            {
                ["tool"] = "tiagen",
                ["version"] = "1.1.0",
                ["supportedTiaMajorVersions"] = new[] { 17, 18, 19, 20 },
                ["exitCodes"] = new Dictionary<string, string>
                {
                    ["0"] = "Success (or no differences in diff)",
                    ["1"] = "Validation, CLI, guard, timeout, or Openness runtime error",
                    ["2"] = "TIA Portal compiler reported errors",
                    ["3"] = "Differences detected by 'tiagen diff --exit-code'"
                },
                ["supportedCommands"] = new[]
                {
                    "doctor", "setup whitelist", "capabilities", "schema",
                    "plan", "build", "apply", "diff", "mcp",
                    "verify", "inspect", "inspect-library", "topology",
                    "export", "cax export", "cax import", "compile-lad", "export-blocks"
                },
                ["implementedFeatures"] = new[]
                {
                    "TIA Portal Openness V17-V20 discovery, auto-detection & dynamic PublicAPI assembly resolution",
                    "Openness Whitelist verification & automated registry setup",
                    "Project creation, opening, template archive retrieval (.zap17-.zap20) & archiving",
                    "Global Library (.al15-.al20) and ProjectLibrary inspection + MasterCopy/Type instantiation",
                    "Subnets + DeviceUserGroups (nested device folders) + Devices.CreateWithItem / CreateFrom(MasterCopy) + PlugNew + IP/SubnetMask + StartAddress",
                    "PROFINET IO-System creation & IO-Device linking (NetworkInterface.IoControllers / IoConnectors)",
                    "CAx / AutomationML (.aml) hardware import/export",
                    "PLC TagTables, PLC Tags & User Constants",
                    "ExternalSources (.scl, .udt, .db, .awl) -> GenerateBlocksFromSource + cleanup",
                    "Declarative LAD (.lad.json) -> SimaticML XML compiler (contacts, coils, edges, OR branches, SR/RS, TON/TOF/TP, CTU/CTD/CTUD, MOVE, comparators, math, NORM_X/SCALE_X, FB/FC calls)",
                    "Technology Objects (PID_Compact, PID_Temp, TO_SpeedAxis, TO_PositioningAxis, XML import, MasterCopy) with Replace/Skip/Fail/Update policies",
                    "Direct DB StartValue overrides (V17+ API with nested member paths)",
                    "Multi-PLC manifest builds ($.plcs[]) with per-CPU compilation & merged compiler diagnostics",
                    "HMI builds & imports ($.hmis[]): XML imports (Connections/TagTables/Tags/Screens/Templates/Popups/Slideins/Scripts/TextLists/Cycles/GraphicLists), Library imports, declarative TagTables/TextLists/Templates/Popups/Screens (Button, IOField, SymbolicIOField, Switch, Rectangle, TextField, Events, RangeAppearanceAnimation)",
                    "AI-ready export (PLC, HMI, SINAMICS Startdrive drives, Hardware, CAx) in Raw / AI / Both formats",
                    "Incremental project patching (tiagen apply) with --dry-run, automatic .zap backup, Know-How & Safety (F_*) block/UDT guards, --timeout, and safe compile-before-save",
                    "Offline semantic & line-based export diffing (tiagen diff) with per-block summary diffs, hardware/tag/drive semantic diffs, and Markdown/JSON output",
                    "Built-in Model Context Protocol server (tiagen mcp) over JSON-RPC 2.0 stdio for Claude Code, Cursor & VS Code Copilot",
                    "Formal Draft-07 JSON Schemas (tiagen schema --kind manifest|lad|patch)"
                }
            };
        }

        public static string GetManifestSchemaSummaryJson()
        {
            return SchemaLibrary.ManifestSchemaJson;
        }
    }
}
