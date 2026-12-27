using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Siemens.Engineering;
using Siemens.Engineering.HW;
using Siemens.Engineering.HW.Features;
using Siemens.Engineering.SW;
using Siemens.Engineering.SW.Blocks;
using Siemens.Engineering.SW.Blocks.Interface;
using Siemens.Engineering.SW.ExternalSources;
using TiaGen.Core.IO;
using TiaGen.Core.Lad;
using TiaGen.Core.Localization;
using TiaGen.Core.Manifest;
using TiaGen.Core.Planning;
using TiaGen.Core.Reporting;
using TiaGen.Core.Resources;
using TiaGen.Openness.Libraries;

namespace TiaGen.Openness.Executors
{
    /// <summary>Applies the PLC part of a manifest or patch in dependency order.</summary>
    public sealed class PlcSoftwareExecutor
    {
        public PlcSoftware FindPlcSoftware(Device device)
        {
            foreach (DeviceItem item in HardwareExecutor.EnumerateAllDeviceItems(device))
            {
                if (item.GetService<SoftwareContainer>()?.Software is PlcSoftware plc)
                    return plc;
            }
            return null;
        }

        public void Apply(
            Project project,
            PlcSoftware plc,
            ResolvedPlcPlan plcPlan,
            ExecutionPlan rootPlan,
            GlobalLibraryRegistry libraries,
            List<DiagnosticIssue> warnings)
        {
            PlcOptions options = plcPlan?.Options;
            if (options == null) return;

            List<ResolvedSourceItem> sources = plcPlan.ResolvedSources ?? new List<ResolvedSourceItem>();
            ILookup<bool, ResolvedSourceItem> byStage = sources.ToLookup(
                s => SourceKinds.IsOrganizationBlock(s.Kind) || s.AfterTechnologyObjects);

            // [INTENT AND RATIONALE] Library items first, so SCL sources and instance DBs of the project can reference them.
            PlcLibraryImporter.Apply(plc, plcPlan.ResolvedLibraryImports, libraries);
            ImportTagTables(plc, plcPlan.ResolvedTagTableImports);
            PlcTagTableApplier.Apply(project, plc, options.TagTables, warnings);

            ApplySources(plc, byStage[false], plcPlan, rootPlan, warnings);

            // [INTENT AND RATIONALE] The second stage calls instance DBs and technology objects, so these have to exist first.
            ApplyInstanceDbs(plc, options.InstanceDbs);
            TechnologyObjectApplier.Apply(plc, plcPlan, libraries, warnings);
            ApplySources(plc, byStage[true].Where(s => !SourceKinds.IsOrganizationBlock(s.Kind)), plcPlan, rootPlan, warnings);
            ApplySources(plc, byStage[true].Where(s => SourceKinds.IsOrganizationBlock(s.Kind)), plcPlan, rootPlan, warnings);

            ApplyStartValueOverrides(plc, options.StartValueOverrides);
        }

        /// <inheritdoc cref="CyclicTimingApplier.Apply"/>
        public List<DiagnosticIssue> ApplyCyclicTimings(PlcSoftware plc, ResolvedPlcPlan plcPlan, List<CyclicTimingReading> readings)
        {
            return CyclicTimingApplier.Apply(plc, plcPlan, readings);
        }

        private static void ImportTagTables(PlcSoftware plc, List<ResolvedTagTableImport> imports)
        {
            foreach (ResolvedTagTableImport import in imports ?? new List<ResolvedTagTableImport>())
            {
                PlcGroups.EnsureTagTableGroup(plc, import.TargetGroup).TagTables
                    .Import(new FileInfo(import.AbsolutePath), ImportOptions.Override);
            }
        }

        // [INTENT AND RATIONALE] The planner already ordered the sources: UDT, DB, SCL/AWL. Data blocks imported as SimaticML
        // need the UDTs and are needed by the textual sources, so they go in between.
        private static void ApplySources(
            PlcSoftware plc, IEnumerable<ResolvedSourceItem> sources, ResolvedPlcPlan plcPlan, ExecutionPlan rootPlan, List<DiagnosticIssue> warnings)
        {
            bool cleanup = plcPlan.Options.CleanupExternalSources;
            List<ResolvedSourceItem> all = sources.ToList();
            ILookup<bool, ResolvedSourceItem> byImport = all.ToLookup(s => SourceKinds.IsBlockImport(s.Kind));
            ILookup<bool, ResolvedSourceItem> external = byImport[false].ToLookup(
                s => string.Equals(s.Kind, "udt", StringComparison.OrdinalIgnoreCase));

            ApplyExternalSources(plc, external[true], cleanup, warnings);
            ImportBlocks(plc, byImport[true].Where(s => SourceKinds.IsDataBlockImport(s.Kind)).ToList(), plcPlan, rootPlan, warnings);
            ApplyExternalSources(plc, external[false], cleanup, warnings);
            ImportBlocks(plc, byImport[true].Where(s => !SourceKinds.IsDataBlockImport(s.Kind)).ToList(), plcPlan, rootPlan, warnings);
        }

