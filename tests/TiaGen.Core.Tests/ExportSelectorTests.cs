using TiaGen.Core.Export;
using Xunit;

namespace TiaGen.Core.Tests
{
    public sealed class ExportSelectorTests
    {
        [Fact]
        public void Selector_Filters_Devices_By_Role_Group_Prefix_And_Wildcard()
        {
            var plc1 = new DeviceTopologyInfo { Name = "PLC_Line1", Group = "01_Packaging", Role = "PLC" };
            var vfd1 = new DeviceTopologyInfo { Name = "VFD_Conv1", Group = "01_Packaging/Drives", Role = "VFD" };
            var hmi1 = new DeviceTopologyInfo { Name = "HMI_Op1", Group = "01_Packaging", Role = "HMI" };
            var plc2 = new DeviceTopologyInfo { Name = "PLC_Line2", Group = "02_Palletizer", Role = "PLC" };

            var req = new ExportRequest
            {
                GroupPatterns = { "01_Packaging" },
                Roles = { "PLC", "VFD" }
            };

            Assert.True(ExportSelector.MatchesDevice(plc1, req));
            Assert.True(ExportSelector.MatchesDevice(vfd1, req));
            Assert.False(ExportSelector.MatchesDevice(hmi1, req));
            Assert.False(ExportSelector.MatchesDevice(plc2, req));

            var wildcardReq = new ExportRequest
            {
                DevicePatterns = ExportSelector.SplitPatterns(new[] { "PLC_Line*, HMI_*" })
            };
            Assert.True(ExportSelector.MatchesDevice(plc1, wildcardReq));
            Assert.True(ExportSelector.MatchesDevice(hmi1, wildcardReq));
            Assert.True(ExportSelector.MatchesDevice(plc2, wildcardReq));
            Assert.False(ExportSelector.MatchesDevice(vfd1, wildcardReq));
        }

        [Fact]
        public void Selector_Filters_Blocks_By_BlockGroup_Prefix_And_Block_Wildcard()
        {
            var req = new ExportRequest
            {
                BlockGroupPatterns = { "02_Equipment" },
                BlockPatterns = { "FB_*" }
            };

            Assert.True(ExportSelector.MatchesBlock("02_Equipment/Motors", "FB_MotorCtrl", req));
            Assert.True(ExportSelector.MatchesBlock("02_Equipment", "FB_ValveCtrl", req));
            Assert.False(ExportSelector.MatchesBlock("02_Equipment/Motors", "DB_PumpFeedA", req));
            Assert.False(ExportSelector.MatchesBlock("03_Process", "FB_BatchSequencer", req));
        }

        [Fact]
        public void NormalizeScopes_Defaults_To_All_When_No_Scope_Flag_Specified()
        {
            var req = new ExportRequest();
            ExportSelector.NormalizeScopes(req);

            Assert.True(req.ExportHardware);
            Assert.True(req.ExportPlcTags);
            Assert.True(req.ExportPlcTypes);
            Assert.True(req.ExportProgramBlocks);
            Assert.True(req.ExportTechnologyObjects);
            Assert.True(req.ExportGraphics);
            Assert.Equal(13, ExportSelector.GetActiveScopeNames(req).Count);
        }

        [Fact]
        public void NormalizeScopes_Preserves_Explicit_Subset()
        {
            var req = new ExportRequest { ExportHardware = true, ExportPlcTags = true };
            ExportSelector.NormalizeScopes(req);

            Assert.True(req.ExportHardware);
            Assert.True(req.ExportPlcTags);
            Assert.False(req.ExportPlcTypes);
            Assert.False(req.ExportProgramBlocks);
            Assert.False(req.ExportTechnologyObjects);
        }

        [Fact]
        public void ExportSelector_Keeps_Cax_OptIn_And_Allows_Standalone_Cax_Scope()
        {
            var allReq = new ExportRequest { AllScopes = true };
            ExportSelector.NormalizeScopes(allReq);
            Assert.False(allReq.ExportCax);
            Assert.True(allReq.ExportHmiAlarms);

            var caxOnly = new ExportRequest { ExportCax = true };
            ExportSelector.NormalizeScopes(caxOnly);
            Assert.True(caxOnly.ExportCax);
            Assert.False(caxOnly.ExportProgramBlocks);
            Assert.Equal(new[] { "cax" }, ExportSelector.GetActiveScopeNames(caxOnly));
        }
    }
}
