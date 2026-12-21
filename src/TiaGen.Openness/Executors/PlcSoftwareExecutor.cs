using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Siemens.Engineering;
using Siemens.Engineering.HW;
using Siemens.Engineering.HW.Features;
using Siemens.Engineering.Library.MasterCopies;
using Siemens.Engineering.Library.Types;
using Siemens.Engineering.SW;
using Siemens.Engineering.SW.Blocks;
using Siemens.Engineering.SW.Blocks.Interface;
using Siemens.Engineering.SW.ExternalSources;
using Siemens.Engineering.SW.Tags;
using Siemens.Engineering.SW.Types;
using TiaGen.Core.Lad;
using TiaGen.Core.Manifest;
using TiaGen.Core.Planning;
using TiaGen.Openness.Libraries;

namespace TiaGen.Openness.Executors
{
    public sealed class PlcSoftwareExecutor
    {
        public PlcSoftware FindPlcSoftware(Device device)
        {
            foreach (DeviceItem item in HardwareExecutor.EnumerateAllDeviceItems(device))
            {
                SoftwareContainer container = item.GetService<SoftwareContainer>();
                if (container?.Software is PlcSoftware plc)
                    return plc;
            }
            return null;
        }

        public void Apply(Project project, PlcSoftware plc, ExecutionPlan plan, GlobalLibraryRegistry libraries = null)
        {
            var plcSpec = plan.Manifest.Plc;
            if (plcSpec == null) return;

            // 1. Library imports first (ordered Udt -> TagTable -> BlockGroup -> Block) so project SCL/InstanceDBs can reference them
            ApplyLibraryImports(plc, plan.ResolvedLibraryImports, libraries);

            // 2. Tag tables, tags & user constants
            ApplyTagTables(project, plc, plcSpec.TagTables);

            var allSources = plan.ResolvedSources ?? new List<ResolvedSourceItem>();
            var nonObSources = allSources.Where(s => !IsObKind(s.Kind)).ToList();
            var obSources = allSources.Where(s => IsObKind(s.Kind)).ToList();

            var nonObExternal = nonObSources.Where(s => !IsXmlOrLadKind(s.Kind)).ToList();
            var nonObXmlLad = nonObSources.Where(s => IsXmlOrLadKind(s.Kind)).ToList();

            var obExternal = obSources.Where(s => !IsXmlOrLadKind(s.Kind)).ToList();
            var obXmlLad = obSources.Where(s => IsXmlOrLadKind(s.Kind)).ToList();

            // 3a. External sources for UDTs, DBs and SCL/AWL FBs/FCs (ordered UDT -> DB -> SCL/AWL)
            ApplyExternalSources(plc, nonObExternal, plcSpec.CleanupExternalSources);

            // 3b. SimaticML XML & declarative LAD (.lad.json) FBs/FCs via Blocks.Import
            ApplyXmlAndLadBlocks(plc, nonObXmlLad, plan);

            // 4. Instance DBs (must exist before OBs that call them; works for library, SCL, XML & LAD FBs)
            ApplyInstanceDbs(plc, plcSpec.InstanceDbs);

            // 5. Organization Blocks (SCL/AWL OBs and LAD/XML OBs calling generated Instance DBs)
            ApplyExternalSources(plc, obExternal, plcSpec.CleanupExternalSources);
            ApplyXmlAndLadBlocks(plc, obXmlLad, plan);

            // 6. Direct DB StartValue overrides (V17 API without XML re-import)
            ApplyStartValueOverrides(plc, plcSpec.StartValueOverrides);
        }

