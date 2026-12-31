using System.Collections.Generic;
using TiaGen.Core.Export;
using Xunit;

namespace TiaGen.Core.Tests
{
    /// <summary>IO systems are told apart by the TIA Portal object, because their names repeat.</summary>
    public sealed class IoSystemRegistryTests
    {
        private const string DefaultName = "PROFINET IO-System";

        private readonly IoSystemRegistry _registry = new IoSystemRegistry();

        [Fact]
        public void Two_IO_Systems_With_The_Same_Name_Keep_Their_Own_Devices()
        {
            DeviceTopologyInfo plc1 = Device("PLC_1");
            DeviceTopologyInfo plc2 = Device("PLC_2");
            DeviceTopologyInfo rio1 = Device("RIO_1");
            DeviceTopologyInfo rio2 = Device("RIO_2");

            _registry.Register(new Proxy(1), DefaultName, "PN/IE_1");
            _registry.Register(new Proxy(2), DefaultName, "PN/IE_1");
            _registry.SetController(new Proxy(1), DefaultName, plc1);
            _registry.SetController(new Proxy(2), DefaultName, plc2);
            _registry.AddIoDevice(new Proxy(1), DefaultName, rio1);
            _registry.AddIoDevice(new Proxy(2), DefaultName, rio2);
            _registry.ResolveControllers();

            List<IoSystemTopologyInfo> systems = _registry.ToSortedList();
            Assert.Equal(2, systems.Count);
            Assert.Equal("PLC_1", systems[0].ControllerDevice);
            Assert.Equal(new[] { "RIO_1" }, systems[0].IoDevices);
            Assert.Equal("PLC_2", systems[1].ControllerDevice);
            Assert.Equal(new[] { "RIO_2" }, systems[1].IoDevices);
            Assert.Equal("PLC_1", rio1.IoController);
            Assert.Equal("PLC_2", rio2.IoController);
        }

        [Fact]
        public void A_Controller_Read_After_Its_Device_Is_Still_Assigned()
        {
            DeviceTopologyInfo rio = Device("RIO_1");
            DeviceTopologyInfo plc = Device("PLC_1");

            _registry.AddIoDevice(new Proxy(1), DefaultName, rio);
            _registry.SetController(new Proxy(1), DefaultName, plc);
            _registry.ResolveControllers();

            Assert.Equal(DefaultName, rio.IoSystem);
            Assert.Equal("PLC_1", rio.IoController);
            Assert.Equal(DefaultName, plc.IoSystem);
            Assert.Null(plc.IoController);
        }

        [Fact]
        public void A_Device_With_Two_Interfaces_Is_Listed_Once()
        {
            DeviceTopologyInfo rio = Device("RIO_1");

            _registry.AddIoDevice(new Proxy(1), DefaultName, rio);
            _registry.AddIoDevice(new Proxy(1), DefaultName, rio);

            Assert.Equal(new[] { "RIO_1" }, Assert.Single(_registry.ToSortedList()).IoDevices);
        }

        [Fact]
        public void The_Subnet_Comes_From_The_First_Registration()
        {
            _registry.Register(new Proxy(1), DefaultName, "PN/IE_1");
            DeviceTopologyInfo plc = Device("PLC_1");
            plc.Subnet = "Other";
            _registry.SetController(new Proxy(1), DefaultName, plc);

            Assert.Equal("PN/IE_1", Assert.Single(_registry.ToSortedList()).Subnet);
        }

        [Fact]
        public void An_IO_System_Without_A_Controller_Is_Listed()
        {
            _registry.AddIoDevice(new Proxy(1), DefaultName, Device("RIO_1"));
            _registry.ResolveControllers();

            Assert.Null(Assert.Single(_registry.ToSortedList()).ControllerDevice);
        }

        private static DeviceTopologyInfo Device(string name) => new DeviceTopologyInfo { Name = name, Subnet = "PN/IE_1" };

        /// <summary>Behaves like an Openness object: a new instance on every access, equal only through Equals().</summary>
        private sealed class Proxy
        {
            private readonly int _id;

            public Proxy(int id) => _id = id;

            public override bool Equals(object obj) => obj is Proxy other && other._id == _id;

            // A different value per instance proves that the registry does not depend on hash codes.
            public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);
        }
    }
}
