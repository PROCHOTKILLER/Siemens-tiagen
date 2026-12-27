using System.Collections.Generic;
using System.IO;
using System.Linq;
using Siemens.Engineering;
using Siemens.Engineering.Library;
using Siemens.Engineering.Library.MasterCopies;
using Siemens.Engineering.Library.Types;
using TiaGen.Core.Reporting;
using TiaGen.Core.Resources;
using TiaGen.Openness.Session;

namespace TiaGen.Openness.Inspection
{
    public sealed class LibraryInspector
    {
        public ToolResult InspectLibrary(string libraryPath, bool attachRunning)
        {
            string file = Path.GetFullPath(libraryPath);
            return ProjectOperation.RunInSession("inspect-library", file, OpennessText.Session_LibraryFileNotFound, attachRunning, (session, result) =>
            {
                UserGlobalLibrary library = session.Portal.GlobalLibraries.Open(new FileInfo(file), OpenMode.ReadOnly);
                try
                {
                    var masterCopies = new List<string>();
                    CollectMasterCopies(library.MasterCopyFolder, string.Empty, masterCopies);

                    var types = new List<Dictionary<string, object>>();
                    CollectTypes(library.TypeFolder, string.Empty, types);

                    result.Data["libraryName"] = library.Name;
                    result.Data["path"] = file;
                    result.Data["masterCopies"] = masterCopies;
                    result.Data["types"] = types;
                }
                finally
                {
                    library.Close();
                }
            });
        }

        private static void CollectMasterCopies(MasterCopyFolder folder, string prefix, List<string> target)
        {
            foreach (MasterCopy copy in folder.MasterCopies)
            {
                target.Add(string.IsNullOrEmpty(prefix) ? copy.Name : $"{prefix}/{copy.Name}");
            }
            foreach (MasterCopyUserFolder sub in folder.Folders)
            {
                string nextPrefix = string.IsNullOrEmpty(prefix) ? sub.Name : $"{prefix}/{sub.Name}";
                CollectMasterCopies(sub, nextPrefix, target);
            }
        }

        private static void CollectTypes(LibraryTypeFolder folder, string prefix, List<Dictionary<string, object>> target)
        {
            foreach (LibraryType type in folder.Types)
            {
                string fullPath = string.IsNullOrEmpty(prefix) ? type.Name : $"{prefix}/{type.Name}";
                var versions = type.Versions
                    .Cast<LibraryTypeVersion>()
                    .OrderBy(v => v.VersionNumber)
                    .Select(v => v.VersionNumber.ToString())
                    .ToList();

                target.Add(new Dictionary<string, object>
                {
                    ["path"] = fullPath,
                    ["typeKind"] = type.GetType().Name,
                    ["versions"] = versions
                });
            }
            foreach (LibraryTypeUserFolder sub in folder.Folders)
            {
                string nextPrefix = string.IsNullOrEmpty(prefix) ? sub.Name : $"{prefix}/{sub.Name}";
                CollectTypes(sub, nextPrefix, target);
            }
        }
    }
}
