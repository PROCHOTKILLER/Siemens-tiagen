using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using TiaGen.Core.Localization;
using TiaGen.Core.Reporting;
using TiaGen.Core.Resources;

namespace TiaGen.Core.IO
{
    /// <summary>
    /// The folder that 'CreateOrOverwrite' is about to replace. It is moved aside instead of deleted,
    /// so a failed build never destroys the previous project.
    /// </summary>
    public sealed class ExistingProjectFolder
    {
        private static readonly Regex ProjectFileRegex = new Regex(@"\.ap\d\d$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private ExistingProjectFolder(string originalPath, string movedTo)
        {
            OriginalPath = originalPath;
            MovedTo = movedTo;
        }

        public string OriginalPath { get; }

        /// <summary>Where the previous project is kept until the new one is ready.</summary>
        public string MovedTo { get; }

        /// <returns>Null when there is nothing to keep (the folder is missing or empty).</returns>
        public static ExistingProjectFolder MoveAside(string projectFolder, DateTime now)
        {
            string folder = Path.GetFullPath(projectFolder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (!Directory.Exists(folder)) return null;

            if (!Directory.EnumerateFileSystemEntries(folder).Any())
            {
                Directory.Delete(folder);
                return null;
            }

            if (!LooksLikeTiaProject(folder))
            {
                throw new ToolException("PROJECT_FOLDER_NOT_TIA",
                    TextFormat.Format(CoreText.IO_FolderNotTiaProject, folder), folder);
            }

            string movedTo = $"{folder}.previous-{now:yyyyMMdd-HHmmss}";
            try
            {
                Directory.Move(folder, movedTo);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                throw new ToolException("PROJECT_FOLDER_IN_USE",
                    TextFormat.Format(CoreText.IO_ProjectMoveFailed, folder, ex.Message), folder, ex);
            }
            return new ExistingProjectFolder(folder, movedTo);
        }

        /// <summary>Removes the previous project after the new one has been built and saved.</summary>
        public void Discard()
        {
            if (!LooksLikeTiaProject(MovedTo)) return;
            Directory.Delete(MovedTo, recursive: true);
        }

        public static bool LooksLikeTiaProject(string folder)
        {
            if (!Directory.Exists(folder)) return false;
            return Directory.EnumerateFiles(folder).Any(f => ProjectFileRegex.IsMatch(f)) ||
                   File.Exists(Path.Combine(folder, "System", "PEData.plf"));
        }
    }
}