        private static void ApplyLibraryImports(
            PlcSoftware plc,
            List<LibraryImportSpec> imports,
            GlobalLibraryRegistry libraries)
        {
            if (imports == null || imports.Count == 0) return;
            if (libraries == null)
                throw new InvalidOperationException("GlobalLibraryRegistry is required when plc.libraryImports is configured.");

            foreach (var imp in imports)
            {
                bool isType = string.Equals(imp.SourceKind, "Type", StringComparison.OrdinalIgnoreCase);
                string targetKind = string.IsNullOrWhiteSpace(imp.TargetKind) ? "Block" : imp.TargetKind;
                string ifExists = string.IsNullOrWhiteSpace(imp.IfExists) ? "Replace" : imp.IfExists;
                string expectedName = !string.IsNullOrWhiteSpace(imp.TargetName)
                    ? imp.TargetName
                    : GlobalLibraryRegistry.GetLeafName(imp.Path);

                if (string.Equals(targetKind, "Udt", StringComparison.OrdinalIgnoreCase))
                {
                    PlcTypeGroup group = string.IsNullOrWhiteSpace(imp.TargetGroup)
                        ? (PlcTypeGroup)plc.TypeGroup
                        : EnsureTypeGroup(plc.TypeGroup, imp.TargetGroup);

                    if (!HandleExisting(() => group.Types.Find(expectedName), x => x.Delete(), expectedName, ifExists))
                        continue;

                    if (isType)
                    {
                        LibraryTypeVersion ver = libraries.ResolveTypeVersion(imp.Library, imp.Path, imp.Version);
                        GlobalLibraryRegistry.InvokeCreateFromTypeVersion(group.Types, ver);
                    }
                    else
                    {
                        MasterCopy copy = libraries.ResolveMasterCopy(imp.Library, imp.Path);
                        PlcType created = group.Types.CreateFrom(copy);
                        if (!string.IsNullOrWhiteSpace(imp.TargetName) && created.Name != imp.TargetName)
                            created.SetAttribute("Name", imp.TargetName);
                    }
                }
                else if (string.Equals(targetKind, "TagTable", StringComparison.OrdinalIgnoreCase))
                {
                    PlcTagTableGroup group = string.IsNullOrWhiteSpace(imp.TargetGroup)
                        ? (PlcTagTableGroup)plc.TagTableGroup
                        : EnsureTagTableGroup(plc.TagTableGroup, imp.TargetGroup);

                    if (!HandleExisting(() => group.TagTables.Find(expectedName), x => x.Delete(), expectedName, ifExists))
                        continue;

                    MasterCopy copy = libraries.ResolveMasterCopy(imp.Library, imp.Path);
                    PlcTagTable created = group.TagTables.CreateFrom(copy);
                    if (!string.IsNullOrWhiteSpace(imp.TargetName) && created.Name != imp.TargetName)
                        created.SetAttribute("Name", imp.TargetName);
                }
                else if (string.Equals(targetKind, "BlockGroup", StringComparison.OrdinalIgnoreCase))
                {
                    PlcBlockGroup parent = string.IsNullOrWhiteSpace(imp.TargetGroup)
                        ? (PlcBlockGroup)plc.BlockGroup
                        : EnsureBlockGroup(plc.BlockGroup, imp.TargetGroup);

                    if (!HandleExisting(() => parent.Groups.Find(expectedName), x => x.Delete(), expectedName, ifExists))
                        continue;

                    MasterCopy copy = libraries.ResolveMasterCopy(imp.Library, imp.Path);
                    PlcBlockUserGroup created = parent.Groups.CreateFrom(copy);
                    if (!string.IsNullOrWhiteSpace(imp.TargetName) && created.Name != imp.TargetName)
                        created.SetAttribute("Name", imp.TargetName);
                }
                else
                {
                    PlcBlockGroup group = string.IsNullOrWhiteSpace(imp.TargetGroup)
                        ? (PlcBlockGroup)plc.BlockGroup
                        : EnsureBlockGroup(plc.BlockGroup, imp.TargetGroup);

                    if (!HandleExisting(() => group.Blocks.Find(expectedName), x => x.Delete(), expectedName, ifExists))
                        continue;

                    if (isType)
                    {
                        LibraryTypeVersion ver = libraries.ResolveTypeVersion(imp.Library, imp.Path, imp.Version);
                        GlobalLibraryRegistry.InvokeCreateFromTypeVersion(group.Blocks, ver);
                    }
                    else
                    {
                        MasterCopy copy = libraries.ResolveMasterCopy(imp.Library, imp.Path);
                        PlcBlock created = group.Blocks.CreateFrom(copy);
                        if (!string.IsNullOrWhiteSpace(imp.TargetName) && created.Name != imp.TargetName)
                            created.SetAttribute("Name", imp.TargetName);
                    }
                }
            }
        }

