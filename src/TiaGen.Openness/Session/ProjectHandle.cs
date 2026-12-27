using System;
using System.IO;
using Siemens.Engineering;
using TiaGen.Core.Localization;
using TiaGen.Core.Reporting;
using TiaGen.Core.Resources;
using TiaGen.Core.Runtime;

namespace TiaGen.Openness.Session
{
    /// <summary>A project together with the knowledge of who opened it: only a project opened here is closed here.</summary>
    public sealed class ProjectHandle
    {
        private ProjectHandle(Project project, bool openedHere)
        {
            Project = project;
            OpenedHere = openedHere;
        }

        public Project Project { get; }

        /// <summary>False when the user already had the project open in the attached instance.</summary>
        public bool OpenedHere { get; }

        /// <summary>Takes over a project that the command has just created or retrieved.</summary>
        public static ProjectHandle Created(Project project) => new ProjectHandle(project, openedHere: true);

        public static ProjectHandle Open(TiaSession session, string absoluteProjectPath)
        {
            if (session.IsAttached)
            {
                foreach (Project open in session.Portal.Projects)
                {
                    if (AttachTargetSelector.IsSameFile(open.Path?.FullName, absoluteProjectPath))
                        return new ProjectHandle(open, openedHere: false);
                }
            }
            return new ProjectHandle(session.Portal.Projects.OpenWithUpgrade(new FileInfo(absoluteProjectPath)), openedHere: true);
        }

        /// <summary>
        /// Refuses to change a project with unsaved edits: saving would store the user's unfinished work,
        /// and TIA Portal cannot archive an unsaved project, so there would be no backup.
        /// </summary>
        public void EnsureNoUnsavedChanges()
        {
            if (OpenedHere || !Project.IsModified) return;

            throw new ToolException("TIA_PROJECT_MODIFIED",
                TextFormat.Format(OpennessText.Session_UnsavedChanges, Project.Name),
                Project.Path?.FullName);
        }

        public void CloseIfOpenedHere(ToolResult result)
        {
            if (!OpenedHere) return;
            try
            {
                Project.Close();
            }
            catch (Exception ex)
            {
                result.Diagnostics.Add(new DiagnosticIssue
                {
                    Code = "TIA_PROJECT_CLOSE_FAILED",
                    Severity = DiagnosticSeverity.Warning,
                    Message = TextFormat.Format(OpennessText.Session_ProjectCloseFailed, ex.Message)
                });
            }
        }
    }
}
