using System.Collections.Generic;
using System.Linq;
using TiaGen.Core.CommandLine;
using TiaGen.Core.Localization;
using TiaGen.Core.Runtime;

namespace TiaGen.Core.Schema
{
    /// <summary>What this version of the tool can do, for scripts and AI clients. The texts are part of the contract and stay English.</summary>
    public static class CapabilitiesProvider
    {
        public static Dictionary<string, object> GetCapabilities()
        {
            return new Dictionary<string, object>
            {
                ["tool"] = "tiagen",
                ["version"] = ToolVersion.Current,
                ["supportedTiaMajorVersions"] = new[] { 17, 18, 19, 20 },
                ["languages"] = UiLanguage.Supported,
                ["exitCodes"] = new Dictionary<string, string>
                {
                    ["0"] = "Success (or no differences in diff)",
                    ["1"] = "Validation, CLI, guard, timeout, or Openness runtime error",
                    ["2"] = "TIA Portal compiler reported errors",
                    ["3"] = "Differences detected by 'tiagen diff --exit-code'"
                },
                ["supportedCommands"] = CommandCatalog.Commands.Select(c => c.Name).ToArray(),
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
                    "Data block import from SimaticML (source kind XmlDb), PLC tag table XML import and a second source stage after Technology Objects",
                    "Device item and channel attributes (inline or from an exported hardware.json), Startdrive telegram and p-parameters",
                    "Project graphics export (scope graphics) and import (project.graphicsDirectory)",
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
            return SchemaLibrary.GetSchemaJson("manifest");
        }
    }
}
