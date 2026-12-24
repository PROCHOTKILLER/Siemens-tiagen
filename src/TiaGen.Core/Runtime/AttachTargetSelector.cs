using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TiaGen.Core.Reporting;

namespace TiaGen.Core.Runtime
{
    /// <summary>Chooses the running TIA Portal instance that '--attach' refers to.</summary>
    public static class AttachTargetSelector
    {
        /// <param name="openProjects">Project path per running instance; null when no project is open.</param>
        /// <param name="requestedFile">Project or library the command works on.</param>
        /// <returns>Index of the instance to attach to.</returns>
        public static int Select(IReadOnlyList<string> openProjects, string requestedFile)
        {
            if (openProjects == null || openProjects.Count == 0)
                throw new ToolException("TIA_ATTACH_NO_INSTANCE", "No running TIA Portal instance found to attach to.");

            for (int i = 0; i < openProjects.Count; i++)
            {
                if (IsSameFile(openProjects[i], requestedFile))
                    return i;
            }

            if (openProjects.Count == 1) return 0;

            string list = string.Join(", ", openProjects.Select(p => string.IsNullOrWhiteSpace(p) ? "(no project open)" : $"'{p}'"));
            throw new ToolException("TIA_ATTACH_AMBIGUOUS",
                $"{openProjects.Count} TIA Portal instances are running and none has '{requestedFile}' open: {list}. " +
                "Open the project in one of them, close the others, or run without --attach.", requestedFile);
        }

        public static bool IsSameFile(string left, string right)
        {
            if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right)) return false;
            return string.Equals(Path.GetFullPath(left), Path.GetFullPath(right), StringComparison.OrdinalIgnoreCase);
        }
    }
}
