using System;
using System.Collections.Generic;
using System.IO;
using TiaGen.Core.Localization;
using TiaGen.Core.Manifest;
using TiaGen.Core.Resources;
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
                    AddError(outcome, "PLAN_LIB_ALIAS", CoreText.Lib_AliasRequired, "$.libraries");
                    continue;
                }

                if (string.Equals(lib.Alias, ProjectPlanner.ProjectLibraryAlias, StringComparison.OrdinalIgnoreCase))
                {
                    AddError(outcome, "PLAN_LIB_ALIAS_RESERVED",
                        TextFormat.Format(CoreText.Lib_AliasReserved, ProjectPlanner.ProjectLibraryAlias),
                        "$.libraries");
                    continue;
                }

                if (!libraryAliases.Add(lib.Alias))
                {
                    AddError(outcome, "PLAN_LIB_ALIAS_DUP", TextFormat.Format(CoreText.Lib_DuplicateAlias, lib.Alias), "$.libraries");
                    continue;
                }

                string openMode = string.IsNullOrWhiteSpace(lib.OpenMode) ? "ReadOnly" : lib.OpenMode;
                if (!string.Equals(openMode, "ReadOnly", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(openMode, "ReadWrite", StringComparison.OrdinalIgnoreCase))
                {
                    AddError(outcome, "PLAN_LIB_OPENMODE",
                        TextFormat.Format(CoreText.Lib_UnsupportedOpenMode, openMode, lib.Alias),
                        $"$.libraries[{lib.Alias}].openMode");
                }

                if (string.IsNullOrWhiteSpace(lib.Path))
                {
                    AddError(outcome, "PLAN_LIB_PATH", TextFormat.Format(CoreText.Lib_PathMissing, lib.Alias), $"$.libraries[{lib.Alias}].path");
                    continue;
                }

                string absLibPath = ResolveAbsolute(lib.Path, manifestDirectory);
                string libExt = Path.GetExtension(absLibPath);
                if (!AllowedLibraryExts.Contains(libExt))
                {
                    AddError(outcome, "PLAN_LIB_EXT",
                        TextFormat.Format(CoreText.Lib_UnsupportedExtension, libExt, lib.Alias),
                        $"$.libraries[{lib.Alias}].path");
                    continue;
                }

                if (!File.Exists(absLibPath))
                {
                    AddError(outcome, "PLAN_LIB_MISSING",
                        TextFormat.Format(CoreText.Lib_FileNotFound, absLibPath),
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
