using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TiaGen.Core.Localization;
using TiaGen.Core.Reporting;
using TiaGen.Core.Resources;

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
                throw new ToolException("TIA_ATTACH_NO_INSTANCE", CoreText.Runtime_AttachNoInstance);

            for (int i = 0; i < openProjects.Count; i++)
            {
                if (IsSameFile(openProjects[i], requestedFile))
                    return i;
            }

            if (openProjects.Count == 1) return 0;

            string list = string.Join(", ", openProjects.Select(p => string.IsNullOrWhiteSpace(p) ? CoreText.Runtime_NoProjectOpen : $"'{p}'"));
            throw new ToolException("TIA_ATTACH_AMBIGUOUS",
                TextFormat.Format(CoreText.Runtime_AttachAmbiguous, openProjects.Count, requestedFile, list), requestedFile);
        }

        public static bool IsSameFile(string left, string right)
        {
            if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right)) return false;
            return string.Equals(Path.GetFullPath(left), Path.GetFullPath(right), StringComparison.OrdinalIgnoreCase);
        }
    }
}