        private static void ApplyExternalSources(
            PlcSoftware plc, IEnumerable<ResolvedSourceItem> sources, bool cleanup, List<DiagnosticIssue> warnings)
        {
            PlcExternalSourceComposition externalSources = plc.ExternalSourceGroup.ExternalSources;
            var added = new List<PlcExternalSource>();

            foreach (ResolvedSourceItem item in sources)
            {
                externalSources.Find(item.SourceName)?.Delete();
                PlcExternalSource source = externalSources.CreateFromFile(item.SourceName, item.AbsolutePath);
                added.Add(source);
                GenerateBlocks(plc, source, item);
            }

            if (!cleanup) return;
            foreach (PlcExternalSource source in added)
                DeleteSource(source, warnings);
        }

        private static void GenerateBlocks(PlcSoftware plc, PlcExternalSource source, ResolvedSourceItem item)
        {
            GenerateBlockOption option = item.KeepOnError ? GenerateBlockOption.KeepOnError : GenerateBlockOption.None;
            if (string.IsNullOrWhiteSpace(item.TargetGroup))
                source.GenerateBlocksFromSource(option);
            else if (string.Equals(item.Kind, "udt", StringComparison.OrdinalIgnoreCase))
                source.GenerateBlocksFromSource(PlcGroups.EnsureTypeUserGroup(plc, item.TargetGroup), option);
            else
                source.GenerateBlocksFromSource(PlcGroups.EnsureBlockUserGroup(plc, item.TargetGroup), option);
        }

        private static void DeleteSource(PlcExternalSource source, List<DiagnosticIssue> warnings)
        {
            string name = source.Name;
            try
            {
                source.Delete();
            }
            catch (EngineeringException ex)
            {
                warnings.AddWarning("PLC_SOURCE_CLEANUP_FAILED", TextFormat.Format(OpennessText.Block_ExternalSourceKept, name, ex.Message));
            }
        }

        private static void ImportBlocks(
            PlcSoftware plc, List<ResolvedSourceItem> items, ResolvedPlcPlan plcPlan, ExecutionPlan plan, List<DiagnosticIssue> warnings)
        {
            if (items.Count == 0) return;

            BlockNumberRegistry numbers = PlcObjectFinder.CollectNumbers(plc, plcPlan);
            using (var temp = new TempDirectory("lad"))
            {
                foreach (ResolvedSourceItem item in items)
                {
                    string xmlFile;
                    if (!SourceKinds.IsLad(item))
                    {
                        xmlFile = numbers.PrepareImport(item.AbsolutePath, temp, warnings);
                    }
                    else
                    {
                        LadBlockSpec spec = LadValidator.LoadFromFile(item.AbsolutePath);
                        string xml = LadXmlGenerator.GenerateXml(spec, plan.TiaMajorVersion, plan.Manifest?.Project?.Languages?.Active);
                        xmlFile = temp.WriteXml(Path.GetFileNameWithoutExtension(item.SourceName), xml);
                    }

                    IList<PlcBlock> imported = PlcGroups.EnsureBlockGroup(plc, item.TargetGroup).Blocks
                        .Import(new FileInfo(xmlFile), ImportOptions.Override);
                    foreach (PlcBlock block in imported)
                        numbers.Add(PlcObjectFinder.KindOf(block), block.Name, block.Number);
                }
            }
        }

        private static void ApplyInstanceDbs(PlcSoftware plc, List<InstanceDbSpec> specs)
        {
            foreach (InstanceDbSpec spec in specs ?? new List<InstanceDbSpec>())
            {
                PlcBlockComposition blocks = PlcGroups.EnsureBlockGroup(plc, spec.TargetGroup).Blocks;
                blocks.Find(spec.Name)?.Delete();
                blocks.CreateInstanceDB(spec.Name, spec.AutoNumber, spec.Number, spec.FbName);
            }
        }

        private static void ApplyStartValueOverrides(PlcSoftware plc, List<StartValueOverrideSpec> overrides)
        {
            foreach (StartValueOverrideSpec spec in overrides ?? new List<StartValueOverrideSpec>())
            {
                DataBlock db = PlcObjectFinder.FindBlock(plc.BlockGroup, spec.DbName) as DataBlock
                    ?? plc.TechnologicalObjectGroup?.TechnologicalObjects.Find(spec.DbName) as DataBlock
                    ?? throw new InvalidOperationException(TextFormat.Format(OpennessText.Block_DbNotFoundForOverride, spec.DbName));

                Member member = PlcMemberAccess.Find(db.Interface.Members, spec.MemberPath)
                    ?? throw new InvalidOperationException(TextFormat.Format(OpennessText.Block_DbMemberNotFound, spec.MemberPath, spec.DbName));

                member.SetAttribute("StartValue", PlcMemberAccess.FormatStartValue(spec.Value));
            }
        }
    }
}
