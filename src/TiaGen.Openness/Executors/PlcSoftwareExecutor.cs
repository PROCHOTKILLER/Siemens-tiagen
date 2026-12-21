using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Siemens.Engineering;
using Siemens.Engineering.HW;
using Siemens.Engineering.HW.Features;
using Siemens.Engineering.SW;
using Siemens.Engineering.SW.Blocks;
using Siemens.Engineering.SW.Blocks.Interface;
using Siemens.Engineering.SW.ExternalSources;
using Siemens.Engineering.SW.Tags;
using Siemens.Engineering.SW.Types;
using TiaGen.Core.Manifest;
using TiaGen.Core.Planning;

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

        public void Apply(Project project, PlcSoftware plc, ExecutionPlan plan)
        {
            var plcSpec = plan.Manifest.Plc;
            if (plcSpec == null) return;

            // 1. Tag tables, tags & user constants
            ApplyTagTables(project, plc, plcSpec.TagTables);

            var nonObSources = (plan.ResolvedSources ?? new List<ResolvedSourceItem>())
                .Where(s => !string.Equals(s.Kind, "ob", StringComparison.OrdinalIgnoreCase))
                .ToList();
            var obSources = (plan.ResolvedSources ?? new List<ResolvedSourceItem>())
                .Where(s => string.Equals(s.Kind, "ob", StringComparison.OrdinalIgnoreCase))
                .ToList();

            // 2. External sources for UDTs, DBs and FBs/FCs (ordered UDT -> DB -> SCL/AWL)
            ApplyExternalSources(plc, nonObSources, plcSpec.CleanupExternalSources);

            // 3. Instance DBs (must exist before OBs that call them; V17 supports CreateInstanceDB for SCL/LAD/FBD/STL/GRAPH/CEM)
            ApplyInstanceDbs(plc, plcSpec.InstanceDbs);

            // 4. Organization Blocks (e.g. Main.scl calling generated Instance DBs)
            ApplyExternalSources(plc, obSources, plcSpec.CleanupExternalSources);

            // 5. Direct DB StartValue overrides (V17 API without XML re-import)
            ApplyStartValueOverrides(plc, plcSpec.StartValueOverrides);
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

                // Note: In V17, GenerateBlocksFromSource supports targeting a user subgroup directly (Manual Sec. 5.12.3.27).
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
