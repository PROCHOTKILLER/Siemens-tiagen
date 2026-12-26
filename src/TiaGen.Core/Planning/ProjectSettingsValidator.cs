using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TiaGen.Core.Manifest;
using static TiaGen.Core.Planning.PlanningHelpers;

namespace TiaGen.Core.Planning
{
    /// <summary>TIA version, project name, target directory, template and languages.</summary>
    internal static class ProjectSettingsValidator
    {
        public static void Validate(
            PlanOutcome outcome,
            ProjectManifest manifest,
            string manifestDirectory,
            out string targetDirAbs,
            out string templateAbs,
            out List<string> graphicsFiles)
        {
            // 1. TIA version check (TIA Portal V17-V20 via Siemens LTS Openness API)
            if (manifest.Tia.MajorVersion < 17 || manifest.Tia.MajorVersion > 20)
            {
                string hint = manifest.Tia.MajorVersion >= 21
                    ? "TIA Portal V21 uses a separate modular Openness SDK (PublicAPI\\V21\\net48) and is not supported by TiaGen (supported: V17-V20)."
                    : $"TIA Portal major version V{manifest.Tia.MajorVersion} is not supported (supported: V17-V20).";
                AddError(outcome, "PLAN_TIA_VERSION", hint, "$.tia.majorVersion");
            }

            // 2. Project validation
            if (string.IsNullOrWhiteSpace(manifest.Project?.Name) || !ValidTiaNameRegex.IsMatch(manifest.Project.Name))
            {
                AddError(outcome, "PLAN_PROJECT_NAME",
                    $"Invalid TIA project name: '{manifest.Project?.Name}'.",
                    "$.project.name");
            }

            targetDirAbs = null;
            if (string.IsNullOrWhiteSpace(manifest.Project?.TargetDirectory))
            {
                AddError(outcome, "PLAN_TARGET_DIR", "TargetDirectory is required.", "$.project.targetDirectory");
            }
            else
            {
                targetDirAbs = ResolveAbsolute(manifest.Project.TargetDirectory, manifestDirectory);
            }

            templateAbs = null;
            if (!string.IsNullOrWhiteSpace(manifest.Project?.TemplateArchive))
            {
                templateAbs = ResolveAbsolute(manifest.Project.TemplateArchive, manifestDirectory);
                if (!File.Exists(templateAbs))
                {
                    AddError(outcome, "PLAN_TEMPLATE_MISSING",
                        $"Template archive not found: {templateAbs}",
                        "$.project.templateArchive");
                }
            }

            graphicsFiles = ResolveGraphics(outcome, manifest.Project?.GraphicsDirectory, manifestDirectory);

            // 3. Languages validation
            if (manifest.Project?.Languages?.Active == null || manifest.Project.Languages.Active.Count == 0)
            {
                AddError(outcome, "PLAN_LANG_EMPTY", "At least one active project language is required.", "$.project.languages.active");
            }
        }

        /// <summary>The *.xml files directly in the graphics folder, sorted by path.</summary>
        private static List<string> ResolveGraphics(PlanOutcome outcome, string directory, string manifestDirectory)
        {
            var files = new List<string>();
            if (string.IsNullOrWhiteSpace(directory)) return files;

            var absolute = ResolveAbsolute(directory, manifestDirectory);
            if (!Directory.Exists(absolute))
            {
                AddError(outcome, "PLAN_GRAPHICS_MISSING",
                    $"Graphics directory not found: {directory}", "$.project.graphicsDirectory");
                return files;
            }

            // The extension is checked again: on Windows the pattern "*.xml" also matches longer extensions.
            files.AddRange(Directory.GetFiles(absolute, "*.xml")
                .Where(f => string.Equals(Path.GetExtension(f), ".xml", StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase));
            if (files.Count == 0)
            {
                AddError(outcome, "PLAN_GRAPHICS_EMPTY",
                    $"Graphics directory contains no *.xml files: {directory}", "$.project.graphicsDirectory");
            }
            return files;
        }
    }
}
