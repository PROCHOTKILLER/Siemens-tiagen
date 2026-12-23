using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Siemens.Engineering;
using Siemens.Engineering.HW;
using Siemens.Engineering.HW.Features;
using Siemens.Engineering.Library.MasterCopies;
using Siemens.Engineering.Library.Types;
using TiaGen.Core.Hmi;
using TiaGen.Core.Manifest;
using TiaGen.Core.Planning;
using TiaGen.Openness.Libraries;

namespace TiaGen.Openness.Executors
{
    /// <summary>
    /// Applies HMI manifest configurations to both WinCC Comfort/Advanced (HmiTarget)
    /// and WinCC Unified (HmiSoftware) devices via reflection (zero hard Unified DLL dependency).
    /// </summary>
    public sealed class HmiSoftwareExecutor
    {
        public object FindHmiSoftware(Device device)
        {
            if (device == null) return null;
            foreach (DeviceItem item in HardwareExecutor.EnumerateAllDeviceItems(device))
            {
                SoftwareContainer container = item.GetService<SoftwareContainer>();
                if (container?.Software == null) continue;
                string swName = container.Software.GetType().Name;
                if (swName.IndexOf("Hmi", StringComparison.OrdinalIgnoreCase) >= 0)
                    return container.Software;
            }
            return null;
        }

