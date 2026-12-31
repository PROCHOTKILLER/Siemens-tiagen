using System;
using System.Collections.Generic;
using System.IO;
using TiaGen.Core.Apply;
using TiaGen.Core.Json;
using TiaGen.Core.Manifest;
using Xunit;

namespace TiaGen.Core.Tests
{
    public sealed class ApplyPatchPlannerTests
    {
        [Fact]
        public void ApplyPatchPlanner_Extracts_BlockNames_From_Scl_Xml_And_Lad()
        {
            string tmpDir = Path.Combine(Path.GetTempPath(), "tiagen-apply-names-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpDir);

            try
            {
                string sclFile = Path.Combine(tmpDir, "blocks.scl");
                File.WriteAllText(sclFile, "FUNCTION_BLOCK \"FB_Pump\"\nEND_FUNCTION_BLOCK\nDATA_BLOCK \"DB_Pump\"\nEND_DATA_BLOCK\n");

                string xmlFile = Path.Combine(tmpDir, "block.xml");
                File.WriteAllText(xmlFile, "<Document><SW.Blocks.FB ID=\"0\"><AttributeList><Name>FB_XmlPump</Name></AttributeList></SW.Blocks.FB></Document>");

                Assert.Equal(new[] { "FB_Pump", "DB_Pump" }, SourceNameScanner.Scan(sclFile).Blocks);
                Assert.Equal(new[] { "FB_XmlPump" }, SourceNameScanner.Scan(xmlFile).Blocks);
            }
            finally
            {
                try { Directory.Delete(tmpDir, true); } catch { }
            }
        }

        [Fact]
        public void ApplyPatchPlanner_Parses_Cli_Tags_And_StartValues()
        {
            Assert.True(CliPatchArguments.TryParseTag("IO_Tags:Motor_Run:Bool:%Q0.0", out string tbl, out TagSpec tag, out string err1));
            Assert.Null(err1);
            Assert.Equal("IO_Tags", tbl);
            Assert.Equal("Motor_Run", tag.Name);
            Assert.Equal("Bool", tag.DataType);
            Assert.Equal("%Q0.0", tag.Address);

            Assert.True(CliPatchArguments.TryParseTag("EmergencyStop:Bool:%I0.0", out string defTbl, out TagSpec tag2, out string err2));
            Assert.Null(err2);
            Assert.Equal("Default tag table", defTbl);
            Assert.Equal("EmergencyStop", tag2.Name);

            Assert.False(CliPatchArguments.TryParseTag("BrokenTag", out _, out _, out string badTagErr));
            Assert.NotNull(badTagErr);

            Assert.True(CliPatchArguments.TryParseStartValue("DB_Process.Zone1.Setpoint=125.5", out StartValueOverrideSpec sv, out string err3));
            Assert.Null(err3);
            Assert.Equal("DB_Process", sv.DbName);
            Assert.Equal("Zone1.Setpoint", sv.MemberPath);
            Assert.Equal("125.5", sv.Value);

            Assert.False(CliPatchArguments.TryParseStartValue("NoDot=10", out _, out string badSvErr));
            Assert.NotNull(badSvErr);
        }

        [Fact]
        public void ApplyPatchPlanner_Validates_Patch_Files_And_Merges_Cli_Overrides()
        {
            string tmpDir = Path.Combine(Path.GetTempPath(), "tiagen-apply-plan-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpDir);
            string fakeProj = Path.Combine(tmpDir, "Demo.ap17");
            string sclFile = Path.Combine(tmpDir, "FB_New.scl");
            string patchFile = Path.Combine(tmpDir, "patch.json");

            File.WriteAllText(fakeProj, "stub");
            File.WriteAllText(sclFile, "FUNCTION_BLOCK \"FB_New\"\nEND_FUNCTION_BLOCK\n");
            File.WriteAllText(patchFile, "{\"targetDevice\":\"PLC_1\",\"plc\":{\"deleteBlocks\":[\"FB_Old\"]}}");

            try
            {
                var req = new ApplyRequest
                {
                    ProjectPath = fakeProj,
                    PatchFile = patchFile,
                    SourceFiles = new List<string> { sclFile },
                    TargetGroup = "02_Motors",
                    CliTags = new List<string> { "IO:Pump_Cmd:Bool:%Q1.0" },
                    CliStartValues = new List<string> { "DB_Config.MaxSpeed=1500" }
                };

                ApplyPlanOutcome outcome = ApplyPatchPlanner.BuildPlan(req);
                Assert.False(outcome.HasErrors);
                Assert.True(outcome.Plan.HasPlcChanges);
                Assert.Equal("PLC_1", outcome.Plan.TargetDevice);
                Assert.Contains("FB_New", outcome.Plan.AffectedBlockNames);
                Assert.Contains("FB_Old", outcome.Plan.AffectedBlockNames);
                Assert.Contains("DB_Config", outcome.Plan.AffectedBlockNames);
                Assert.Single(outcome.Plan.PlcPlan.ResolvedSources);
                Assert.Equal("02_Motors", outcome.Plan.PlcPlan.ResolvedSources[0].TargetGroup);
            }
            finally
            {
                try { Directory.Delete(tmpDir, true); } catch { }
            }
        }

        [Fact]
        public void ApplyPatchPlanner_Plans_Hmi_Deletions_Without_Other_Changes()
        {
            string tmpDir = Path.Combine(Path.GetTempPath(), "tiagen-apply-del-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpDir);
            string fakeProj = Path.Combine(tmpDir, "Demo.ap17");
            string patchFile = Path.Combine(tmpDir, "patch.json");
            File.WriteAllText(fakeProj, "stub");

            try
            {
                var req = new ApplyRequest { ProjectPath = fakeProj, PatchFile = patchFile };

                File.WriteAllText(patchFile, "{\"targetDevice\":\"HMI_1\",\"hmi\":{\"deleteScreens\":[\" Old \",\"old\",\"\"],\"deletePopups\":[\"Step 1\",\"Step 2\"]}}");
                ApplyPlanOutcome outcome = ApplyPatchPlanner.BuildPlan(req);
                Assert.False(outcome.HasErrors);
                Assert.True(outcome.Plan.HasHmiChanges);
                Assert.False(outcome.Plan.HasPlcChanges);
                Assert.Equal("HMI_1", outcome.Plan.HmiPlan.TargetDevice);
                Assert.Equal(new[] { "Old" }, outcome.Plan.DeleteScreens);
                Assert.Equal(new[] { "Step 1", "Step 2" }, outcome.Plan.DeletePopups);

                File.WriteAllText(patchFile, "{\"hmi\":{\"deleteScreens\":[\" \"],\"deletePopups\":null}}");
                Assert.Contains(ApplyPatchPlanner.BuildPlan(req).Diagnostics, d => d.Code == "APPLY_EMPTY");
            }
            finally
            {
                try { Directory.Delete(tmpDir, true); } catch { }
            }
        }

        [Fact]
        public void Manifest_Rejects_Hmi_Deletions()
        {
            Assert.Throws<InvalidDataException>(() =>
                StrictJson.Deserialize<ProjectManifest>("{\"hmis\":[{\"deleteScreens\":[\"Old\"]}]}", "manifest.json"));
        }

        [Fact]
        public void ApplyPatchPlanner_Rejects_Empty_Patch_And_Invalid_Extensions()
        {
            string tmpDir = Path.Combine(Path.GetTempPath(), "tiagen-apply-bad-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpDir);
            string fakeProj = Path.Combine(tmpDir, "Demo.ap17");
            string badFile = Path.Combine(tmpDir, "notes.txt");
            File.WriteAllText(fakeProj, "stub");
            File.WriteAllText(badFile, "hello");

            try
            {
                ApplyPlanOutcome emptyOut = ApplyPatchPlanner.BuildPlan(new ApplyRequest { ProjectPath = fakeProj });
                Assert.True(emptyOut.HasErrors);
                Assert.Contains(emptyOut.Diagnostics, d => d.Code == "APPLY_EMPTY");

                ApplyPlanOutcome badExtOut = ApplyPatchPlanner.BuildPlan(new ApplyRequest
                {
                    ProjectPath = fakeProj,
                    SourceFiles = new List<string> { badFile }
                });
                Assert.True(badExtOut.HasErrors);
                Assert.Contains(badExtOut.Diagnostics, d => d.Code == "APPLY_SRC_EXT");
            }
            finally
            {
                try { Directory.Delete(tmpDir, true); } catch { }
            }
        }

        [Fact]
        public void ApplySafetyGuard_Identifies_Safety_Programming_Languages()
        {
            Assert.True(ApplyPatchPlanner.IsSafetyProgrammingLanguage("F_LAD"));
            Assert.True(ApplyPatchPlanner.IsSafetyProgrammingLanguage("F_FBD"));
            Assert.True(ApplyPatchPlanner.IsSafetyProgrammingLanguage("F_DB"));
            Assert.True(ApplyPatchPlanner.IsSafetyProgrammingLanguage("f_stl"));
            Assert.False(ApplyPatchPlanner.IsSafetyProgrammingLanguage("LAD"));
            Assert.False(ApplyPatchPlanner.IsSafetyProgrammingLanguage("SCL"));
            Assert.False(ApplyPatchPlanner.IsSafetyProgrammingLanguage("DB"));
        }

        [Fact]
        public void ApplyPatchPlanner_Extracts_Udt_Names_And_Infers_Tia_Version_From_Extension()
        {
            string tmpDir = Path.Combine(Path.GetTempPath(), "tiagen-udt-ext-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpDir);

            try
            {
                string udtFile = Path.Combine(tmpDir, "types.udt");
                File.WriteAllText(udtFile, "TYPE \"UDT_MotorCmd\"\nSTRUCT\n  Start : Bool;\nEND_STRUCT;\nEND_TYPE\n");

                string xmlTypeFile = Path.Combine(tmpDir, "type.xml");
                File.WriteAllText(xmlTypeFile, "<Document><SW.Types.PlcStruct ID=\"0\"><AttributeList><Name>UDT_XmlStatus</Name></AttributeList></SW.Types.PlcStruct></Document>");

                Assert.Equal(new[] { "UDT_MotorCmd" }, SourceNameScanner.Scan(udtFile).Types);
                Assert.Equal(new[] { "UDT_XmlStatus" }, SourceNameScanner.Scan(xmlTypeFile).Types);

                Assert.Equal(17, ApplyPatchPlanner.InferTiaMajorVersionFromPath("Demo.ap17"));
                Assert.Equal(18, ApplyPatchPlanner.InferTiaMajorVersionFromPath("Demo.ap18"));
                Assert.Equal(19, ApplyPatchPlanner.InferTiaMajorVersionFromPath("Demo.ap19"));
                Assert.Equal(20, ApplyPatchPlanner.InferTiaMajorVersionFromPath("Demo.ap20"));
                Assert.Equal(17, ApplyPatchPlanner.InferTiaMajorVersionFromPath("Demo.unknown", 17));
            }
            finally
            {
                try { Directory.Delete(tmpDir, true); } catch { }
            }
        }
    }
}
