using System;
using System.Collections.Generic;
using Siemens.Engineering;
using Siemens.Engineering.Library.MasterCopies;
using Siemens.Engineering.SW;
using Siemens.Engineering.SW.Blocks;
using Siemens.Engineering.SW.Tags;
using Siemens.Engineering.SW.Types;
using TiaGen.Core.Localization;
using TiaGen.Core.Manifest;
using TiaGen.Core.Resources;
using TiaGen.Openness.Libraries;

namespace TiaGen.Openness.Executors
{
    /// <summary>Copies master copies and library types into the PLC.</summary>
    internal static class PlcLibraryImporter
    {
        public static void Apply(PlcSoftware plc, List<LibraryImportSpec> imports, GlobalLibraryRegistry libraries)
        {
            if (imports == null || imports.Count == 0) return;
            if (libraries == null)
                throw new InvalidOperationException(OpennessText.Library_RegistryRequired);

            foreach (LibraryImportSpec spec in imports)
                Import(plc, spec, libraries);
        }

        private static void Import(PlcSoftware plc, LibraryImportSpec spec, GlobalLibraryRegistry libraries)
        {
            switch ((spec.TargetKind ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "udt":
                    PlcTypeComposition types = PlcGroups.EnsureTypeGroup(plc, spec.TargetGroup).Types;
                    Place<PlcType>(spec, libraries, types, types.Find, types.CreateFrom, existing => existing.Delete());
                    break;

                case "tagtable":
                    PlcTagTableComposition tables = PlcGroups.EnsureTagTableGroup(plc, spec.TargetGroup).TagTables;
                    Place<PlcTagTable>(spec, libraries, tables, tables.Find, tables.CreateFrom, existing => existing.Delete());
                    break;

                case "blockgroup":
                    PlcBlockUserGroupComposition groups = PlcGroups.EnsureBlockGroup(plc, spec.TargetGroup).Groups;
                    Place<PlcBlockUserGroup>(spec, libraries, groups, groups.Find, groups.CreateFrom, existing => existing.Delete());
                    break;

                default:
                    PlcBlockComposition blocks = PlcGroups.EnsureBlockGroup(plc, spec.TargetGroup).Blocks;
                    Place<PlcBlock>(spec, libraries, blocks, blocks.Find, blocks.CreateFrom, existing => existing.Delete());
                    break;
            }
        }

        private static void Place<T>(
            LibraryImportSpec spec,
            GlobalLibraryRegistry libraries,
            object composition,
            Func<string, T> find,
            Func<MasterCopy, T> createFromCopy,
            Action<T> delete)
            where T : class, IEngineeringObject
        {
            string name = string.IsNullOrWhiteSpace(spec.TargetName) ? GlobalLibraryRegistry.GetLeafName(spec.Path) : spec.TargetName;
            T existing = find(name);
            if (existing != null)
            {
                if (string.Equals(spec.IfExists, "Skip", StringComparison.OrdinalIgnoreCase)) return;
                if (string.Equals(spec.IfExists, "Fail", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException(TextFormat.Format(OpennessText.Block_TargetItemExists, name));
                delete(existing);
            }

            if (string.Equals(spec.SourceKind, "Type", StringComparison.OrdinalIgnoreCase))
            {
                GlobalLibraryRegistry.InvokeCreateFromTypeVersion(
                    composition, libraries.ResolveTypeVersion(spec.Library, spec.Path, spec.Version));
                return;
            }

            T created = createFromCopy(libraries.ResolveMasterCopy(spec.Library, spec.Path));
            if (!string.IsNullOrWhiteSpace(spec.TargetName) &&
                !string.Equals(created.GetAttribute("Name") as string, spec.TargetName, StringComparison.Ordinal))
            {
                created.SetAttribute("Name", spec.TargetName);
            }
        }
    }
}