        public static bool IsUnifiedHmi(object hmiSoftware)
        {
            if (hmiSoftware == null) return false;
            Type t = hmiSoftware.GetType();
            return string.Equals(t.Name, "HmiSoftware", StringComparison.OrdinalIgnoreCase) ||
                   (t.FullName != null && t.FullName.IndexOf("HmiUnified", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        public void Apply(
            Project project,
            object hmiSoftware,
            ResolvedHmiPlan hmiPlan,
            ExecutionPlan rootPlan,
            GlobalLibraryRegistry libraries = null)
        {
            if (hmiSoftware == null || hmiPlan?.Options == null) return;

            bool isUnified = IsUnifiedHmi(hmiSoftware);

            // 1. Library imports (MasterCopy / Type)
            ApplyLibraryImports(hmiSoftware, hmiPlan.ResolvedLibraryImports, libraries);

            // 2. SimaticML XML imports (ordered Cycle -> Connection -> TextList -> Graphic -> TagTable -> Tag -> Template -> Popup -> Screen -> Script)
            ApplyXmlImports(hmiSoftware, hmiPlan.ResolvedXmlImports, isUnified);

            // 3. Declarative HMI Connections
            if (hmiPlan.Options.Connections != null && hmiPlan.Options.Connections.Count > 0)
            {
                if (isUnified)
                {
                    ApplyUnifiedConnections(hmiSoftware, hmiPlan.Options.Connections);
                }
                else
                {
                    // WinCC Comfort/Advanced HmiTarget does not expose Connections.Create() in Openness V17;
                    // connections are created via xmlImports (ConnectionComposition.Import) or device templates.
                    object conns = GetProp(hmiSoftware, "Connections");
                    foreach (var connSpec in hmiPlan.Options.Connections)
                    {
                        object existing = InvokeFind(conns, connSpec.Name);
                        if (existing == null)
                        {
                            throw new NotSupportedException(
                                $"WinCC Comfort/Advanced HmiTarget does not support programmatic creation of HMI connection '{connSpec.Name}' without XML. " +
                                $"Export a connection XML from TIA Portal and reference it in hmis[].xmlImports (kind: 'Connection'), or use WinCC Unified.");
                        }
                    }
                }
            }

            // 4. Declarative HMI TagTables & Tags
            if (hmiPlan.Options.TagTables != null && hmiPlan.Options.TagTables.Count > 0)
            {
                if (isUnified)
                {
                    ApplyUnifiedTagTables(hmiSoftware, hmiPlan.Options.TagTables);
                }
                else
                {
                    ApplyComfortTagTables(hmiSoftware, hmiPlan.Options.TagTables, rootPlan);
                }
            }

            // 5. Declarative HMI TextLists
            if (hmiPlan.Options.TextLists != null && hmiPlan.Options.TextLists.Count > 0)
            {
                if (!isUnified)
                {
                    ApplyComfortTextLists(hmiSoftware, hmiPlan.Options.TextLists, rootPlan);
                }
            }

            // 6. Declarative HMI Templates (imported BEFORE Screens so Template links resolve cleanly)
            if (hmiPlan.Options.Templates != null && hmiPlan.Options.Templates.Count > 0 && !isUnified)
            {
                ApplyComfortScreenCollection(hmiSoftware, hmiPlan.Options.Templates, "Template", rootPlan);
            }

            // 7. Declarative HMI Popups (imported BEFORE Screens so ShowPopupScreen links resolve cleanly)
            if (hmiPlan.Options.Popups != null && hmiPlan.Options.Popups.Count > 0 && !isUnified)
            {
                ApplyComfortScreenCollection(hmiSoftware, hmiPlan.Options.Popups, "Popup", rootPlan);
            }

            // 8. Declarative HMI Screens
            if (hmiPlan.Options.Screens != null && hmiPlan.Options.Screens.Count > 0 && !isUnified)
            {
                ApplyComfortScreenCollection(hmiSoftware, hmiPlan.Options.Screens, "Screen", rootPlan);
            }
        }

        // -------------------------------------------------------------------
        // 1. Library Imports (MasterCopy / LibraryTypeVersion)
        // -------------------------------------------------------------------
        private static void ApplyLibraryImports(
            object hmi,
            List<HmiLibraryImportSpec> imports,
            GlobalLibraryRegistry libraries)
        {
            if (imports == null || imports.Count == 0) return;
            if (libraries == null)
                throw new InvalidOperationException("GlobalLibraryRegistry is required when hmis[].libraryImports is configured.");

            foreach (var imp in imports)
            {
                bool isType = string.Equals(imp.SourceKind, "Type", StringComparison.OrdinalIgnoreCase);
                string targetKind = string.IsNullOrWhiteSpace(imp.TargetKind) ? "Screen" : imp.TargetKind;
                string ifExists = string.IsNullOrWhiteSpace(imp.IfExists) ? "Replace" : imp.IfExists;
                string expectedName = !string.IsNullOrWhiteSpace(imp.TargetName)
                    ? imp.TargetName
                    : GlobalLibraryRegistry.GetLeafName(imp.Path);

                object composition = ResolveCompositionForKind(hmi, targetKind, imp.TargetFolder, isUnified: IsUnifiedHmi(hmi))
                    ?? throw new NotSupportedException($"HMI software '{hmi.GetType().Name}' does not expose a target collection for '{targetKind}'.");

                if (!HandleExisting(composition, expectedName, ifExists))
                    continue;

                object created;
                if (isType)
                {
                    LibraryTypeVersion ver = libraries.ResolveTypeVersion(imp.Library, imp.Path, imp.Version);
                    created = GlobalLibraryRegistry.InvokeCreateFromTypeVersion(composition, ver);
                }
                else
                {
                    MasterCopy copy = libraries.ResolveMasterCopy(imp.Library, imp.Path);
                    MethodInfo createFrom = composition.GetType().GetMethod("CreateFrom", new[] { typeof(MasterCopy) })
                        ?? throw new NotSupportedException($"Collection '{composition.GetType().Name}' does not support CreateFrom(MasterCopy).");
                    created = createFrom.Invoke(composition, new object[] { copy });
                }

                if (!isType && created != null && !string.IsNullOrWhiteSpace(imp.TargetName))
                {
                    TryRename(created, imp.TargetName);
                }
            }
        }

        // -------------------------------------------------------------------
        // 2. SimaticML XML Imports
        // -------------------------------------------------------------------
        private static void ApplyXmlImports(object hmi, List<ResolvedHmiXmlImport> xmlImports, bool isUnified)
        {
            if (xmlImports == null || xmlImports.Count == 0) return;

            foreach (var imp in xmlImports)
            {
                object composition = ResolveCompositionForKind(hmi, imp.Kind, imp.TargetFolder, isUnified)
                    ?? throw new NotSupportedException($"HMI software '{hmi.GetType().Name}' does not expose a collection for XML import kind '{imp.Kind}'.");

                InvokeImportXml(composition, imp.AbsolutePath);
            }
        }

        // -------------------------------------------------------------------
        // 3. WinCC Comfort/Advanced declarative TagTables via SimaticML XML
        // -------------------------------------------------------------------
        private static void ApplyComfortTagTables(object hmi, List<HmiTagTableSpec> tables, ExecutionPlan rootPlan)
        {
            var langs = rootPlan?.Manifest?.Project?.Languages?.Active;
            int tiaVer = rootPlan?.TiaMajorVersion ?? 17;
            string tempDir = Path.Combine(Path.GetTempPath(), "tiagen-hmi-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);

            try
            {
                foreach (var tbl in tables)
                {
                    object tagTablesComp = ResolveCompositionForKind(hmi, "TagTable", tbl.TargetFolder, isUnified: false)
                        ?? throw new NotSupportedException("HmiTarget does not expose TagFolder.TagTables.");

                    string xml = HmiXmlGenerator.GenerateTagTableXml(tbl, tiaVer, langs);
                    string safe = string.Concat((tbl.Name ?? "TagTable").Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
                    string xmlFile = Path.Combine(tempDir, safe + ".xml");
                    File.WriteAllText(xmlFile, xml, new UTF8Encoding(false));

                    InvokeImportXml(tagTablesComp, xmlFile);
                }
            }
            finally
            {
                try { Directory.Delete(tempDir, true); } catch { }
            }
        }


        private static void ApplyComfortTextLists(object hmi, List<HmiTextListSpec> lists, ExecutionPlan rootPlan)
        {
            var langs = rootPlan?.Manifest?.Project?.Languages?.Active;
            int tiaVer = rootPlan?.TiaMajorVersion ?? 17;
            string tempDir = Path.Combine(Path.GetTempPath(), "tiagen-hmi-tl-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);

            try
            {
                object textListsComp = ResolveCompositionForKind(hmi, "TextList", null, isUnified: false)
                    ?? throw new NotSupportedException("HmiTarget does not expose TextLists.");

                foreach (var tl in lists)
                {
                    string xml = HmiXmlGenerator.GenerateTextListXml(tl, tiaVer, langs);
                    string safe = string.Concat((tl.Name ?? "TextList").Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
                    string xmlFile = Path.Combine(tempDir, safe + ".xml");
                    File.WriteAllText(xmlFile, xml, new UTF8Encoding(false));

                    InvokeImportXml(textListsComp, xmlFile);
                }
            }
            finally
            {
                try { Directory.Delete(tempDir, true); } catch { }
            }
        }

        private static void ApplyComfortScreenCollection(
            object hmi,
            List<HmiScreenSpec> items,
            string kind,
            ExecutionPlan rootPlan)
        {
            var langs = rootPlan?.Manifest?.Project?.Languages?.Active;
            int tiaVer = rootPlan?.TiaMajorVersion ?? 17;
            string tempDir = Path.Combine(Path.GetTempPath(), $"tiagen-hmi-{kind.ToLowerInvariant()}-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);

            try
            {
                foreach (var scr in items)
                {
                    object comp = ResolveCompositionForKind(hmi, kind, scr.TargetFolder, isUnified: false)
                        ?? throw new NotSupportedException($"HmiTarget does not expose collection for '{kind}'.");

                    string xml;
                    if (string.Equals(kind, "Template", StringComparison.OrdinalIgnoreCase))
                        xml = HmiXmlGenerator.GenerateTemplateXml(scr, tiaVer, langs);
                    else if (string.Equals(kind, "Popup", StringComparison.OrdinalIgnoreCase))
                        xml = HmiXmlGenerator.GeneratePopupXml(scr, tiaVer, langs);
                    else
                        xml = HmiXmlGenerator.GenerateScreenXml(scr, tiaVer, langs);

                    string safe = string.Concat((scr.Name ?? kind).Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
                    string xmlFile = Path.Combine(tempDir, safe + ".xml");
                    File.WriteAllText(xmlFile, xml, new UTF8Encoding(false));

                    InvokeImportXml(comp, xmlFile);
                }
            }
            finally
            {
                try { Directory.Delete(tempDir, true); } catch { }
            }
        }

        // -------------------------------------------------------------------
        // 4. WinCC Unified declarative Connections & TagTables via reflection
        // -------------------------------------------------------------------
        private static void ApplyUnifiedConnections(object hmi, List<HmiConnectionSpec> connections)
        {
            object conns = GetProp(hmi, "Connections")
                ?? throw new NotSupportedException("WinCC Unified HmiSoftware does not expose Connections.");

            foreach (var c in connections)
            {
                object connObj = InvokeFind(conns, c.Name) ?? InvokeCreateByName(conns, c.Name);
                if (connObj == null)
                    throw new InvalidOperationException($"Failed to create or find Unified HMI connection '{c.Name}'.");

                TrySetPropOrAttr(connObj, "CommunicationDriver", c.CommunicationDriver);
                TrySetPropOrAttr(connObj, "Partner", c.Partner);
                TrySetPropOrAttr(connObj, "Station", c.Station);
                TrySetPropOrAttr(connObj, "Node", c.Node);
                TrySetPropOrAttr(connObj, "Disabled", c.Disabled);
                TrySetPropOrAttr(connObj, "Comment", c.Comment);
            }
        }

        private static void ApplyUnifiedTagTables(object hmi, List<HmiTagTableSpec> tables)
        {
            object tagTables = GetProp(hmi, "TagTables")
                ?? throw new NotSupportedException("WinCC Unified HmiSoftware does not expose TagTables.");

            foreach (var tbl in tables)
            {
                object tblObj = InvokeFind(tagTables, tbl.Name) ?? InvokeCreateByName(tagTables, tbl.Name);
                if (tblObj == null)
                    throw new InvalidOperationException($"Failed to create or find Unified HMI tag table '{tbl.Name}'.");

                object tagsComp = GetProp(tblObj, "Tags") ?? GetProp(hmi, "Tags");
                if (tagsComp == null) continue;

                foreach (var tagSpec in tbl.Tags ?? new List<HmiTagSpec>())
                {
                    object tagObj = InvokeFind(tagsComp, tagSpec.Name) ?? InvokeCreateByName(tagsComp, tagSpec.Name);
                    if (tagObj == null) continue;

                    TrySetPropOrAttr(tagObj, "DataType", tagSpec.DataType);
                    if (!string.IsNullOrWhiteSpace(tagSpec.Connection))
                    {
                        TrySetPropOrAttr(tagObj, "Connection", tagSpec.Connection);
                        TrySetPropOrAttr(tagObj, "PlcTag", tagSpec.PlcTag);
                        TrySetPropOrAttr(tagObj, "Address", tagSpec.Address);
                        TrySetPropOrAttr(tagObj, "AcquisitionCycle", tagSpec.AcquisitionCycle);
                        TrySetPropOrAttr(tagObj, "AcquisitionMode", tagSpec.AcquisitionMode);
                    }
                    if (!string.IsNullOrWhiteSpace(tagSpec.StartValue))
                    {
                        TrySetPropOrAttr(tagObj, "StartValue", tagSpec.StartValue);
                    }
                }
            }
        }

        // -------------------------------------------------------------------
        // Reflection Helpers
        // -------------------------------------------------------------------
        private static object ResolveCompositionForKind(object hmi, string kind, string targetFolder, bool isUnified)
        {
            string k = (kind ?? string.Empty).Trim().ToLowerInvariant();
            if (isUnified)
            {
                switch (k)
                {
                    case "connection": return GetProp(hmi, "Connections");
                    case "tagtable": return GetProp(hmi, "TagTables");
                    case "tag": return GetProp(hmi, "Tags");
                    case "screen": return GetProp(hmi, "Screens");
                    case "script": return GetProp(hmi, "Scripts") ?? GetProp(hmi, "ScriptModules");
                    case "textlist": return GetProp(hmi, "TextLists");
                    default: return null;
                }
            }

            // WinCC Comfort/Advanced (HmiTarget)
            switch (k)
            {
                case "connection":
                    return GetProp(hmi, "Connections");
                case "cycle":
                    return GetProp(hmi, "Cycles");
                case "textlist":
                    return GetProp(hmi, "TextLists");
                case "graphic":
                case "graphiclist":
                    return GetProp(hmi, "GraphicLists") ?? GetProp(hmi, "MultiLingualGraphics");
                case "slidein":
                {
                    object slideFolder = GetProp(hmi, "ScreenSlideinFolder");
                    return GetProp(slideFolder, "ScreenSlideins");
                }
                case "tagtable":
                {
                    object folder = EnsureHmiUserFolder(GetProp(hmi, "TagFolder"), targetFolder);
                    return GetProp(folder, "TagTables");
                }
                case "tag":
                {
                    object tagFolder = GetProp(hmi, "TagFolder");
                    object defaultTable = GetProp(tagFolder, "DefaultTagTable");
                    return GetProp(defaultTable, "Tags");
                }
                case "screen":
                {
                    object folder = EnsureHmiUserFolder(GetProp(hmi, "ScreenFolder"), targetFolder);
                    return GetProp(folder, "Screens");
                }
                case "template":
                {
                    object folder = EnsureHmiUserFolder(GetProp(hmi, "ScreenTemplateFolder"), targetFolder);
                    return GetProp(folder, "ScreenTemplates");
                }
                case "popup":
                {
                    object folder = EnsureHmiUserFolder(GetProp(hmi, "ScreenPopupFolder"), targetFolder);
                    return GetProp(folder, "ScreenPopups");
                }
                case "script":
                {
                    object folder = EnsureHmiUserFolder(GetProp(hmi, "VBScriptFolder"), targetFolder);
                    return GetProp(folder, "VBScripts");
                }
                default:
                    return null;
            }
        }

        private static object EnsureHmiUserFolder(object rootFolder, string slashPath)
        {
            if (rootFolder == null || string.IsNullOrWhiteSpace(slashPath))
                return rootFolder;

            object current = rootFolder;
            string[] parts = slashPath.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string rawPart in parts)
            {
                string part = rawPart.Trim();
                object subFolders = GetProp(current, "Folders");
                if (subFolders == null)
                    throw new NotSupportedException($"Folder '{current.GetType().Name}' does not expose sub-Folders.");

                object next = InvokeFind(subFolders, part) ?? InvokeCreateByName(subFolders, part);
                if (next == null)
                    throw new InvalidOperationException($"Failed to create or find HMI subfolder '{part}'.");
                current = next;
            }

            return current;
        }

        private static void InvokeImportXml(object composition, string xmlFilePath)
        {
            MethodInfo importMethod = composition.GetType().GetMethod("Import", new[] { typeof(FileInfo), typeof(ImportOptions) })
                ?? throw new NotSupportedException($"Collection '{composition.GetType().Name}' does not support Import(FileInfo, ImportOptions).");

            importMethod.Invoke(composition, new object[] { new FileInfo(xmlFilePath), ImportOptions.Override });
        }

        private static bool HandleExisting(object composition, string expectedName, string ifExists)
        {
            object existing = InvokeFind(composition, expectedName);
            if (existing == null) return true;

            if (string.Equals(ifExists, "Skip", StringComparison.OrdinalIgnoreCase))
                return false;

            if (string.Equals(ifExists, "Fail", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"HMI item '{expectedName}' already exists (ifExists='Fail').");

            MethodInfo del = existing.GetType().GetMethod("Delete", Type.EmptyTypes);
            del?.Invoke(existing, null);
            return true;
        }

        private static object GetProp(object obj, string propName)
        {
            if (obj == null) return null;
            PropertyInfo p = obj.GetType().GetProperty(propName, BindingFlags.Public | BindingFlags.Instance);
            return p?.GetValue(obj, null);
        }

        private static object InvokeFind(object composition, string name)
        {
            if (composition == null || string.IsNullOrWhiteSpace(name)) return null;
            MethodInfo find = composition.GetType().GetMethod("Find", new[] { typeof(string) });
            return find?.Invoke(composition, new object[] { name });
        }

        private static object InvokeCreateByName(object composition, string name)
        {
            if (composition == null || string.IsNullOrWhiteSpace(name)) return null;
            MethodInfo create = composition.GetType().GetMethod("Create", new[] { typeof(string) });
            return create?.Invoke(composition, new object[] { name });
        }

        private static void TryRename(object obj, string newName)
        {
            if (obj == null || string.IsNullOrWhiteSpace(newName)) return;
            try
            {
                string current = GetProp(obj, "Name")?.ToString();
                if (string.Equals(current, newName, StringComparison.Ordinal)) return;

                if (obj is IEngineeringObject eng)
                {
                    eng.SetAttribute("Name", newName);
                    return;
                }

                PropertyInfo p = obj.GetType().GetProperty("Name");
                if (p != null && p.CanWrite) p.SetValue(obj, newName, null);
            }
            catch { }
        }

        private static void TrySetPropOrAttr(object obj, string name, object value)
        {
            if (obj == null || value == null) return;
            if (value is string s && string.IsNullOrWhiteSpace(s)) return;

            try
            {
                PropertyInfo p = obj.GetType().GetProperty(name);
                if (p != null && p.CanWrite)
                {
                    p.SetValue(obj, value, null);
                    return;
                }
            }
            catch { }

            if (obj is IEngineeringObject eng)
            {
                try { eng.SetAttribute(name, value); } catch { }
            }
        }
    }
}
