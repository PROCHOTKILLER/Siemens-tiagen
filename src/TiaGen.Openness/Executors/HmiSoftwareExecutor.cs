using System;
using System.Collections.Generic;
using System.Reflection;
using Siemens.Engineering;
using Siemens.Engineering.HW;
using Siemens.Engineering.HW.Features;
using Siemens.Engineering.Library.MasterCopies;
using TiaGen.Core.Localization;
using TiaGen.Core.Manifest;
using TiaGen.Core.Planning;
using TiaGen.Core.Reporting;
using TiaGen.Core.Resources;
using TiaGen.Openness.Libraries;

namespace TiaGen.Openness.Executors
{
    /// <summary>
    /// Applies the HMI part of a manifest or patch to WinCC Comfort/Advanced (HmiTarget) and WinCC Unified
    /// (HmiSoftware) devices. Reflection keeps the tool free of a hard dependency on the Unified assembly.
    /// </summary>
    public sealed class HmiSoftwareExecutor
    {
        public object FindHmiSoftware(Device device)
        {
            if (device == null) return null;
            foreach (DeviceItem item in HardwareExecutor.EnumerateAllDeviceItems(device))
            {
                Software software = item.GetService<SoftwareContainer>()?.Software;
                if (software != null && software.GetType().Name.IndexOf("Hmi", StringComparison.OrdinalIgnoreCase) >= 0)
                    return software;
            }
            return null;
        }

        public static bool IsUnifiedHmi(object hmiSoftware)
        {
            if (hmiSoftware == null) return false;
            Type type = hmiSoftware.GetType();
            return string.Equals(type.Name, "HmiSoftware", StringComparison.OrdinalIgnoreCase) ||
                   (type.FullName != null && type.FullName.IndexOf("HmiUnified", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        public void Apply(
            Project project,
            object hmiSoftware,
            ResolvedHmiPlan hmiPlan,
            ExecutionPlan rootPlan,
            GlobalLibraryRegistry libraries,
            List<DiagnosticIssue> warnings)
        {
            if (hmiSoftware == null || hmiPlan?.Options == null) return;

            bool isUnified = IsUnifiedHmi(hmiSoftware);
            ApplyLibraryImports(hmiSoftware, hmiPlan.ResolvedLibraryImports, isUnified, libraries, warnings);

            // [INTENT AND RATIONALE] The planner already ordered the files: Cycle, Connection, TextList, Graphic, TagTable, Tag, Template, Popup, Screen, Script.
            foreach (ResolvedHmiXmlImport import in hmiPlan.ResolvedXmlImports ?? new List<ResolvedHmiXmlImport>())
                HmiReflection.ImportXml(HmiCollections.Require(hmiSoftware, import.Kind, import.TargetFolder, isUnified), import.AbsolutePath);

            if (isUnified)
                UnifiedHmiApplier.Apply(hmiSoftware, hmiPlan, warnings);
            else
                ComfortHmiApplier.Apply(hmiSoftware, hmiPlan.Options, rootPlan);
        }

        private static void ApplyLibraryImports(
            object hmi, List<HmiLibraryImportSpec> imports, bool isUnified, GlobalLibraryRegistry libraries, List<DiagnosticIssue> warnings)
        {
            if (imports == null || imports.Count == 0) return;
            if (libraries == null)
                throw new InvalidOperationException(OpennessText.Hmi_RegistryRequired);

            foreach (HmiLibraryImportSpec spec in imports)
            {
                string kind = string.IsNullOrWhiteSpace(spec.TargetKind) ? "Screen" : spec.TargetKind;
                string name = string.IsNullOrWhiteSpace(spec.TargetName) ? GlobalLibraryRegistry.GetLeafName(spec.Path) : spec.TargetName;
                object collection = HmiCollections.Require(hmi, kind, spec.TargetFolder, isUnified);

                if (!PrepareTarget(collection, name, spec.IfExists)) continue;

                if (string.Equals(spec.SourceKind, "Type", StringComparison.OrdinalIgnoreCase))
                {
                    GlobalLibraryRegistry.InvokeCreateFromTypeVersion(
                        collection, libraries.ResolveTypeVersion(spec.Library, spec.Path, spec.Version));
                    continue;
                }

                object created = CreateFromMasterCopy(collection, libraries.ResolveMasterCopy(spec.Library, spec.Path));
                if (created != null && !string.IsNullOrWhiteSpace(spec.TargetName) &&
                    !string.Equals(HmiReflection.GetProperty(created, "Name") as string, spec.TargetName, StringComparison.Ordinal))
                {
                    HmiReflection.SetOrWarn(created, "Name", spec.TargetName, TextFormat.Format(OpennessText.Hmi_LibraryItemOwner, kind, spec.Path), warnings);
                }
            }
        }

        private static object CreateFromMasterCopy(object collection, MasterCopy copy)
        {
            MethodInfo createFrom = collection.GetType().GetMethod("CreateFrom", new[] { typeof(MasterCopy) })
                ?? throw new NotSupportedException(TextFormat.Format(OpennessText.Hmi_NoCreateFromMasterCopy, collection.GetType().Name));
            return HmiReflection.Invoke(createFrom, collection, copy);
        }

        /// <returns>False when the existing item stays.</returns>
        private static bool PrepareTarget(object collection, string name, string ifExists)
        {
            object existing = HmiReflection.Find(collection, name);
            if (existing == null) return true;
            if (string.Equals(ifExists, "Skip", StringComparison.OrdinalIgnoreCase)) return false;
            if (string.Equals(ifExists, "Fail", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException(TextFormat.Format(OpennessText.Hmi_ItemExists, name));

            MethodInfo delete = existing.GetType().GetMethod("Delete", Type.EmptyTypes)
                ?? throw new NotSupportedException(TextFormat.Format(OpennessText.Hmi_ItemCannotBeReplaced, name, existing.GetType().Name));
            HmiReflection.Invoke(delete, existing);
            return true;
        }
    }
}
