using System;
using System.Collections.Generic;
using System.IO;
using Siemens.Engineering.HW;
using Siemens.Engineering.MC.Drives;
using Siemens.Engineering.MC.Drives.DFI;
using TiaGen.Core.Export;
using TiaGen.Core.Reporting;
using TiaGen.Openness.Inspection;
using static TiaGen.Openness.Export.ExportHelpers;

namespace TiaGen.Openness.Export
{
    /// <summary>VFD / SINAMICS Startdrive exporter (DriveObjectContainer).</summary>
    internal static class DriveExporter
    {
        // Curated commissioning parameters always highlighted in drive summary (SINAMICS G120/G120C/S120)
        private static readonly HashSet<int> KeyDriveParameterNumbers = new HashSet<int>
        {
            10, 100, 300, 304, 305, 307, 308, 310, 311, 340,
            640, 700, 922, 1000, 1080, 1082, 1120, 1121, 1135, 1300,
            2000, 2001, 2002, 2003, 2051, 2079, 2080, 2090, 8921, 8922, 8923, 8924, 8925
        };

        public static void ExportVfdDevice(
            DiscoveredDevice disc,
            ExportRequest request,
            string absOut,
            ExportedDeviceSummary devEntry,
            ExportIndexReport index,
            ToolResult result)
        {
            if (!request.ExportDriveParams) return;

            string devSafe = SanitizeSegment(disc.Info.Name);
            string drvRootRel = $"drives/{devSafe}";
            string drvRootAbs = Path.Combine(absOut, "drives", devSafe);
            Directory.CreateDirectory(drvRootAbs);

            var driveObjectsOut = new List<Dictionary<string, object>>();
            int doIndex = 1;

            foreach (DriveObjectContainer container in disc.DriveContainers)
            {
                string ownerName = (container.Parent as DeviceItem)?.Name ?? disc.Info.Name;
                foreach (DriveObject drv in container.DriveObjects)
                {
                    string drvName = ProjectTopologyService.ResolveDriveObjectName(drv, ownerName, doIndex++);
                    index.Stats.ExportedDriveObjects++;

                    var telegramsOut = new List<Dictionary<string, object>>();
                    try
                    {
                        foreach (Telegram tg in drv.Telegrams)
                        {
                            var addrsOut = new List<Dictionary<string, object>>();
                            if (tg.Addresses != null)
                            {
                                foreach (Address addr in tg.Addresses)
                                {
                                    addrsOut.Add(new Dictionary<string, object>
                                    {
                                        ["ioType"] = addr.IoType.ToString(),
                                        ["startAddress"] = addr.StartAddress,
                                        ["lengthBits"] = addr.Length
                                    });
                                }
                            }

                            telegramsOut.Add(new Dictionary<string, object>
                            {
                                ["telegramNumber"] = tg.TelegramNumber,
                                ["type"] = tg.Type.ToString(),
                                ["pkw"] = tg.PKW,
                                ["addresses"] = addrsOut
                            });
                        }
                    }
                    catch (Exception tgEx)
                    {
                        index.Skipped.Add(new ExportSkippedItem
                        {
                            Device = disc.Info.Name,
                            Scope = "drive-params",
                            Item = $"{drvName}/Telegrams",
                            Reason = tgEx.Message
                        });
                    }

                    string driveObjType = null;
                    try
                    {
                        DriveFunctionInterface dfi = drv.GetService<DriveFunctionInterface>();
                        driveObjType = dfi?.DriveObjectFunctions?.DriveObjectTypeHandler?.CurrentDriveObjectType?.Name;
                    }
                    catch { }

                    var keyParams = new List<Dictionary<string, object>>();
                    var allParams = new List<Dictionary<string, object>>();

                    try
                    {
                        foreach (DriveParameter p in drv.Parameters)
                        {
                            string pName = null;
                            int pNumber = 0;
                            try
                            {
                                pName = p.Name;
                                pNumber = p.Number;
                            }
                            catch { continue; }

                            bool isReadOnly = !string.IsNullOrEmpty(pName) &&
                                              pName.StartsWith("r", StringComparison.OrdinalIgnoreCase);

                            if (isReadOnly && !request.IncludeReadOnlyDriveParams)
                                continue;

                            object rawVal = null;
                            string unit = null;
                            string text = null;
                            try { rawVal = SanitizeDriveValue(p.Value); } catch { }
                            try { unit = p.Unit; } catch { }
                            try { text = p.ParameterText; } catch { }

                            var pEntry = new Dictionary<string, object>
                            {
                                ["name"] = pName,
                                ["number"] = pNumber,
                                ["value"] = rawVal
                            };
                            if (!string.IsNullOrWhiteSpace(unit)) pEntry["unit"] = unit;
                            if (!string.IsNullOrWhiteSpace(text)) pEntry["text"] = text;

                            allParams.Add(pEntry);
                            index.Stats.ExportedDriveParameters++;

                            if (KeyDriveParameterNumbers.Contains(pNumber))
                                keyParams.Add(pEntry);
                        }
                    }
                    catch (Exception pEx)
                    {
                        index.Skipped.Add(new ExportSkippedItem
                        {
                            Device = disc.Info.Name,
                            Scope = "drive-params",
                            Item = $"{drvName}/Parameters",
                            Reason = pEx.Message
                        });
                    }

                    driveObjectsOut.Add(new Dictionary<string, object>
                    {
                        ["name"] = drvName,
                        ["driveObjectType"] = driveObjType,
                        ["telegrams"] = telegramsOut,
                        ["keyParameters"] = keyParams,
                        ["parametersCount"] = allParams.Count,
                        ["parameters"] = allParams
                    });
                }
            }

            if (driveObjectsOut.Count == 0)
            {
                devEntry.Notes.Add($"No Startdrive DriveObjectContainer found on '{disc.Info.Name}'; exported hardware/IO topology metadata only (GSD/GSDML device).");
            }

            string driveFile = Path.Combine(drvRootAbs, "drive-params.json");
            WriteJson(driveFile, new Dictionary<string, object>
            {
                ["device"] = disc.Info.Name,
                ["typeIdentifier"] = disc.Info.TypeIdentifier,
                ["ip"] = disc.Info.Ip,
                ["ioSystem"] = disc.Info.IoSystem,
                ["ioController"] = disc.Info.IoController,
                ["ioAddresses"] = disc.Info.IoAddresses,
                ["driveObjects"] = driveObjectsOut
            });

            devEntry.Files.Add($"{drvRootRel}/drive-params.json");
            result.Artifacts.Add(driveFile);
        }
    }
}
