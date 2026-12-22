using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Newtonsoft.Json;
using Siemens.Engineering;
using Siemens.Engineering.HW;
using Siemens.Engineering.SW;
using Siemens.Engineering.SW.Blocks;
using Siemens.Engineering.SW.Tags;
using Siemens.Engineering.SW.Types;
using TiaGen.Core.Export;
using TiaGen.Core.Reporting;
using TiaGen.Openness.Cax;
using TiaGen.Openness.Executors;
using TiaGen.Openness.Inspection;
using TiaGen.Openness.Session;

namespace TiaGen.Openness.Export
{
    public sealed class ProjectExporter
    {
        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);
        private static readonly JsonSerializerSettings JsonSettings = new JsonSerializerSettings
        {
            Formatting = Formatting.Indented,
            NullValueHandling = NullValueHandling.Ignore
        };

        public ToolResult Export(ExportRequest request)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            ExportSelector.NormalizeScopes(request);

            var result = new ToolResult { Command = "export", Ok = false };
            string absProject = Path.GetFullPath(request.ProjectPath);
            if (!File.Exists(absProject))
            {
                result.Diagnostics.Add(new DiagnosticIssue
                {
                    Code = "FILE_NOT_FOUND",
                    Severity = DiagnosticSeverity.Error,
                    Message = $"TIA project file not found: '{absProject}'. (If the path contains spaces, wrap it in quotes.)",
                    Path = absProject
                });
                result.ExitCode = 1;
                return result;
            }

            string absOut = Path.GetFullPath(request.OutputDirectory);
            Directory.CreateDirectory(absOut);

