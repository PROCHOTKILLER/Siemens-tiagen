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
                ["version"] = "0.2.0",
                ["targetTiaPortal"] = "V17 (net48 host, forward-compatible via Registry lookup)",
                ["commands"] = new[] { "doctor", "setup whitelist", "capabilities", "schema", "plan", "build", "verify", "inspect" },
                ["plcFeatures"] = new[]
                {
                    "Projects.Create / OpenWithUpgrade / Retrieve / Archive (.zap17)",
                    "LanguageSettings activation before import",
                    "Subnets + Devices.CreateWithItem + PlugNew + IP/SubnetMask + StartAddress",
                    "PlcTagTables + PlcTags + PlcUserConstants",
                    "ExternalSources (.udt/.scl/.db/.awl) -> GenerateBlocksFromSource into subgroups (V17)",
                    "CreateInstanceDB + direct DB StartValue override (V17)",
                    "ICompilable.Compile() recursive diagnostics"
                },
                ["plannedSprint2And3"] = new[]
                {
                    "CAx/AutomationML (.aml) hardware import/export",
                    "GlobalLibraries MasterCopies & LibraryTypeVersion instantiation",
                    "HMI Classic (XML/SiVArc) & WinCC Unified (HmiSoftware API)",
                    "Technology Objects (PID_Compact, Motion Control)"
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
    ""hardware"": { ""type"": ""object"" },
    ""plc"": { ""type"": ""object"" }
  }
}";
        }
    }
}
