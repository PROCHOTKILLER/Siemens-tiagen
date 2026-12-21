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
                ["version"] = "0.5.1",
                ["targetTiaPortal"] = "V17 (net48 host, forward-compatible via Registry lookup)",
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
                    "compile-lad",
                    "export-blocks"
                },
                ["plcFeatures"] = new[]
                {
                    "Projects.Create / OpenWithUpgrade / Retrieve / Archive (.zap17)",
                    "LanguageSettings activation before import",
                    "GlobalLibraries (.al17) & ProjectLibrary: MasterCopies & versioned LibraryTypeVersion instantiation",
                    "Subnets + Devices.CreateWithItem / Devices.CreateFrom(MasterCopy) + PlugNew + IP/SubnetMask + StartAddress",
                    "TIA V17 CPU Security (PlcAccessLevelProvider, PlcMasterSecretConfigurator, DisplayProtection)",
                    "PlcTagTables + PlcTags + PlcUserConstants",
                    "ExternalSources (.udt/.scl/.db/.awl) -> GenerateBlocksFromSource into subgroups (V17)",
                    "LAD / SimaticML XML (.lad.json compiler + .xml Blocks.Import / Blocks.Export, FlgNet/v4 + Interface/v5)",
                    "Project topology discovery (DeviceGroups, Subnets, PROFINET IoSystems, PLC/HMI/VFD/IO role classification)",
                    "Selective multi-device export (--device/--group/--plc/--hmi/--vfd/--block-group/--block, --compile-before-export, --format raw|ai|both) with SimaticML -> AI LAD/SCL summarizer",
                    "CreateInstanceDB + direct DB StartValue override (V17)",
                    "WinCC Comfort/Advanced HMI export (--hmi-tags/--hmi-connections/--hmi-screens/--hmi-scripts/--hmi-textlists) with AI summarizer",
                    "SINAMICS Startdrive VFD export (--drive-params: DriveObjects, Telegrams, IO addresses & parameters)",
                    "ICompilable.Compile() recursive diagnostics"
                },
                ["roadmap"] = new[]
                {
                    "v0.6.0: WinCC Unified (HmiSoftware) export & PROFINET IoSystem / CAx (.aml) project generation",
                    "v0.6.0: PROFINET IoSystem generation & CAx/AutomationML (.aml) hardware import/export",
                    "v0.7.0: Extended LAD/FBD instruction set (CTU/SR/Math) & Technology Objects generation"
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
    ""hardware"": { ""type"": ""object"" },
    ""plc"": { ""type"": ""object"" }
  }
}";
        }
    }
}
