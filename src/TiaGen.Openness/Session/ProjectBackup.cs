using System;
using System.IO;
using Siemens.Engineering;
using TiaGen.Core.Localization;
using TiaGen.Core.Reporting;
using TiaGen.Core.Resources;

namespace TiaGen.Openness.Session
{
    /// <summary>
    /// Archives (.zapXX) of a project. IMPORTANT: Project.Archive must run outside ExclusiveAccess / Transaction
    /// and needs a saved project.
    /// </summary>
    internal static class ProjectBackup
    {
        /// <summary>Creates the backup taken before a command changes an existing project and records it in the result.</summary>
        /// <param name="explicitPath">Target file, or null for a time-stamped file next to the project folder.</param>
        public static string Create(Project project, string explicitPath, ToolResult result)
        {
            string target = ResolveTarget(project, explicitPath);
            if (File.Exists(target))
            {
                throw new ToolException("BACKUP_EXISTS",
                    TextFormat.Format(OpennessText.Session_BackupExists, target), target);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target));
            project.Archive(new DirectoryInfo(Path.GetDirectoryName(target)), Path.GetFileName(target),
                ProjectArchivationMode.DiscardRestorableDataAndCompressed);

            result.Data["backupPath"] = target;
            result.Artifacts.Add(target);
            return target;
        }

        /// <summary>Writes an archive that may replace an older one; the older one is removed only when the new one is complete.</summary>
        public static void ArchiveReplacing(Project project, DirectoryInfo directory, string fileName, ProjectArchivationMode mode)
        {
            string target = Path.Combine(directory.FullName, fileName);
            if (!File.Exists(target))
            {
                project.Archive(directory, fileName, mode);
                return;
            }

            string temporaryName = $"{Path.GetFileNameWithoutExtension(fileName)}.{Guid.NewGuid():N}{Path.GetExtension(fileName)}";
            project.Archive(directory, temporaryName, mode);
            File.Delete(target);
            File.Move(Path.Combine(directory.FullName, temporaryName), target);
        }

        private static string ResolveTarget(Project project, string explicitPath)
        {
            // [ERROR HANDLING AND EDGE CASES] .ap17 -> .zap17; read after opening, because opening may upgrade the project.
            string extension = Path.GetExtension(project.Path.FullName).ToLowerInvariant().Replace(".ap", ".zap");

            if (!string.IsNullOrWhiteSpace(explicitPath))
            {
                string target = Path.GetFullPath(explicitPath);
                return target.EndsWith(extension, StringComparison.OrdinalIgnoreCase) ? target : target + extension;
            }

            string directory = project.Path.Directory?.Parent?.FullName ?? project.Path.DirectoryName;
            return Path.Combine(directory, $"{project.Name}.backup-{DateTime.Now:yyyyMMdd-HHmmss}{extension}");
        }
    }
}
