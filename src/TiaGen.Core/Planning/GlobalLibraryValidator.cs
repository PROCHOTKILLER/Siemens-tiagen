using System;
using System.Collections.Generic;
using System.IO;
using TiaGen.Core.Manifest;
using static TiaGen.Core.Planning.PlanningHelpers;

namespace TiaGen.Core.Planning
{
    /// <summary>Global library references and the set of usable library aliases.</summary>
    internal static class GlobalLibraryValidator
    {
        private static readonly HashSet<string> AllowedLibraryExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".al15", ".al15_1", ".al16", ".al17", ".al18", ".al19", ".al20"
        };

        public static List<ResolvedLibraryReference> Validate(
            PlanOutcome outcome,
            IEnumerable<LibraryReference> libraries,
            string manifestDirectory,
            out HashSet<string> libraryAliases)
        {
            var resolvedLibraries = new List<ResolvedLibraryReference>();
            libraryAliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                ProjectPlanner.ProjectLibraryAlias
            };

            foreach (var lib in libraries ?? new List<LibraryReference>())
            {
                if (string.IsNullOrWhiteSpace(lib.Alias))
                {
                    AddError(outcome, "PLAN_LIB_ALIAS", "Library alias is required.", "$.libraries");
                    continue;
                }

                if (string.Equals(lib.Alias, ProjectPlanner.ProjectLibraryAlias, StringComparison.OrdinalIgnoreCase))
                {
                    AddError(outcome, "PLAN_LIB_ALIAS_RESERVED",
                        $"Library alias '{ProjectPlanner.ProjectLibraryAlias}' is reserved for the active project's built-in ProjectLibrary.",
                        "$.libraries");
                    continue;
                }

                if (!libraryAliases.Add(lib.Alias))
                {
                    AddError(outcome, "PLAN_LIB_ALIAS_DUP", $"Duplicate library alias: '{lib.Alias}'.", "$.libraries");
                    continue;
                }

                string openMode = string.IsNullOrWhiteSpace(lib.OpenMode) ? "ReadOnly" : lib.OpenMode;
                if (!string.Equals(openMode, "ReadOnly", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(openMode, "ReadWrite", StringComparison.OrdinalIgnoreCase))
                {
                    AddError(outcome, "PLAN_LIB_OPENMODE",
                        $"Unsupported library openMode '{openMode}' for '{lib.Alias}'. Allowed: ReadOnly, ReadWrite.",
                        $"$.libraries[{lib.Alias}].openMode");
                }

                if (string.IsNullOrWhiteSpace(lib.Path))
                {
                    AddError(outcome, "PLAN_LIB_PATH", $"Library '{lib.Alias}' is missing path.", $"$.libraries[{lib.Alias}].path");
                    continue;
                }

                string absLibPath = ResolveAbsolute(lib.Path, manifestDirectory);
                string libExt = Path.GetExtension(absLibPath);
                if (!AllowedLibraryExts.Contains(libExt))
                {
                    AddError(outcome, "PLAN_LIB_EXT",
                        $"Unsupported global library extension '{libExt}' for '{lib.Alias}'. Use an unpacked TIA library file (e.g. .al17); extract .zal17 archives first.",
                        $"$.libraries[{lib.Alias}].path");
                    continue;
                }

                if (!File.Exists(absLibPath))
                {
                    AddError(outcome, "PLAN_LIB_MISSING",
                        $"Global library file not found: {absLibPath}",
                        $"$.libraries[{lib.Alias}].path");
                    continue;
                }

                resolvedLibraries.Add(new ResolvedLibraryReference
                {
                    Alias = lib.Alias,
                    AbsolutePath = absLibPath,
                    OpenMode = openMode
                });
            }

            return resolvedLibraries;
        }
    }
}