            using (var session = request.AttachRunning ? TiaSession.AttachFirstRunning() : TiaSession.StartNew(false))
            {
                Project project = null;
                try
                {
                    project = session.Portal.Projects.OpenWithUpgrade(new FileInfo(absProject));
                    TopologySnapshot snapshot = ProjectTopologyService.AnalyzeProject(project, TopologyDepth.Tree);

                    var matched = snapshot.Devices
                        .Where(d => ExportSelector.MatchesDevice(d.Info, request))
                        .ToList();

                    var index = new ExportIndexReport
                    {
                        ProjectName = project.Name,
                        ProjectPath = absProject,
                        OutputDirectory = absOut,
                        Format = request.Format,
                        Scopes = ExportSelector.GetActiveScopeNames(request),
                        Filters = new Dictionary<string, object>
                        {
                            ["devices"] = request.DevicePatterns,
                            ["groups"] = request.GroupPatterns,
                            ["roles"] = request.Roles,
                            ["blockGroups"] = request.BlockGroupPatterns,
                            ["blocks"] = request.BlockPatterns,
                            ["includeSystemBlocks"] = request.IncludeSystemBlocks,
                            ["compileBeforeExport"] = request.CompileBeforeExport
                        }
                    };
                    index.Stats.MatchedDevices = matched.Count;

                    // 1. Hardware scope (subnets, IoSystems, matched devices, modules, slots, IPs, IO addresses)
                    if (request.ExportHardware)
                    {
                        string hwPath = Path.Combine(absOut, "hardware.json");
                        var hwDoc = BuildHardwareExportObject(project, snapshot, matched);
                        WriteJson(hwPath, hwDoc);
                        index.HardwareFile = "hardware.json";
                        result.Artifacts.Add(hwPath);
                    }

                    // 1b. Optional CAx / AutomationML (.aml) export
                    if (request.ExportCax)
                    {
                        try
                        {
                            string caxDir = Path.Combine(absOut, "cax");
                            Directory.CreateDirectory(caxDir);

                            bool singleFilteredDevice = matched.Count == 1 && matched.Count < snapshot.Devices.Count;
                            string amlBaseName = singleFilteredDevice
                                ? SanitizeSegment(matched[0].Info.Name)
                                : SanitizeSegment(project.Name);
                            string amlAbs = Path.Combine(caxDir, amlBaseName + ".aml");
                            string logAbs = Path.Combine(caxDir, amlBaseName + ".export.log");

                            CaxOperationSummary caxSum = CaxService.ExportProject(
                                project,
                                amlAbs,
                                singleFilteredDevice ? matched[0].Info.Name : null,
                                logAbs);

                            if (caxSum.Succeeded || caxSum.PartialSuccess)
                            {
                                index.CaxFile = $"cax/{amlBaseName}.aml";
                                index.CaxLogFile = $"cax/{amlBaseName}.export.log";
                                if (File.Exists(amlAbs)) result.Artifacts.Add(amlAbs);
                                if (File.Exists(logAbs)) result.Artifacts.Add(logAbs);

                                if (caxSum.PartialSuccess)
                                {
                                    string detail = caxSum.Errors.Count > 0
                                        ? string.Join(" | ", caxSum.Errors)
                                        : $"Partial CAx export; see {logAbs}";
                                    index.Skipped.Add(new ExportSkippedItem
                                    {
                                        Device = singleFilteredDevice ? matched[0].Info.Name : project.Name,
                                        Scope = "cax",
                                        Item = amlBaseName + ".aml (partial)",
                                        Reason = detail
                                    });
                                }
                            }
                            else
                            {
                                index.Skipped.Add(new ExportSkippedItem
                                {
                                    Device = singleFilteredDevice ? matched[0].Info.Name : project.Name,
                                    Scope = "cax",
                                    Item = amlBaseName + ".aml",
                                    Reason = caxSum.Errors.Count > 0
                                        ? string.Join(" | ", caxSum.Errors)
                                        : $"CaxProvider.Export returned false. See {logAbs}"
                                });
                            }
                        }
                        catch (Exception caxEx)
                        {
                            index.Skipped.Add(new ExportSkippedItem
                            {
                                Device = project.Name,
                                Scope = "cax",
                                Item = "project.aml",
                                Reason = caxEx.Message
                            });
                        }
                    }

                    // 2. Per-device software exports
                    bool needRaw = request.Format == ExportFormat.Raw || request.Format == ExportFormat.Both;
                    bool needAi = request.Format == ExportFormat.Ai || request.Format == ExportFormat.Both;

                    foreach (var disc in matched)
                    {
                        var devEntry = new ExportedDeviceSummary
                        {
                            Name = disc.Info.Name,
                            Group = disc.Info.Group,
                            Role = disc.Info.Role,
                            Ip = disc.Info.Ip
                        };

                        if (disc.PlcSoftware != null)
                        {
                            if (request.CompileBeforeExport)
                            {
                                try
                                {
                                    // Compile PlcSoftware in-memory (without saving .ap17) so inconsistent blocks/UDTs can be exported
                                    CompilerSummary comp = ProjectCompiler.Compile(disc.PlcSoftware)
                                        ?? ProjectCompiler.Compile(disc.Device);
                                    if (comp != null)
                                    {
                                        devEntry.PreExportCompile = comp;
                                        result.Compiler = MergeCompilerSummary(result.Compiler, comp);
                                    }
                                }
                                catch (Exception compEx)
                                {
                                    devEntry.Notes.Add($"Pre-export compile warning on '{disc.Info.Name}': {compEx.Message}");
                                }
                            }

                            string devSafe = SanitizeSegment(disc.Info.Name);
                            string plcRootRel = $"plc/{devSafe}";
                            string plcRootAbs = Path.Combine(absOut, "plc", devSafe);

                            if (request.ExportPlcTags)
                            {
                                ExportPlcTags(disc, plcRootAbs, plcRootRel, needRaw, devEntry, index, result);
                            }

                            if (request.ExportPlcTypes)
                            {
                                ExportPlcTypes(disc, plcRootAbs, plcRootRel, needRaw, needAi, devEntry, index, result);
                            }

                            if (request.ExportProgramBlocks)
                            {
                                ExportProgramBlocks(disc, request, plcRootAbs, plcRootRel, needRaw, needAi, devEntry, index, result);
                            }

                            if (request.ExportTechnologyObjects)
                            {
                                ExportTechnologyObjects(disc, plcRootAbs, plcRootRel, needRaw, needAi, devEntry, index, result);
                            }
                        }
                        else if (disc.HmiSoftware != null)
                        {
                            HmiAndDriveExporters.ExportHmiDevice(disc, request, absOut, needRaw, needAi, devEntry, index, result);
                        }
                        else if (disc.Info.Role == "VFD" || disc.DriveContainers.Count > 0)
                        {
                            HmiAndDriveExporters.ExportVfdDevice(disc, request, absOut, devEntry, index, result);
                        }

                        index.Devices.Add(devEntry);
                    }

                    index.Stats.SkippedCount = index.Skipped.Count;

                    string indexPath = Path.Combine(absOut, "index.json");
                    WriteJson(indexPath, index);
                    result.Artifacts.Insert(0, indexPath);

                    result.Data["index"] = index;
                    result.Ok = true;
                    result.ExitCode = 0;
                }
                catch (Exception ex)
                {
                    result.Diagnostics.Add(OpennessExceptionMapper.Map(ex, absProject));
                    result.Ok = false;
                    result.ExitCode = 1;
                }
                finally
                {
                    if (project != null) { try { project.Close(); } catch { } }
                }
            }

