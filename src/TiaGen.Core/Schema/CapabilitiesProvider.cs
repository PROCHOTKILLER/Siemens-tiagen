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
                ["version"] = "0.9.0",
                ["targetTiaPortal"] = "V17 (net48 single-file portable host, forward-compatible via Registry lookup)",
                ["commands"] = new[]
                {
                    "doctor",
                    "setup whitelist",
                    "capabilities",
                    "schema",
                    "plan",
                    "build",
                    "verify",
                    "inspect",
                    "inspect-library",
                    "topology",
                    "export",
                    "cax export",
                    "cax import",
                    "compile-lad",
                    "export-blocks"
                },
                ["plcFeatures"] = new[]
                {
                    "Projects.Create / OpenWithUpgrade / Retrieve / Archive (.zap17)",
                    "LanguageSettings activation before import",
                    "GlobalLibraries (.al17) & ProjectLibrary: MasterCopies & versioned LibraryTypeVersion instantiation",
                    "Subnets + DeviceUserGroups (nested device folders) + Devices.CreateWithItem / CreateFrom(MasterCopy) + PlugNew + IP/SubnetMask + StartAddress",
                    "PROFINET IoSystem generation (IoController.CreateIoSystem + IoConnector.ConnectToIoSystem + PnDeviceName/PnDeviceNumber)",
                    "CAx / AutomationML (.aml) hardware import & export via CaxProvider (manifest strategy=Aml, export --cax, cax import/export)",
                    "TIA V17 CPU Security (PlcAccessLevelProvider, PlcMasterSecretConfigurator, DisplayProtection)",
                    "PlcTagTables + PlcTags + PlcUserConstants",
                    "ExternalSources (.udt/.scl/.db/.awl) -> GenerateBlocksFromSource into subgroups (V17)",
                    "LAD / SimaticML XML (.lad.json compiler with TON/TOF/TP/TONR, CTU/CTD/CTUD, SR/RS, InRange/OutRange, Add/Sub/Mul/Div/Mod, Convert, NORM_X/SCALE_X, EN/ENO chaining + .xml Blocks.Import/Export)",
                    "Technology Objects generation & parameterization (TechnologicalInstanceDB Create / Import XML / MasterCopy + Parameters & nested StartValue overrides: PID_Compact, PID_Temp, TO_SpeedAxis, TO_PositioningAxis)",
                    "Project topology discovery (DeviceGroups, Subnets, PROFINET IoSystems, PLC/HMI/VFD/IO role classification)",
                    "Selective multi-device export (--device/--group/--plc/--hmi/--vfd/--block-group/--block, --compile-before-export, --cax, --format raw|ai|both) with SimaticML -> AI LAD/SCL summarizer",
                    "CreateInstanceDB + direct DB StartValue override (V17)",
                    "WinCC Comfort/Advanced (HmiTarget) & WinCC Unified (HmiSoftware via reflection) HMI export (--hmi-tags/--hmi-connections/--hmi-screens/--hmi-scripts/--hmi-textlists/--hmi-alarms)",
                    "SINAMICS Startdrive VFD export (--drive-params: DriveObjects, Telegrams, IO addresses & parameters with BICO-safe serialization)",
                    "Multi-PLC manifest builds ($.plcs[]) with per-CPU compilation & merged compiler diagnostics",
                    "HMI manifest generation & import ($.hmis[]): XML imports (Connections/TagTables/Tags/Screens/Templates/Popups/Scripts/TextLists/Cycles/Graphics), Library MasterCopies/Types, declarative HMI TagTables, TextLists & Screens (SimaticML XML on Comfort/Advanced + native TagTables/Connections on Unified), Slidein/GraphicList XML imports, and per-station compile toggle",
                    "Incremental project patching (tiagen apply) with automatic .zap17 backup, Know-How & Safety (F_*) block guards, CLI flags & JSON patches, and safe compile-before-save",
                    "Offline semantic & line-based export diffing (tiagen diff) across hardware, PLC/HMI tags, blocks, UDTs, TOs, HMI screens/scripts & SINAMICS drive parameters (JSON + Markdown report)",
                    "ICompilable.Compile() recursive diagnostics"
                },
                ["roadmap"] = new[]
                {
                    "v1.0.0: MCP server mode for AI coding agents & multi-version TIA V18/V19/V20 verification"
                }
            };
        }

        public static string GetManifestSchemaSummaryJson()
        {
            return @"{
  ""$schema"": ""http://json-schema.org/draft-07/schema#"",
  ""title"": ""TiaGen Project Manifest v1.0 (TIA Portal V17)"",
  ""type"": ""object"",
  ""required"": [""schemaVersion"", ""project"", ""hardware""],
  ""properties"": {
    ""schemaVersion"": { ""type"": ""string"", ""const"": ""1.0"" },
    ""tia"": {
      ""type"": ""object"",
      ""properties"": {
        ""majorVersion"": { ""type"": ""integer"", ""minimum"": 17, ""default"": 17 },
        ""mode"": { ""type"": ""string"", ""enum"": [""WithoutUserInterface"", ""WithUserInterface""] },
        ""disableGlobalSearch"": { ""type"": ""boolean"", ""default"": true }
      }
    },
    ""project"": {
      ""type"": ""object"",
      ""required"": [""name"", ""targetDirectory""],
      ""properties"": {
        ""name"": { ""type"": ""string"" },
        ""targetDirectory"": { ""type"": ""string"" },
        ""mode"": { ""type"": ""string"", ""enum"": [""CreateNew"", ""CreateOrOverwrite"", ""OpenExisting"", ""RetrieveTemplate""] },
        ""templateArchive"": { ""type"": [""string"", ""null""] },
        ""simulationSupport"": { ""type"": ""boolean"" }
      }
    },
    ""libraries"": {
      ""type"": ""array"",
      ""items"": {
        ""type"": ""object"",
        ""required"": [""alias"", ""path""],
        ""properties"": {
          ""alias"": { ""type"": ""string"" },
          ""path"": { ""type"": ""string"" },
          ""openMode"": { ""type"": ""string"", ""enum"": [""ReadOnly"", ""ReadWrite""] }
        }
      }
    },
    ""hardware"": {
      ""type"": ""object"",
      ""properties"": {
        ""strategy"": { ""type"": ""string"", ""enum"": [""OpennessApi"", ""Aml""], ""default"": ""OpennessApi"" },
        ""amlImportFile"": { ""type"": [""string"", ""null""] },
        ""amlImportOptions"": { ""type"": ""string"", ""enum"": [""OverwriteTiaDevice"", ""RetainTiaDevice"", ""MoveToParkingLot""] },
        ""subnets"": { ""type"": ""array"" },
        ""devices"": { ""type"": ""array"" },
        ""ioSystems"": {
          ""type"": ""array"",
          ""items"": {
            ""type"": ""object"",
            ""required"": [""name"", ""controllerDevice""],
            ""properties"": {
              ""name"": { ""type"": ""string"" },
              ""subnet"": { ""type"": [""string"", ""null""] },
              ""controllerDevice"": { ""type"": ""string"" },
              ""ioDevices"": { ""type"": ""array"" }
            }
          }
        }
      }
    },
    ""plc"": { ""type"": ""object"" },
    ""plcs"": { ""type"": ""array"", ""items"": { ""type"": ""object"" } },
    ""hmis"": { ""type"": ""array"", ""items"": { ""type"": ""object"" } }
  }
}";
        }
    }
}