        private static bool HandleExisting<T>(Func<T> finder, Action<T> deleter, string name, string ifExists)
            where T : class
        {
            T existing = finder();
            if (existing == null) return true;

            if (string.Equals(ifExists, "Skip", StringComparison.OrdinalIgnoreCase))
                return false;

            if (string.Equals(ifExists, "Fail", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Target item '{name}' already exists (ifExists='Fail').");

            deleter(existing);
            return true;
        }

        private static void ApplyTagTables(Project project, PlcSoftware plc, List<TagTableSpec> tables)
        {
            foreach (var tableSpec in tables ?? new List<TagTableSpec>())
            {
                PlcTagTable table = plc.TagTableGroup.TagTables.Find(tableSpec.Name)
                    ?? plc.TagTableGroup.TagTables.Create(tableSpec.Name);

                foreach (var tagSpec in tableSpec.Tags ?? new List<TagSpec>())
                {
                    PlcTag existing = table.Tags.Find(tagSpec.Name);
                    if (existing != null) existing.Delete();

                    PlcTag created = table.Tags.Create(tagSpec.Name, tagSpec.DataType, tagSpec.Address ?? string.Empty);
                    ApplyMultilingualComment(project, created.Comment, tagSpec.Comment);
                }

                foreach (var constSpec in tableSpec.Constants ?? new List<UserConstantSpec>())
                {
                    PlcUserConstant existing = table.UserConstants.Find(constSpec.Name);
                    if (existing != null) existing.Delete();

                    PlcUserConstant created = table.UserConstants.Create(constSpec.Name);
                    if (!string.IsNullOrWhiteSpace(constSpec.DataType))
                        created.SetAttribute("DataTypeName", constSpec.DataType);
                    if (constSpec.Value != null)
                        created.SetAttribute("Value", constSpec.Value);
                }
            }
        }


        private static bool IsObKind(string kind)
        {
            return string.Equals(kind, "ob", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(kind, "xmlob", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(kind, "ladob", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsXmlOrLadKind(string kind)
        {
            return string.Equals(kind, "xml", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(kind, "xmlob", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(kind, "lad", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(kind, "ladob", StringComparison.OrdinalIgnoreCase);
        }

        private static void ApplyXmlAndLadBlocks(PlcSoftware plc, List<ResolvedSourceItem> items, ExecutionPlan plan)
        {
            if (items == null || items.Count == 0) return;

            var langs = plan.Manifest?.Project?.Languages?.Active;
            string tempDir = Path.Combine(Path.GetTempPath(), "tiagen-lad-" + Guid.NewGuid().ToString("N"));
            bool createdTempDir = false;

            try
            {
                foreach (var item in items)
                {
                    PlcBlockGroup targetGroup = string.IsNullOrWhiteSpace(item.TargetGroup)
                        ? (PlcBlockGroup)plc.BlockGroup
                        : EnsureBlockGroup(plc.BlockGroup, item.TargetGroup);

                    string xmlFileToImport = item.AbsolutePath;
                    bool isLad = string.Equals(item.Kind, "lad", StringComparison.OrdinalIgnoreCase) ||
                                 string.Equals(item.Kind, "ladob", StringComparison.OrdinalIgnoreCase) ||
                                 item.AbsolutePath.EndsWith(".lad.json", StringComparison.OrdinalIgnoreCase);

                    if (isLad)
                    {
                        LadBlockSpec spec = LadValidator.LoadFromFile(item.AbsolutePath);
                        string xmlContent = LadXmlGenerator.GenerateXml(spec, plan.TiaMajorVersion, langs);

                        if (!createdTempDir)
                        {
                            Directory.CreateDirectory(tempDir);
                            createdTempDir = true;
                        }

                        string safeName = Path.GetFileNameWithoutExtension(item.SourceName);
                        xmlFileToImport = Path.Combine(tempDir, safeName + ".xml");
                        File.WriteAllText(xmlFileToImport, xmlContent, new UTF8Encoding(false));
                    }

                    targetGroup.Blocks.Import(new FileInfo(xmlFileToImport), ImportOptions.Override);
                }
            }
            finally
            {
                if (createdTempDir)
                {
                    try { Directory.Delete(tempDir, true); } catch { }
                }
            }
        }

        private static void ApplyExternalSources(PlcSoftware plc, List<ResolvedSourceItem> sources, bool cleanup)
        {
            var addedSources = new List<PlcExternalSource>();

            foreach (var src in sources ?? new List<ResolvedSourceItem>())
            {
                PlcExternalSource existing = plc.ExternalSourceGroup.ExternalSources.Find(src.SourceName);
                if (existing != null) existing.Delete();

                PlcExternalSource extSource = plc.ExternalSourceGroup.ExternalSources.CreateFromFile(
                    src.SourceName,
                    src.AbsolutePath);
                addedSources.Add(extSource);

                // In V17, GenerateBlocksFromSource supports targeting a user subgroup directly (Manual Sec. 5.12.3.27).
                GenerateBlockOption option = src.KeepOnError ? GenerateBlockOption.KeepOnError : GenerateBlockOption.None;

                if (string.Equals(src.Kind, "udt", StringComparison.OrdinalIgnoreCase))
                {
                    if (!string.IsNullOrWhiteSpace(src.TargetGroup))
                    {
                        PlcTypeUserGroup typeFolder = EnsureTypeGroup(plc.TypeGroup, src.TargetGroup);
                        extSource.GenerateBlocksFromSource(typeFolder, option);
                    }
                    else
                    {
                        extSource.GenerateBlocksFromSource(option);
                    }
                }
                else
                {
                    if (!string.IsNullOrWhiteSpace(src.TargetGroup))
                    {
                        PlcBlockUserGroup blockFolder = EnsureBlockGroup(plc.BlockGroup, src.TargetGroup);
                        extSource.GenerateBlocksFromSource(blockFolder, option);
                    }
                    else
                    {
                        extSource.GenerateBlocksFromSource(option);
                    }
                }
            }

            if (cleanup)
            {
                foreach (var src in addedSources)
                {
                    try { src.Delete(); } catch { }
                }
            }
        }

        private static void ApplyInstanceDbs(PlcSoftware plc, List<InstanceDbSpec> dbs)
        {
            foreach (var dbSpec in dbs ?? new List<InstanceDbSpec>())
            {
                PlcBlockGroup targetGroup = string.IsNullOrWhiteSpace(dbSpec.TargetGroup)
                    ? (PlcBlockGroup)plc.BlockGroup
                    : EnsureBlockGroup(plc.BlockGroup, dbSpec.TargetGroup);

                PlcBlock existing = targetGroup.Blocks.Find(dbSpec.Name);
                if (existing != null) existing.Delete();

                targetGroup.Blocks.CreateInstanceDB(dbSpec.Name, dbSpec.AutoNumber, dbSpec.Number, dbSpec.FbName);
            }
        }

        private static void ApplyStartValueOverrides(PlcSoftware plc, List<StartValueOverrideSpec> overrides)
        {
            foreach (var ov in overrides ?? new List<StartValueOverrideSpec>())
            {
                DataBlock db = FindDataBlockRecursive(plc.BlockGroup, ov.DbName);
                if (db == null)
                    throw new InvalidOperationException($"DataBlock '{ov.DbName}' not found for StartValue override.");

                Member member = db.Interface.Members.Find(ov.MemberPath);
                if (member == null)
                    throw new InvalidOperationException($"Member '{ov.MemberPath}' not found in DB '{ov.DbName}'.");

                member.SetAttribute("StartValue", ov.Value);
            }
        }

        private static PlcBlockUserGroup EnsureBlockGroup(PlcBlockSystemGroup root, string slashPath)
        {
            string[] parts = slashPath.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries);
            PlcBlockUserGroup current = null;
            foreach (string part in parts)
            {
                var groups = current == null ? root.Groups : current.Groups;
                current = groups.Find(part) ?? groups.Create(part);
            }
            return current;
        }

        private static PlcTypeUserGroup EnsureTypeGroup(PlcTypeSystemGroup root, string slashPath)
        {
            string[] parts = slashPath.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries);
            PlcTypeUserGroup current = null;
            foreach (string part in parts)
            {
                var groups = current == null ? root.Groups : current.Groups;
                current = groups.Find(part) ?? groups.Create(part);
            }
            return current;
        }

        private static PlcTagTableUserGroup EnsureTagTableGroup(PlcTagTableSystemGroup root, string slashPath)
        {
            string[] parts = slashPath.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries);
            PlcTagTableUserGroup current = null;
            foreach (string part in parts)
            {
                var groups = current == null ? root.Groups : current.Groups;
                current = groups.Find(part) ?? groups.Create(part);
            }
            return current;
        }

        private static DataBlock FindDataBlockRecursive(PlcBlockGroup group, string name)
        {
            if (group.Blocks.Find(name) is DataBlock db) return db;
            foreach (PlcBlockUserGroup sub in group.Groups)
            {
                DataBlock found = FindDataBlockRecursive(sub, name);
                if (found != null) return found;
            }
            return null;
        }

        private static void ApplyMultilingualComment(Project project, MultilingualText target, Dictionary<string, string> texts)
        {
            if (target == null || texts == null || texts.Count == 0) return;
            foreach (var kv in texts)
            {
                Language lang = project.LanguageSettings.Languages.Find(CultureInfo.GetCultureInfo(kv.Key));
                if (lang == null) continue;
                MultilingualTextItem item = target.Items.Find(lang);
                if (item != null) item.Text = kv.Value;
            }
        }
    }
}
