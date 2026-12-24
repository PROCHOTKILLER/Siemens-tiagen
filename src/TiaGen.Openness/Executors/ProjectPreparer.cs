using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Siemens.Engineering;
using TiaGen.Core.IO;
using TiaGen.Core.Planning;
using TiaGen.Core.Reporting;
using TiaGen.Openness.Session;

namespace TiaGen.Openness.Executors
{
    /// <summary>Provides the project a build works on (created, retrieved from a template or opened) and sets its options.</summary>
    internal static class ProjectPreparer
    {
        /// <param name="replaced">The previous project that was moved aside, or null.</param>
        public static ProjectHandle OpenOrCreate(TiaSession session, ExecutionPlan plan, out ExistingProjectFolder replaced)
        {
            replaced = null;
            string mode = plan.Manifest.Project.Mode ?? "CreateOrOverwrite";

            if (IsOpenExisting(plan))
                return ProjectHandle.Open(session, plan.ExpectedProjectFileAbsolute);

            // Do not pass on the object that CreateDirectory returns: on .NET Framework its ToString() is only
            // the folder name, and TIA Portal rejects that as a relative path.
            Directory.CreateDirectory(plan.TargetDirectoryAbsolute);
            var targetDir = new DirectoryInfo(plan.TargetDirectoryAbsolute);
            if (string.Equals(mode, "RetrieveTemplate", StringComparison.OrdinalIgnoreCase))
            {
                return ProjectHandle.Created(
                    session.Portal.Projects.RetrieveWithUpgrade(new FileInfo(plan.TemplateArchiveAbsolute), targetDir));
            }

            string projectFolder = Path.Combine(targetDir.FullName, plan.ProjectName);
            if (string.Equals(mode, "CreateOrOverwrite", StringComparison.OrdinalIgnoreCase))
                replaced = ExistingProjectFolder.MoveAside(projectFolder, DateTime.Now);
            else if (Directory.Exists(projectFolder))
                throw new IOException($"Project directory already exists: {projectFolder}");

            return ProjectHandle.Created(session.Portal.Projects.Create(targetDir, plan.ProjectName));
        }

        public static bool IsOpenExisting(ExecutionPlan plan) =>
            string.Equals(plan.Manifest.Project.Mode, "OpenExisting", StringComparison.OrdinalIgnoreCase);

        public static void ApplyOptions(Project project, ExecutionPlan plan, List<DiagnosticIssue> warnings)
        {
            var languages = plan.Manifest.Project.Languages;
            if (languages != null)
            {
                LanguageSettings settings = project.LanguageSettings;
                foreach (string code in languages.Active ?? new List<string>())
                {
                    Language language = FindLanguage(settings, code, "active", warnings);
                    if (language != null && !settings.ActiveLanguages.Contains(language))
                        settings.ActiveLanguages.Add(language);
                }

                Language editing = FindLanguage(settings, languages.Editing, "editing", warnings);
                if (editing != null) settings.EditingLanguage = editing;

                Language reference = FindLanguage(settings, languages.Reference, "reference", warnings);
                if (reference != null) settings.ReferenceLanguage = reference;
            }

            project.IsSimulationDuringBlockCompilationEnabled = plan.Manifest.Project.SimulationSupport;
        }

        private static Language FindLanguage(LanguageSettings settings, string code, string purpose, List<DiagnosticIssue> warnings)
        {
            if (string.IsNullOrWhiteSpace(code)) return null;

            Language language = settings.Languages.Find(CultureInfo.GetCultureInfo(code));
            if (language == null)
            {
                warnings.Add(new DiagnosticIssue
                {
                    Code = "PROJECT_LANGUAGE_UNAVAILABLE",
                    Severity = DiagnosticSeverity.Warning,
                    Message = $"TIA Portal does not offer language '{code}'; it was not set as {purpose} language."
                });
            }
            return language;
        }
    }
}
