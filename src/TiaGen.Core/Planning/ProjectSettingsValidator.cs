using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TiaGen.Core.Localization;
using TiaGen.Core.Manifest;
using TiaGen.Core.Resources;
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
                    ? CoreText.Plan_TiaV21NotSupported
                    : TextFormat.Format(CoreText.Plan_TiaVersionNotSupported, manifest.Tia.MajorVersion);
                AddError(outcome, "PLAN_TIA_VERSION", hint, "$.tia.majorVersion");
            }

            // 2. Project validation
            if (string.IsNullOrWhiteSpace(manifest.Project?.Name) || !ValidTiaNameRegex.IsMatch(manifest.Project.Name))
            {
                AddError(outcome, "PLAN_PROJECT_NAME",
                    TextFormat.Format(CoreText.Plan_InvalidProjectName, manifest.Project?.Name),
                    "$.project.name");
            }

            targetDirAbs = null;
            if (string.IsNullOrWhiteSpace(manifest.Project?.TargetDirectory))
            {
                AddError(outcome, "PLAN_TARGET_DIR", CoreText.Plan_TargetDirectoryRequired, "$.project.targetDirectory");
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
                        TextFormat.Format(CoreText.Plan_TemplateNotFound, templateAbs),
                        "$.project.templateArchive");
                }
            }

            graphicsFiles = ResolveGraphics(outcome, manifest.Project?.GraphicsDirectory, manifestDirectory);

            // 3. Languages validation
            if (manifest.Project?.Languages?.Active == null || manifest.Project.Languages.Active.Count == 0)
            {
                AddError(outcome, "PLAN_LANG_EMPTY", CoreText.Plan_LanguageRequired, "$.project.languages.active");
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
                    TextFormat.Format(CoreText.Plan_GraphicsDirectoryNotFound, directory), "$.project.graphicsDirectory");
                return files;
            }

            // [ERROR HANDLING AND EDGE CASES] The extension is checked again: on Windows the pattern "*.xml" also matches longer extensions.
            files.AddRange(Directory.GetFiles(absolute, "*.xml")
                .Where(f => string.Equals(Path.GetExtension(f), ".xml", StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase));
            if (files.Count == 0)
            {
                AddError(outcome, "PLAN_GRAPHICS_EMPTY",
                    TextFormat.Format(CoreText.Plan_GraphicsDirectoryEmpty, directory), "$.project.graphicsDirectory");
            }
            return files;
        }
    }
}