            return result;
        }


        private static CompilerSummary MergeCompilerSummary(CompilerSummary target, CompilerSummary part)
        {
            if (part == null) return target;
            if (target == null)
            {
                target = new CompilerSummary { State = "Success" };
            }
            target.ErrorCount += part.ErrorCount;
            target.WarningCount += part.WarningCount;
            target.Messages.AddRange(part.Messages);
            if (part.ErrorCount > 0)
                target.State = "Error";
            else if (part.WarningCount > 0 && target.State != "Error")
                target.State = "Warning";
            return target;
        }

        private static Dictionary<string, object> BuildHardwareExportObject(
            Project project,
            TopologySnapshot snapshot,
            List<DiscoveredDevice> matched)
        {
            var devicesDetailed = new List<Dictionary<string, object>>();
            foreach (var disc in matched)
            {
                var items = new List<Dictionary<string, object>>();
                foreach (DeviceItem item in HardwareExecutor.EnumerateAllDeviceItems(disc.Device))
                {
                    var itemObj = new Dictionary<string, object>
                    {
                        ["name"] = item.Name,
                        ["positionNumber"] = item.PositionNumber,
                        ["typeIdentifier"] = item.TypeIdentifier,
                        ["isPlugged"] = item.IsPlugged
                    };

                    if (item.Addresses != null && item.Addresses.Count > 0)
                    {
                        var addrs = new List<Dictionary<string, object>>();
                        foreach (Address addr in item.Addresses)
                        {
                            addrs.Add(new Dictionary<string, object>
                            {
                                ["ioType"] = addr.IoType.ToString(),
                                ["startAddress"] = addr.StartAddress,
                                ["lengthBits"] = addr.Length
                            });
                        }
                        itemObj["addresses"] = addrs;
                    }

                    items.Add(itemObj);
                }

                devicesDetailed.Add(new Dictionary<string, object>
                {
                    ["name"] = disc.Info.Name,
                    ["group"] = disc.Info.Group,
                    ["role"] = disc.Info.Role,
                    ["typeIdentifier"] = disc.Info.TypeIdentifier,
                    ["ip"] = disc.Info.Ip,
                    ["subnetMask"] = disc.Info.SubnetMask,
                    ["subnet"] = disc.Info.Subnet,
                    ["ioSystem"] = disc.Info.IoSystem,
                    ["ioController"] = disc.Info.IoController,
                    ["items"] = items
                });
            }

            return new Dictionary<string, object>
            {
                ["projectName"] = project.Name,
                ["subnets"] = snapshot.Report.Subnets,
                ["ioSystems"] = snapshot.Report.IoSystems,
                ["devices"] = devicesDetailed
            };
        }

        private static void ExportPlcTags(
            DiscoveredDevice disc,
            string plcRootAbs,
            string plcRootRel,
            bool exportRawXml,
            ExportedDeviceSummary devEntry,
            ExportIndexReport index,
            ToolResult result)
        {
            Directory.CreateDirectory(plcRootAbs);
            var tablesList = new List<Dictionary<string, object>>();

            CollectTagTablesRecursive(
                disc.PlcSoftware.TagTableGroup,
                string.Empty,
                disc.Info.Name,
                plcRootAbs,
                plcRootRel,
                exportRawXml,
                tablesList,
                devEntry,
                index,
                result);

            string jsonPath = Path.Combine(plcRootAbs, "plc-tags.json");
            WriteJson(jsonPath, new Dictionary<string, object>
            {
                ["device"] = disc.Info.Name,
                ["tagTables"] = tablesList
            });
            devEntry.Files.Add($"{plcRootRel}/plc-tags.json");
            result.Artifacts.Add(jsonPath);
        }

        private static void CollectTagTablesRecursive(
            PlcTagTableGroup group,
            string groupPath,
            string deviceName,
            string plcRootAbs,
            string plcRootRel,
            bool exportRawXml,
            List<Dictionary<string, object>> tablesList,
            ExportedDeviceSummary devEntry,
            ExportIndexReport index,
            ToolResult result)
        {
            foreach (PlcTagTable table in group.TagTables)
            {
                var tags = new List<Dictionary<string, object>>();
                foreach (PlcTag tag in table.Tags)
                {
                    var tObj = new Dictionary<string, object>
                    {
                        ["name"] = tag.Name,
                        ["dataType"] = tag.DataTypeName,
                        ["address"] = tag.LogicalAddress
                    };

                    var comment = ReadMultilingualText(tag.Comment);
                    if (comment != null) tObj["comment"] = comment;
                    tags.Add(tObj);
                }

                var constants = new List<Dictionary<string, object>>();
                foreach (PlcUserConstant c in table.UserConstants)
                {
                    constants.Add(new Dictionary<string, object>
                    {
                        ["name"] = c.Name,
                        ["dataType"] = ProjectTopologyService.TryGetAttributeString(c, "DataTypeName"),
                        ["value"] = ProjectTopologyService.TryGetAttributeString(c, "Value")
                    });
                }

                tablesList.Add(new Dictionary<string, object>
                {
                    ["name"] = table.Name,
                    ["group"] = groupPath,
                    ["tags"] = tags,
                    ["constants"] = constants
                });

                index.Stats.ExportedTagTables++;
                index.Stats.ExportedTags += tags.Count;

                if (exportRawXml)
                {
                    try
                    {
                        string relDir = string.IsNullOrEmpty(groupPath) ? "tag-tables" : $"tag-tables/{SanitizeRelPath(groupPath)}";
                        string dirAbs = Path.Combine(plcRootAbs, relDir.Replace('/', Path.DirectorySeparatorChar));
                        Directory.CreateDirectory(dirAbs);

                        string fileName = SanitizeSegment(table.Name) + ".xml";
                        string fileAbs = Path.Combine(dirAbs, fileName);
                        if (File.Exists(fileAbs)) File.Delete(fileAbs);
                        table.Export(new FileInfo(fileAbs), ExportOptions.WithDefaults);

                        devEntry.Files.Add($"{plcRootRel}/{relDir}/{fileName}");
                        result.Artifacts.Add(fileAbs);
                    }
                    catch (Exception ex)
                    {
                        index.Skipped.Add(new ExportSkippedItem
                        {
                            Device = deviceName,
                            Scope = "plc-tags",
                            Item = table.Name,
                            Reason = ex.Message
                        });
                    }
                }
            }

            foreach (PlcTagTableUserGroup sub in group.Groups)
            {
                string next = string.IsNullOrEmpty(groupPath) ? sub.Name : $"{groupPath}/{sub.Name}";
                CollectTagTablesRecursive(sub, next, deviceName, plcRootAbs, plcRootRel, exportRawXml, tablesList, devEntry, index, result);
            }
        }

        private static void ExportPlcTypes(
            DiscoveredDevice disc,
            string plcRootAbs,
            string plcRootRel,
            bool needRaw,
            bool needAi,
            ExportedDeviceSummary devEntry,
            ExportIndexReport index,
            ToolResult result)
        {
            Directory.CreateDirectory(plcRootAbs);
            var aiSummaries = new List<AiBlockSummary>();

            ExportTypesRecursive(
                disc.PlcSoftware.TypeGroup,
                string.Empty,
                disc.Info.Name,
                plcRootAbs,
                plcRootRel,
                needRaw,
                needAi,
                aiSummaries,
                devEntry,
                index,
                result);

            if (needAi)
            {
                string sumPath = Path.Combine(plcRootAbs, "types-summary.json");
                WriteJson(sumPath, new Dictionary<string, object>
                {
                    ["device"] = disc.Info.Name,
                    ["types"] = aiSummaries
                });
                devEntry.Files.Add($"{plcRootRel}/types-summary.json");
                result.Artifacts.Add(sumPath);
            }
        }

        private static void ExportTypesRecursive(
            PlcTypeGroup group,
            string groupPath,
            string deviceName,
            string plcRootAbs,
            string plcRootRel,
            bool needRaw,
            bool needAi,
            List<AiBlockSummary> aiSummaries,
            ExportedDeviceSummary devEntry,
            ExportIndexReport index,
            ToolResult result)
        {
            foreach (PlcType plcType in group.Types)
            {
                string relDir = string.IsNullOrEmpty(groupPath) ? "types" : $"types/{SanitizeRelPath(groupPath)}";
                string fileName = SanitizeSegment(plcType.Name) + ".xml";
                string relXml = $"{plcRootRel}/{relDir}/{fileName}";
                string targetXml = needRaw
                    ? Path.Combine(plcRootAbs, relDir.Replace('/', Path.DirectorySeparatorChar), fileName)
                    : Path.Combine(Path.GetTempPath(), $"tiagen-type-{Guid.NewGuid():N}.xml");

                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(targetXml));
                    if (File.Exists(targetXml)) File.Delete(targetXml);

                    plcType.Export(new FileInfo(targetXml), ExportOptions.WithDefaults);
                    index.Stats.ExportedTypes++;

                    if (needAi)
                    {
                        string xmlContent = File.ReadAllText(targetXml, Encoding.UTF8);
                        aiSummaries.Add(SimaticMlAiSummarizer.SummarizeXml(xmlContent, groupPath, needRaw ? relXml : null));
                    }

                    if (needRaw)
                    {
                        devEntry.Files.Add(relXml);
                        result.Artifacts.Add(targetXml);
                    }
                }
                catch (Exception ex)
                {
                    index.Skipped.Add(new ExportSkippedItem
                    {
                        Device = deviceName,
                        Scope = "plc-types",
                        Item = string.IsNullOrEmpty(groupPath) ? plcType.Name : $"{groupPath}/{plcType.Name}",
                        Reason = ex.Message
                    });
                }
                finally
                {
                    if (!needRaw && File.Exists(targetXml))
                    {
                        try { File.Delete(targetXml); } catch { }
                    }
                }
            }

            foreach (PlcTypeUserGroup sub in group.Groups)
            {
                string next = string.IsNullOrEmpty(groupPath) ? sub.Name : $"{groupPath}/{sub.Name}";
                ExportTypesRecursive(sub, next, deviceName, plcRootAbs, plcRootRel, needRaw, needAi, aiSummaries, devEntry, index, result);
            }
        }

        private static void ExportProgramBlocks(
            DiscoveredDevice disc,
            ExportRequest request,
            string plcRootAbs,
            string plcRootRel,
            bool needRaw,
            bool needAi,
            ExportedDeviceSummary devEntry,
            ExportIndexReport index,
            ToolResult result)
        {
            Directory.CreateDirectory(plcRootAbs);
            var aiSummaries = new List<AiBlockSummary>();

            ExportBlocksRecursive(
                disc.PlcSoftware.BlockGroup,
                string.Empty,
                disc.Info.Name,
                request,
                plcRootAbs,
                plcRootRel,
                needRaw,
                needAi,
                aiSummaries,
                devEntry,
                index,
                result);

            if (request.IncludeSystemBlocks)
            {
                var sysGroups = disc.PlcSoftware.BlockGroup.GetType()
                    .GetProperty("SystemBlockGroups")?.GetValue(disc.PlcSoftware.BlockGroup, null) as IEnumerable;
                if (sysGroups != null)
                {
                    foreach (object sg in sysGroups)
                    {
                        if (sg is PlcBlockGroup pbg)
                        {
                            string sgName = pbg.GetType().GetProperty("Name")?.GetValue(pbg, null)?.ToString() ?? "SystemBlocks";
                            ExportBlocksRecursive(
                                pbg,
                                $"_SystemBlocks/{sgName}",
                                disc.Info.Name,
                                request,
                                plcRootAbs,
                                plcRootRel,
                                needRaw,
                                needAi,
                                aiSummaries,
                                devEntry,
                                index,
                                result);
                        }
                    }
                }
            }

            if (needAi)
            {
                string sumPath = Path.Combine(plcRootAbs, "blocks-summary.json");
                WriteJson(sumPath, new Dictionary<string, object>
                {
                    ["device"] = disc.Info.Name,
                    ["blocks"] = aiSummaries
                });
                devEntry.Files.Add($"{plcRootRel}/blocks-summary.json");
                result.Artifacts.Add(sumPath);
            }
        }

        private static void ExportBlocksRecursive(
            PlcBlockGroup group,
            string groupPath,
            string deviceName,
            ExportRequest request,
            string plcRootAbs,
            string plcRootRel,
            bool needRaw,
            bool needAi,
            List<AiBlockSummary> aiSummaries,
            ExportedDeviceSummary devEntry,
            ExportIndexReport index,
            ToolResult result)
        {
            foreach (PlcBlock block in group.Blocks)
            {
                if (!ExportSelector.MatchesBlock(groupPath, block.Name, request))
                    continue;

                string relDir = string.IsNullOrEmpty(groupPath) ? "blocks" : $"blocks/{SanitizeRelPath(groupPath)}";
                string fileName = SanitizeSegment(block.Name) + ".xml";
                string relXml = $"{plcRootRel}/{relDir}/{fileName}";
                string targetXml = needRaw
                    ? Path.Combine(plcRootAbs, relDir.Replace('/', Path.DirectorySeparatorChar), fileName)
                    : Path.Combine(Path.GetTempPath(), $"tiagen-blk-{Guid.NewGuid():N}.xml");

                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(targetXml));
                    if (File.Exists(targetXml)) File.Delete(targetXml);

                    block.Export(new FileInfo(targetXml), ExportOptions.WithDefaults);
                    index.Stats.ExportedBlocks++;

                    if (needAi)
                    {
                        string xmlContent = File.ReadAllText(targetXml, Encoding.UTF8);
                        aiSummaries.Add(SimaticMlAiSummarizer.SummarizeXml(xmlContent, groupPath, needRaw ? relXml : null));
                    }

                    if (needRaw)
                    {
                        devEntry.Files.Add(relXml);
                        result.Artifacts.Add(targetXml);
                    }
                }
                catch (Exception ex)
                {
                    index.Skipped.Add(new ExportSkippedItem
                    {
                        Device = deviceName,
                        Scope = "program-blocks",
                        Item = string.IsNullOrEmpty(groupPath) ? block.Name : $"{groupPath}/{block.Name}",
                        Reason = ex.Message
                    });
                }
                finally
                {
                    if (!needRaw && File.Exists(targetXml))
                    {
                        try { File.Delete(targetXml); } catch { }
                    }
                }
            }

            foreach (PlcBlockUserGroup sub in group.Groups)
            {
                string next = string.IsNullOrEmpty(groupPath) ? sub.Name : $"{groupPath}/{sub.Name}";
                ExportBlocksRecursive(sub, next, deviceName, request, plcRootAbs, plcRootRel, needRaw, needAi, aiSummaries, devEntry, index, result);
            }
        }

        private static void ExportTechnologyObjects(
            DiscoveredDevice disc,
            string plcRootAbs,
            string plcRootRel,
            bool needRaw,
            bool needAi,
            ExportedDeviceSummary devEntry,
            ExportIndexReport index,
            ToolResult result)
        {
            object toGroup = disc.PlcSoftware.GetType().GetProperty("TechnologicalObjectGroup")?.GetValue(disc.PlcSoftware, null);
            if (toGroup == null) return;

            var aiSummaries = new List<AiBlockSummary>();
            int beforeCount = index.Stats.ExportedTechnologyObjects;

            ExportTechGroupRecursive(
                toGroup,
                string.Empty,
                disc.Info.Name,
                plcRootAbs,
                plcRootRel,
                needRaw,
                needAi,
                aiSummaries,
                devEntry,
                index,
                result);

            if (needAi && index.Stats.ExportedTechnologyObjects > beforeCount)
            {
                Directory.CreateDirectory(plcRootAbs);
                string sumPath = Path.Combine(plcRootAbs, "technology-objects-summary.json");
                WriteJson(sumPath, new Dictionary<string, object>
                {
                    ["device"] = disc.Info.Name,
                    ["technologyObjects"] = aiSummaries
                });
                devEntry.Files.Add($"{plcRootRel}/technology-objects-summary.json");
                result.Artifacts.Add(sumPath);
            }
        }

        private static void ExportTechGroupRecursive(
            object group,
            string groupPath,
            string deviceName,
            string plcRootAbs,
            string plcRootRel,
            bool needRaw,
            bool needAi,
            List<AiBlockSummary> aiSummaries,
            ExportedDeviceSummary devEntry,
            ExportIndexReport index,
            ToolResult result)
        {
            var items = group.GetType().GetProperty("TechnologicalObjects")?.GetValue(group, null) as IEnumerable;
            if (items != null)
            {
                foreach (object to in items)
                {
                    string name = to.GetType().GetProperty("Name")?.GetValue(to, null)?.ToString() ?? "TechObj";
                    string relDir = string.IsNullOrEmpty(groupPath) ? "technology-objects" : $"technology-objects/{SanitizeRelPath(groupPath)}";
                    string fileName = SanitizeSegment(name) + ".xml";
                    string relXml = $"{plcRootRel}/{relDir}/{fileName}";
                    string targetXml = needRaw
                        ? Path.Combine(plcRootAbs, relDir.Replace('/', Path.DirectorySeparatorChar), fileName)
                        : Path.Combine(Path.GetTempPath(), $"tiagen-to-{Guid.NewGuid():N}.xml");

                    try
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(targetXml));
                        if (File.Exists(targetXml)) File.Delete(targetXml);

                        MethodInfo exportMethod = to.GetType().GetMethod("Export", new[] { typeof(FileInfo), typeof(ExportOptions) });
                        if (exportMethod == null)
                            throw new NotSupportedException($"Technology object '{name}' does not support XML Export.");

                        exportMethod.Invoke(to, new object[] { new FileInfo(targetXml), ExportOptions.WithDefaults });
                        index.Stats.ExportedTechnologyObjects++;

                        if (needAi)
                        {
                            string xmlContent = File.ReadAllText(targetXml, Encoding.UTF8);
                            aiSummaries.Add(SimaticMlAiSummarizer.SummarizeXml(xmlContent, groupPath, needRaw ? relXml : null));
                        }

                        if (needRaw)
                        {
                            devEntry.Files.Add(relXml);
                            result.Artifacts.Add(targetXml);
                        }
                    }
                    catch (TargetInvocationException tie)
                    {
                        index.Skipped.Add(new ExportSkippedItem
                        {
                            Device = deviceName,
                            Scope = "technology-objects",
                            Item = string.IsNullOrEmpty(groupPath) ? name : $"{groupPath}/{name}",
                            Reason = tie.InnerException?.Message ?? tie.Message
                        });
                    }
                    catch (Exception ex)
                    {
                        index.Skipped.Add(new ExportSkippedItem
                        {
                            Device = deviceName,
                            Scope = "technology-objects",
                            Item = string.IsNullOrEmpty(groupPath) ? name : $"{groupPath}/{name}",
                            Reason = ex.Message
                        });
                    }
                    finally
                    {
                        if (!needRaw && File.Exists(targetXml))
                        {
                            try { File.Delete(targetXml); } catch { }
                        }
                    }
                }
            }

            var subGroups = group.GetType().GetProperty("Groups")?.GetValue(group, null) as IEnumerable;
            if (subGroups != null)
            {
                foreach (object sub in subGroups)
                {
                    string subName = sub.GetType().GetProperty("Name")?.GetValue(sub, null)?.ToString() ?? "Group";
                    string next = string.IsNullOrEmpty(groupPath) ? subName : $"{groupPath}/{subName}";
                    ExportTechGroupRecursive(sub, next, deviceName, plcRootAbs, plcRootRel, needRaw, needAi, aiSummaries, devEntry, index, result);
                }
            }
        }

        private static Dictionary<string, string> ReadMultilingualText(MultilingualText text)
        {
            if (text == null || text.Items == null) return null;
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (MultilingualTextItem item in text.Items)
            {
                string culture = item.Language?.Culture?.Name;
                if (!string.IsNullOrEmpty(culture) && !string.IsNullOrWhiteSpace(item.Text))
                    dict[culture] = item.Text;
            }
            return dict.Count > 0 ? dict : null;
        }

        private static void WriteJson(string path, object payload)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, JsonConvert.SerializeObject(payload, JsonSettings) + "\n", Utf8NoBom);
        }

        private static string SanitizeRelPath(string slashPath)
        {
            var segs = slashPath.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(SanitizeSegment);
            return string.Join("/", segs);
        }

        private static string SanitizeSegment(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "Unnamed";
            var invalid = Path.GetInvalidFileNameChars();
            var chars = name.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                if (Array.IndexOf(invalid, chars[i]) >= 0)
                    chars[i] = '_';
            }
            return new string(chars);
        }
    }
}
