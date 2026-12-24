using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Siemens.Engineering;
using Siemens.Engineering.Library;
using Siemens.Engineering.Library.MasterCopies;
using Siemens.Engineering.Library.Types;
using TiaGen.Core.Planning;
using TiaGen.Core.Reporting;

namespace TiaGen.Openness.Libraries
{
    /// <summary>
    /// Manages GlobalLibrary lifecycle (Open/Close strictly outside ExclusiveAccess.Transaction)
    /// and resolves MasterCopies and versioned LibraryTypeVersions by slash-separated paths.
    /// </summary>
    public sealed class GlobalLibraryRegistry : IDisposable
    {
        private readonly Dictionary<string, ILibrary> _libraries = new Dictionary<string, ILibrary>(StringComparer.OrdinalIgnoreCase);
        private readonly List<UserGlobalLibrary> _openedGlobalLibraries = new List<UserGlobalLibrary>();
        private readonly List<DiagnosticIssue> _warnings;
        private bool _disposed;

        /// <param name="warnings">Receives problems with closing a library.</param>
        public GlobalLibraryRegistry(Project project, List<DiagnosticIssue> warnings)
        {
            _warnings = warnings ?? throw new ArgumentNullException(nameof(warnings));
            if (project == null) throw new ArgumentNullException(nameof(project));
            _libraries[ProjectPlanner.ProjectLibraryAlias] = project.ProjectLibrary;
        }

        /// <summary>
        /// Opens all GlobalLibraries declared in the ExecutionPlan.
        /// MUST be called OUTSIDE ExclusiveAccess.Transaction.
        /// </summary>
        public void OpenGlobalLibraries(TiaPortal portal, IEnumerable<ResolvedLibraryReference> references)
        {
            if (portal == null) throw new ArgumentNullException(nameof(portal));
            if (references == null) return;

            foreach (var libRef in references)
            {
                var openMode = string.Equals(libRef.OpenMode, "ReadWrite", StringComparison.OrdinalIgnoreCase)
                    ? OpenMode.ReadWrite
                    : OpenMode.ReadOnly;

                var fileInfo = new FileInfo(Path.GetFullPath(libRef.AbsolutePath));
                UserGlobalLibrary opened = portal.GlobalLibraries.Open(fileInfo, openMode);
                _openedGlobalLibraries.Add(opened);
                _libraries[libRef.Alias] = opened;
            }
        }

        public ILibrary GetLibrary(string alias)
        {
            if (string.IsNullOrWhiteSpace(alias) || !_libraries.TryGetValue(alias, out ILibrary lib))
                throw new InvalidOperationException($"Library alias '{alias}' is not registered or opened.");
            return lib;
        }

        public MasterCopy ResolveMasterCopy(string alias, string slashPath)
        {
            ILibrary library = GetLibrary(alias);
            string[] segments = SplitPath(slashPath);
            if (segments.Length == 0)
                throw new InvalidOperationException($"Empty MasterCopy path for library '{alias}'.");

            MasterCopyFolder current = library.MasterCopyFolder;
            for (int i = 0; i < segments.Length - 1; i++)
            {
                current = current.Folders.Find(segments[i]);
                if (current == null)
                {
                    throw new InvalidOperationException(
                        $"MasterCopy folder '{segments[i]}' not found in path '{slashPath}' of library '{alias}'.");
                }
            }

            string leaf = segments[segments.Length - 1];
            MasterCopy copy = current.MasterCopies.Find(leaf);
            if (copy == null)
            {
                throw new InvalidOperationException(
                    $"MasterCopy '{leaf}' not found at '{slashPath}' in library '{alias}'.");
            }

            return copy;
        }

