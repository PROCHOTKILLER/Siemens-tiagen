using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Siemens.Engineering;
using Siemens.Engineering.Library;
using Siemens.Engineering.Library.MasterCopies;
using Siemens.Engineering.Library.Types;
using TiaGen.Core.Reporting;
using TiaGen.Openness.Session;

namespace TiaGen.Openness.Inspection
{
    public sealed class LibraryInspector
    {
        public ToolResult InspectLibrary(string libraryPath, bool attachRunning)
        {
            var result = new ToolResult { Command = "inspect-library", Ok = false };
            string absPath = Path.GetFullPath(libraryPath);
            if (!File.Exists(absPath))
            {
                result.Diagnostics.Add(new DiagnosticIssue
                {
                    Code = "FILE_NOT_FOUND",
                    Severity = DiagnosticSeverity.Error,
                    Message = $"TIA global library file not found: '{absPath}'. (If the path contains spaces, wrap it in quotes.)",
                    Path = absPath
                });
                result.ExitCode = 1;
                return result;
            }

            using (var session = attachRunning ? TiaSession.AttachFirstRunning() : TiaSession.StartNew(false))
            {
                UserGlobalLibrary library = null;
                try
                {
                    library = session.Portal.GlobalLibraries.Open(new FileInfo(absPath), OpenMode.ReadOnly);

                    var masterCopies = new List<string>();
                    CollectMasterCopies(library.MasterCopyFolder, string.Empty, masterCopies);

                    var types = new List<Dictionary<string, object>>();
                    CollectTypes(library.TypeFolder, string.Empty, types);

                    result.Data["libraryName"] = library.Name;
                    result.Data["path"] = absPath;
                    result.Data["masterCopies"] = masterCopies;
                    result.Data["types"] = types;
                    result.Ok = true;
                    result.ExitCode = 0;
                }
                catch (Exception ex)
                {
                    result.Diagnostics.Add(OpennessExceptionMapper.Map(ex, absPath));
                    result.Ok = false;
                    result.ExitCode = 1;
                }
                finally
                {
                    if (library != null) { try { library.Close(); } catch { } }
                }
            }

            return result;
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
