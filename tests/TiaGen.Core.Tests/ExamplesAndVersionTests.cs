using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using TiaGen.Core.Export;
using TiaGen.Core.Hmi;
using TiaGen.Core.Lad;
using TiaGen.Core.Manifest;
using TiaGen.Core.Mcp;
using TiaGen.Core.Planning;
using TiaGen.Core.Schema;
using Xunit;

namespace TiaGen.Core.Tests
{
    /// <summary>
    /// Keeps the shipped examples and the version constants in step with the code.
    /// </summary>
    public class ExamplesAndVersionTests
    {
        private static readonly string RepoRoot = FindRepoRoot();

        // demo-libraries needs a real .al17 library on disk, so it cannot be planned offline.
        public static IEnumerable<object[]> PlannableManifests() =>
            Directory.GetFiles(Path.Combine(RepoRoot, "examples"), "*manifest.json", SearchOption.AllDirectories)
                .Select(Relative)
                .Where(p => !p.Contains("demo-libraries"))
                .OrderBy(p => p, StringComparer.Ordinal)
                .Select(p => new object[] { p });

        public static IEnumerable<object[]> LadExamples() =>
            Directory.GetFiles(Path.Combine(RepoRoot, "examples"), "*.lad.json", SearchOption.AllDirectories)
                .Select(Relative)
                .OrderBy(p => p, StringComparer.Ordinal)
                .Select(p => new object[] { p });

        [Theory]
        [MemberData(nameof(PlannableManifests))]
        public void Example_Manifest_Passes_Offline_Planning(string relativePath)
        {
            ProjectManifest manifest = Load(relativePath, out string manifestDir);
            PlanOutcome outcome = new ProjectPlanner().CreatePlan(manifest, manifestDir);

            Assert.True(!outcome.HasErrors,
                string.Join(Environment.NewLine, outcome.Diagnostics.Select(d => $"{d.Code} {d.Path}: {d.Message}")));
        }

        [Theory]
        [MemberData(nameof(LadExamples))]
        public void Example_Lad_Block_Compiles_To_WellFormed_Xml(string relativePath)
        {
            LadBlockSpec spec = LadValidator.LoadFromFile(Path.Combine(RepoRoot, relativePath));

            Assert.Empty(LadValidator.Validate(spec));
            Assert.NotNull(XDocument.Parse(LadXmlGenerator.GenerateXml(spec, 17)).Root);
        }

        [Fact]
        public void HeatingZone_Example_Generates_WellFormed_Hmi_Xml()
        {
            ProjectManifest manifest = Load(Path.Combine("examples", "demo-heating-zone", "manifest.json"), out _);
            HmiOptions hmi = Assert.Single(manifest.Hmis);

            HmiScreenSpec template = Assert.Single(hmi.Templates);
            HmiScreenSpec popup = Assert.Single(hmi.Popups);
            Assert.Contains("Hmi.Screen.ScreenTemplate", XDocument.Parse(HmiXmlGenerator.GenerateTemplateXml(template)).ToString());
            Assert.Contains("Hmi.Screen.ScreenPopup", XDocument.Parse(HmiXmlGenerator.GeneratePopupXml(popup)).ToString());

            Assert.Equal(2, hmi.Screens.Count);
            foreach (HmiScreenSpec screen in hmi.Screens)
                Assert.Contains(template.Name, XDocument.Parse(HmiXmlGenerator.GenerateScreenXml(screen)).ToString());
        }

        [Fact]
        public void Version_Constants_Match_Directory_Build_Props()
        {
            string expected = XDocument.Load(Path.Combine(RepoRoot, "Directory.Build.props"))
                .Descendants("Version").Single().Value.Trim();

            Assert.Equal(McpServer.ServerVersion, expected);
            Assert.Equal(expected, new ExportIndexReport().ToolVersion);
            Assert.Equal(expected, CapabilitiesProvider.GetCapabilities()["version"]);
        }

        private static ProjectManifest Load(string relativePath, out string manifestDir) =>
            ManifestLoader.LoadFromFile(Path.Combine(RepoRoot, relativePath), out manifestDir);

        private static string Relative(string absolutePath) => Path.GetRelativePath(RepoRoot, absolutePath);

        private static string FindRepoRoot()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            {
                if (File.Exists(Path.Combine(dir.FullName, "TiaGen.sln")))
                    return dir.FullName;
            }
            throw new DirectoryNotFoundException("TiaGen.sln not found above " + AppContext.BaseDirectory);
        }
    }
}
