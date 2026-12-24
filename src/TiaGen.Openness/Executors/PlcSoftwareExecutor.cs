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
using Siemens.Engineering.SW.TechnologicalObjects;
using Siemens.Engineering.SW.Types;
using TiaGen.Core.Lad;
using TiaGen.Core.Manifest;
using TiaGen.Core.Planning;
using TiaGen.Core.Reporting;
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
            ResolvedPlcPlan primary = plan?.ResolvedPlcs?.FirstOrDefault() ?? new ResolvedPlcPlan
            {
                TargetDevice = plan?.Manifest?.Plc?.TargetDevice,
                Options = plan?.Manifest?.Plc,
                ResolvedLibraryImports = plan?.ResolvedLibraryImports ?? new List<LibraryImportSpec>(),
                ResolvedSources = plan?.ResolvedSources ?? new List<ResolvedSourceItem>(),
                ResolvedTechnologyObjects = plan?.ResolvedTechnologyObjects ?? new List<ResolvedTechnologyObjectSpec>()
            };
            Apply(project, plc, primary, plan, libraries);
        }

        public void Apply(
            Project project,
            PlcSoftware plc,
            ResolvedPlcPlan plcPlan,
            ExecutionPlan rootPlan,
            GlobalLibraryRegistry libraries = null)
        {
            var plcSpec = plcPlan?.Options;
            if (plcSpec == null) return;

            // 1. Library imports first (ordered Udt -> TagTable -> BlockGroup -> Block) so project SCL/InstanceDBs can reference them
            ApplyLibraryImports(plc, plcPlan.ResolvedLibraryImports, libraries);

            // 2. Tag tables, tags & user constants
            ApplyTagTables(project, plc, plcSpec.TagTables);

            var allSources = plcPlan.ResolvedSources ?? new List<ResolvedSourceItem>();
            var nonObSources = allSources.Where(s => !IsObKind(s.Kind)).ToList();
            var obSources = allSources.Where(s => IsObKind(s.Kind)).ToList();

            var nonObExternal = nonObSources.Where(s => !IsXmlOrLadKind(s.Kind)).ToList();
            var nonObXmlLad = nonObSources.Where(s => IsXmlOrLadKind(s.Kind)).ToList();

            var obExternal = obSources.Where(s => !IsXmlOrLadKind(s.Kind)).ToList();
            var obXmlLad = obSources.Where(s => IsXmlOrLadKind(s.Kind)).ToList();

            // 3a. External sources for UDTs, DBs and SCL/AWL FBs/FCs (ordered UDT -> DB -> SCL/AWL)
            ApplyExternalSources(plc, nonObExternal, plcSpec.CleanupExternalSources);

            // 3b. SimaticML XML & declarative LAD (.lad.json) FBs/FCs via Blocks.Import
            ApplyXmlAndLadBlocks(plc, nonObXmlLad, rootPlan);

            // 4a. Instance DBs (must exist before OBs that call them; works for library, SCL, XML & LAD FBs)
            ApplyInstanceDbs(plc, plcSpec.InstanceDbs);

            // 4b. Technology Objects (PID_Compact, PID_Temp, TO_SpeedAxis, TO_PositioningAxis, XML import, MasterCopy)
            ApplyTechnologyObjects(plc, plcPlan.ResolvedTechnologyObjects, libraries);

            // 5. Organization Blocks (SCL/AWL OBs and LAD/XML OBs calling generated Instance DBs & TOs)
            ApplyExternalSources(plc, obExternal, plcSpec.CleanupExternalSources);
            ApplyXmlAndLadBlocks(plc, obXmlLad, rootPlan);

            // 6. Direct DB StartValue overrides (V17 API without XML re-import; supports nested member paths)
            ApplyStartValueOverrides(plc, plcSpec.StartValueOverrides);
        }

        private static void ApplyTechnologyObjects(
            PlcSoftware plc,
            List<ResolvedTechnologyObjectSpec> items,
            GlobalLibraryRegistry libraries)
        {
            if (items == null || items.Count == 0) return;

            var toGroup = plc.TechnologicalObjectGroup
                ?? throw new NotSupportedException("PlcSoftware.TechnologicalObjectGroup is not available on this PLC.");
            TechnologicalInstanceDBComposition composition = toGroup.TechnologicalObjects;

            foreach (var resolved in items)
            {
                TechnologyObjectSpec spec = resolved.Spec;
                string ifExists = string.IsNullOrWhiteSpace(spec.IfExists) ? "Replace" : spec.IfExists;

                TechnologicalInstanceDB existing = composition.Find(spec.Name);
                TechnologicalInstanceDB created = null;
                bool isUpdateMode = string.Equals(ifExists, "Update", StringComparison.OrdinalIgnoreCase);

                if (existing != null)
                {
                    if (string.Equals(ifExists, "Skip", StringComparison.OrdinalIgnoreCase))
                        continue;

                    if (string.Equals(ifExists, "Fail", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException($"Technology Object '{spec.Name}' already exists (ifExists='Fail').");

                    if (isUpdateMode)
                    {
                        created = existing;
                    }
                    else
                    {
                        existing.Delete();
                    }
                }

                if (created != null)
                {
                    // Reuse existing TO in Update mode
                }
                else if (!string.IsNullOrWhiteSpace(resolved.ImportXmlAbsolute))
                {
                    IList<TechnologicalInstanceDB> imported = composition.Import(
                        new FileInfo(resolved.ImportXmlAbsolute),
                        ImportOptions.Override);
                    created = imported.FirstOrDefault() ?? composition.Find(spec.Name);
                    if (created != null && !string.IsNullOrWhiteSpace(spec.Name) &&
                        !string.Equals(created.Name, spec.Name, StringComparison.Ordinal))
                    {
                        created.SetAttribute("Name", spec.Name);
                    }
                }
                else if (spec.FromMasterCopy != null)
                {
                    if (libraries == null)
                        throw new InvalidOperationException("GlobalLibraryRegistry is required when technologyObject.fromMasterCopy is used.");

                    MasterCopy copy = libraries.ResolveMasterCopy(spec.FromMasterCopy.Library, spec.FromMasterCopy.Path);
                    created = composition.CreateFrom(copy);
                    if (created != null && !string.IsNullOrWhiteSpace(spec.Name) &&
                        !string.Equals(created.Name, spec.Name, StringComparison.Ordinal))
                    {
                        created.SetAttribute("Name", spec.Name);
                    }
                }
                else if (!string.IsNullOrWhiteSpace(spec.Type) && !string.IsNullOrWhiteSpace(spec.Version))
                {
                    Version ver = Version.Parse(spec.Version);
                    try
                    {
                        created = composition.Create(spec.Name, spec.Type, ver);
                    }
                    catch (Exception ex)
                    {
                        throw new InvalidOperationException(
                            $"Failed to create Technology Object '{spec.Name}' of type '{spec.Type}' version '{ver}': {ex.Message}",
                            ex);
                    }
                }

                else if (isUpdateMode)
                {
                    throw new InvalidOperationException(
                        $"Technology Object '{spec.Name}' was not found for ifExists='Update' and no creation source (type/version, importXml, or fromMasterCopy) was provided.");
                }

                if (created == null)
                    throw new InvalidOperationException($"Technology Object '{spec.Name}' could not be created or resolved.");

                if (spec.AutoNumber.HasValue)
                {
                    created.AutoNumber = spec.AutoNumber.Value;
                    if (!spec.AutoNumber.Value && spec.Number.HasValue && spec.Number.Value > 0)
                    {
                        created.Number = spec.Number.Value;
                    }
                }

                if (spec.Parameters != null && spec.Parameters.Count > 0)
                {
                    ApplyTechnologyObjectParameters(created, spec.Parameters);
                }
            }
        }

        private static void ApplyTechnologyObjectParameters(
            TechnologicalInstanceDB techObj,
            Dictionary<string, object> parameters)
        {
            foreach (var kv in parameters)
            {
                string paramName = kv.Key;
                object rawValue = kv.Value;

                // 1. Primary path: TechnologicalInstanceDB.Parameters (Motion / PID configuration parameters)
                TechnologicalParameter param = techObj.Parameters.Find(paramName);
                if (param != null)
                {
                    object currentVal = null;
                    try { currentVal = param.Value; } catch { }
                    object coerced = CoerceParameterValue(currentVal, rawValue);
                    try
                    {
                        param.Value = coerced;
                    }
                    catch
                    {
                        param.SetAttribute("Value", coerced);
                    }
                    continue;
                }

                // 2. Fallback path: Interface member StartValue (supports dot-delimited nested members like Retain.CtrlParams.Gain)
                Member member = FindMemberByPath(techObj.Interface?.Members, paramName);
                if (member != null)
                {
                    string formatted = FormatStartValue(rawValue);
                    member.SetAttribute("StartValue", formatted);
                    continue;
                }

                throw new InvalidOperationException(
                    $"Parameter or interface member '{paramName}' not found on Technology Object '{techObj.Name}' ({techObj.OfSystemLibElement} V{techObj.OfSystemLibVersion}).");
            }
        }

        private static object CoerceParameterValue(object currentValue, object incomingValue)
        {
            if (incomingValue == null) return null;
            if (currentValue == null) return incomingValue;

            Type targetType = currentValue.GetType();
            if (targetType.IsInstanceOfType(incomingValue))
                return incomingValue;

            if (targetType.IsEnum)
            {
                if (incomingValue is string s)
                    return Enum.Parse(targetType, s, ignoreCase: true);
                return Enum.ToObject(targetType, incomingValue);
            }

            if (targetType == typeof(string))
                return Convert.ToString(incomingValue, CultureInfo.InvariantCulture);

            if (targetType == typeof(bool))
            {
                if (incomingValue is string bs && bool.TryParse(bs, out bool parsedBool))
                    return parsedBool;
                return Convert.ToBoolean(incomingValue, CultureInfo.InvariantCulture);
            }

            try
            {
                return Convert.ChangeType(incomingValue, targetType, CultureInfo.InvariantCulture);
            }
            catch
            {
                return incomingValue;
            }
        }

        private static string FormatStartValue(object val)
        {
            if (val == null) return string.Empty;
            if (val is bool b) return b ? "TRUE" : "FALSE";
            return Convert.ToString(val, CultureInfo.InvariantCulture);
        }

        private static Member FindMemberByPath(MemberComposition rootMembers, string memberPath)
        {
            if (rootMembers == null || string.IsNullOrWhiteSpace(memberPath)) return null;

            Member direct = rootMembers.Find(memberPath);
            if (direct != null) return direct;
            if (!memberPath.StartsWith("Static.", StringComparison.OrdinalIgnoreCase))
            {
                Member underStatic = rootMembers.Find("Static." + memberPath);
                if (underStatic != null) return underStatic;
            }

            string[] parts = memberPath.Split(new[] { '.' }, StringSplitOptions.RemoveEmptyEntries);
            MemberComposition currentComp = rootMembers;
            Member current = null;

            foreach (string part in parts)
            {
                if (currentComp == null) return null;
                current = currentComp.Find(part);
                if (current == null) return null;
                var subProp = current.GetType().GetProperty("Members") ?? current.GetType().GetProperty("SubMembers"); currentComp = subProp?.GetValue(current, null) as MemberComposition;
            }

            return current;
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

        /// <summary>
        /// Checks the timing of imported cyclic interrupt OBs and writes it where TIA Portal allows that.
        /// Call it outside the transaction: a failure here must not undo the import.
        /// </summary>
        public List<DiagnosticIssue> ApplyCyclicTimings(PlcSoftware plc, ResolvedPlcPlan plcPlan, List<CyclicTimingReading> readings)
        {
            var issues = new List<DiagnosticIssue>();
            foreach (var item in plcPlan?.ResolvedSources ?? new List<ResolvedSourceItem>())
            {
                if (!IsXmlOrLadKind(item.Kind) || !IsLadSource(item)) continue;

                LadBlockSpec spec = LadValidator.LoadFromFile(item.AbsolutePath);
                if (!CyclicInterruptTiming.IsRequested(spec)) continue;

                List<CyclicTimingReading> blockReadings = CyclicInterruptTiming.CreateReadings(spec);
                string failure = null;
                try
                {
                    PlcBlockGroup group = string.IsNullOrWhiteSpace(item.TargetGroup)
                        ? (PlcBlockGroup)plc.BlockGroup
                        : EnsureBlockGroup(plc.BlockGroup, item.TargetGroup);
                    PlcBlock ob = group.Blocks.Find(spec.Name)
                        ?? throw new InvalidOperationException($"OB '{spec.Name}' not found after the import.");
                    ApplyCyclicTiming(ob, blockReadings);
                }
                catch (Exception ex) when (!(ex is NonRecoverableException))
                {
                    failure = ex.Message;
                }

                foreach (CyclicTimingReading reading in blockReadings)
                {
                    readings.Add(reading);
                    DiagnosticIssue issue = CyclicInterruptTiming.Check(reading);
                    if (issue == null) continue;
                    if (failure != null) issue.Details.Add(failure);
                    issues.Add(issue);
                }
            }
            return issues;
        }

        private static void ApplyCyclicTiming(IEngineeringObject ob, List<CyclicTimingReading> readings)
        {
            var attributes = new Dictionary<string, EngineeringAttributeInfo>(StringComparer.Ordinal);
            foreach (EngineeringAttributeInfo info in ob.GetAttributeInfos())
                attributes[info.Name] = info;

            if (!attributes.ContainsKey(CyclicInterruptTiming.CyclicTimeAttribute)) return;

            // The phase offset uses the same unit, but its usual value of zero does not reveal it.
            long? unitUs = CyclicInterruptTiming.DetectUnitUs(ReadInt64(ob, CyclicInterruptTiming.CyclicTimeAttribute));

            foreach (CyclicTimingReading reading in readings)
            {
                if (!attributes.TryGetValue(reading.Attribute, out EngineeringAttributeInfo info)) continue;

                reading.Writable = info.AccessMode != EngineeringAttributeAccessMode.Read;
                reading.RawValue = ReadInt64(ob, reading.Attribute);
                if (!unitUs.HasValue) continue;
                reading.ActualUs = reading.RawValue * unitUs;

                long? target = CyclicInterruptTiming.ToRaw(reading.RequestedUs, unitUs.Value);
                if (reading.ActualUs == reading.RequestedUs || !reading.Writable || !target.HasValue) continue;

                Type valueType = ob.GetAttribute(reading.Attribute).GetType();
                ob.SetAttribute(reading.Attribute, Convert.ChangeType(target.Value, valueType, CultureInfo.InvariantCulture));
                reading.Written = true;
                reading.RawValue = ReadInt64(ob, reading.Attribute);
                reading.ActualUs = reading.RawValue * unitUs;
            }
        }

        private static long ReadInt64(IEngineeringObject obj, string attribute)
        {
            return Convert.ToInt64(obj.GetAttribute(attribute), CultureInfo.InvariantCulture);
        }

        private static bool IsLadSource(ResolvedSourceItem item)
        {
            return string.Equals(item.Kind, "lad", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(item.Kind, "ladob", StringComparison.OrdinalIgnoreCase) ||
                   item.AbsolutePath.EndsWith(".lad.json", StringComparison.OrdinalIgnoreCase);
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
                    if (IsLadSource(item))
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
                DataBlock db = FindDataBlockRecursive(plc.BlockGroup, ov.DbName)
                    ?? (DataBlock)plc.TechnologicalObjectGroup?.TechnologicalObjects.Find(ov.DbName);
                if (db == null)
                    throw new InvalidOperationException($"DataBlock '{ov.DbName}' not found for StartValue override.");

                Member member = FindMemberByPath(db.Interface.Members, ov.MemberPath);
                if (member == null)
                    throw new InvalidOperationException($"Member '{ov.MemberPath}' not found in DB '{ov.DbName}'.");

                member.SetAttribute("StartValue", FormatStartValue(ov.Value));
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
