using System;
using System.Collections.Generic;
using System.Linq;

namespace TiaGen.Core.Export
{
    /// <summary>Collects the IO systems of a project together with their controller and IO devices.</summary>
    /// <remarks>
    /// [INTENT AND RATIONALE] The name does not identify an IO system: TIA Portal calls the first one of every controller
    /// "PROFINET IO-System". The key is therefore the TIA Portal object. Openness returns a new proxy on each access and
    /// documents only Equals() for comparing them, so the search does not rely on GetHashCode().
    /// </remarks>
    public sealed class IoSystemRegistry
    {
        private readonly List<KeyValuePair<object, IoSystemTopologyInfo>> _systems = new List<KeyValuePair<object, IoSystemTopologyInfo>>();
        private readonly Dictionary<DeviceTopologyInfo, IoSystemTopologyInfo> _systemOfDevice =
            new Dictionary<DeviceTopologyInfo, IoSystemTopologyInfo>();

        /// <param name="ioSystem">The TIA Portal object.</param>
        /// <param name="name">Name for the report.</param>
        /// <param name="subnet">Used only when the IO system is not known yet.</param>
        public IoSystemTopologyInfo Register(object ioSystem, string name, string subnet)
        {
            if (ioSystem == null) throw new ArgumentNullException(nameof(ioSystem));

            foreach (KeyValuePair<object, IoSystemTopologyInfo> known in _systems)
            {
                if (known.Key.Equals(ioSystem)) return known.Value;
            }

            var info = new IoSystemTopologyInfo { Name = name, Subnet = subnet };
            _systems.Add(new KeyValuePair<object, IoSystemTopologyInfo>(ioSystem, info));
            return info;
        }

        public void SetController(object ioSystem, string name, DeviceTopologyInfo device)
        {
            Assign(ioSystem, name, device).ControllerDevice = device.Name;
        }

        public void AddIoDevice(object ioSystem, string name, DeviceTopologyInfo device)
        {
            IoSystemTopologyInfo info = Assign(ioSystem, name, device);
            if (!info.IoDevices.Contains(device.Name, StringComparer.OrdinalIgnoreCase))
                info.IoDevices.Add(device.Name);
        }

        /// <summary>Writes the controller name to every IO device. Call it after all devices have been read.</summary>
        public void ResolveControllers()
        {
            foreach (KeyValuePair<DeviceTopologyInfo, IoSystemTopologyInfo> entry in _systemOfDevice)
            {
                if (!string.Equals(entry.Value.ControllerDevice, entry.Key.Name, StringComparison.OrdinalIgnoreCase))
                    entry.Key.IoController = entry.Value.ControllerDevice;
            }
        }

        public List<IoSystemTopologyInfo> ToSortedList()
        {
            return _systems.Select(entry => entry.Value)
                .OrderBy(info => info.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(info => info.ControllerDevice, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private IoSystemTopologyInfo Assign(object ioSystem, string name, DeviceTopologyInfo device)
        {
            if (device == null) throw new ArgumentNullException(nameof(device));

            IoSystemTopologyInfo info = Register(ioSystem, name, device.Subnet);
            device.IoSystem = info.Name;
            _systemOfDevice[device] = info;
            return info;
        }
    }
}