        public LibraryTypeVersion ResolveTypeVersion(string alias, string slashPath, string requestedVersion)
        {
            ILibrary library = GetLibrary(alias);
            string[] segments = SplitPath(slashPath);
            if (segments.Length == 0)
                throw new InvalidOperationException($"Empty LibraryType path for library '{alias}'.");

            LibraryTypeFolder current = library.TypeFolder;
            for (int i = 0; i < segments.Length - 1; i++)
            {
                current = current.Folders.Find(segments[i]);
                if (current == null)
                {
                    throw new InvalidOperationException(
                        $"Library Type folder '{segments[i]}' not found in path '{slashPath}' of library '{alias}'.");
                }
            }

            string leaf = segments[segments.Length - 1];
            LibraryType libType = current.Types.Find(leaf);
            if (libType == null)
            {
                throw new InvalidOperationException(
                    $"Library Type '{leaf}' not found at '{slashPath}' in library '{alias}'.");
            }

            var versions = libType.Versions.Cast<LibraryTypeVersion>().ToList();
            if (versions.Count == 0)
            {
                throw new InvalidOperationException(
                    $"Library Type '{slashPath}' in library '{alias}' has no published versions.");
            }

            if (string.IsNullOrWhiteSpace(requestedVersion) ||
                string.Equals(requestedVersion, "latest", StringComparison.OrdinalIgnoreCase))
            {
                return versions.OrderByDescending(v => v.VersionNumber).First();
            }

            Version targetVer = Version.Parse(requestedVersion);
            LibraryTypeVersion exact = versions.FirstOrDefault(v => VersionsMatch(v.VersionNumber, targetVer));
            if (exact == null)
            {
                string available = string.Join(", ", versions.OrderBy(v => v.VersionNumber).Select(v => v.VersionNumber.ToString()));
                throw new InvalidOperationException(
                    $"Version '{requestedVersion}' of Library Type '{slashPath}' not found in '{alias}'. Available: [{available}].");
            }

            return exact;
        }

        /// <summary>
        /// Invokes the strongly-typed CreateFrom(TVersion) overload on a TIA Openness composition
        /// (e.g. PlcBlockComposition or PlcTypeComposition) matching the runtime LibraryTypeVersion subtype.
        /// </summary>
        public static object InvokeCreateFromTypeVersion(object targetComposition, LibraryTypeVersion version)
        {
            if (targetComposition == null) throw new ArgumentNullException(nameof(targetComposition));
            if (version == null) throw new ArgumentNullException(nameof(version));

            Type versionType = version.GetType();
            MethodInfo method = targetComposition.GetType()
                .GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .FirstOrDefault(m =>
                    m.Name == "CreateFrom" &&
                    m.GetParameters().Length == 1 &&
                    m.GetParameters()[0].ParameterType.IsAssignableFrom(versionType));

            if (method == null)
            {
                throw new InvalidOperationException(
                    $"Target composition '{targetComposition.GetType().Name}' does not support CreateFrom({versionType.Name}). " +
                    "Verify that targetKind matches the library type (e.g. 'Block' for FB/FC types, 'Udt' for PLC data types).");
            }

            try
            {
                return method.Invoke(targetComposition, new object[] { version });
            }
            catch (TargetInvocationException tie) when (tie.InnerException != null)
            {
                throw tie.InnerException;
            }
        }

        public static string GetLeafName(string slashPath)
        {
            string[] segments = SplitPath(slashPath);
            return segments.Length == 0 ? string.Empty : segments[segments.Length - 1];
        }

        private static string[] SplitPath(string slashPath)
        {
            if (string.IsNullOrWhiteSpace(slashPath)) return Array.Empty<string>();
            return slashPath.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries);
        }

        private static bool VersionsMatch(Version actual, Version requested)
        {
            if (actual == null || requested == null) return false;
            if (actual.Major != requested.Major || actual.Minor != requested.Minor) return false;
            if (requested.Build >= 0 && actual.Build != requested.Build) return false;
            if (requested.Revision >= 0 && actual.Revision != requested.Revision) return false;
            return true;
        }

        /// <summary>
        /// Closes all opened GlobalLibraries. MUST be called OUTSIDE ExclusiveAccess.Transaction.
        /// </summary>
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            for (int i = _openedGlobalLibraries.Count - 1; i >= 0; i--)
            {
                try
                {
                    _openedGlobalLibraries[i].Close();
                }
                catch (Exception ex)
                {
                    _warnings.Add(new DiagnosticIssue
                    {
                        Code = "LIBRARY_CLOSE_FAILED",
                        Severity = DiagnosticSeverity.Warning,
                        Message = "A global library could not be closed: " + ex.Message
                    });
                }
            }
            _openedGlobalLibraries.Clear();
            _libraries.Clear();
        }
    }
}
