using System;
using System.Collections.Generic;
using System.Linq;
using Siemens.Engineering;
using Siemens.Engineering.HW;
using TiaGen.Core.Localization;
using TiaGen.Core.Reporting;
using TiaGen.Core.Resources;
using TiaGen.Openness.Inspection;

namespace TiaGen.Openness.Executors
{
    /// <summary>Finds devices anywhere in the project tree, including device folders and ungrouped devices.</summary>
    public static class DeviceFinder
    {
        /// <returns>The device, or null when the project has none with this name.</returns>
        public static Device Find(Project project, string name)
        {
            if (project == null || string.IsNullOrWhiteSpace(name)) return null;

            List<Device> all = ProjectTopologyService.EnumerateAllDevices(project).Select(d => d.Device).ToList();
            return all.FirstOrDefault(d => string.Equals(d.Name, name, StringComparison.Ordinal))
                ?? all.FirstOrDefault(d => string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>The named device, or the only device with the wanted software when no name is given.</summary>
        /// <param name="kind">"PLC" or "HMI", used in messages.</param>
        public static Device ResolveTarget(Project project, string requestedName, string kind, Func<Device, bool> hasSoftware)
        {
            if (!string.IsNullOrWhiteSpace(requestedName))
            {
                return Find(project, requestedName)
                    ?? throw new ToolException("TARGET_DEVICE_NOT_FOUND", TextFormat.Format(OpennessText.Device_TargetNotFound, kind, requestedName, project.Name));
            }

            List<Device> candidates = ProjectTopologyService.EnumerateAllDevices(project)
                .Select(d => d.Device)
                .GroupBy(d => d.Name, StringComparer.Ordinal)
                .Select(g => g.First())
                .Where(hasSoftware)
                .ToList();

            if (candidates.Count == 1) return candidates[0];
            if (candidates.Count == 0)
                throw new ToolException("TARGET_DEVICE_NOT_FOUND", TextFormat.Format(OpennessText.Device_NoneFound, kind, project.Name));

            throw new ToolException("TARGET_DEVICE_AMBIGUOUS",
                TextFormat.Format(OpennessText.Device_Multiple, project.Name, kind, string.Join(", ", candidates.Select(d => d.Name))));
        }
    }
}
