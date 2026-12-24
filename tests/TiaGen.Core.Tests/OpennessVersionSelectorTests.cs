using System.Collections.Generic;
using TiaGen.Core.Runtime;
using Xunit;

namespace TiaGen.Core.Tests
{
    public sealed class OpennessVersionSelectorTests
    {
        [Fact]
        public void OpennessVersionSelector_Picks_Lts_V17_PublicApi_Inside_Portal_V18_V19_V20()
        {
            var registryCandidates = new List<OpennessApiCandidate>
            {
                new OpennessApiCandidate { PortalVersionKey = "18.0", PublicApiVersion = "17.0.0.0", PublicApiDirectory = @"C:\Siemens\Portal V18\PublicAPI\V17" },
                new OpennessApiCandidate { PortalVersionKey = "18.0", PublicApiVersion = "18.0.0.0", PublicApiDirectory = @"C:\Siemens\Portal V18\PublicAPI\V18" },
                new OpennessApiCandidate { PortalVersionKey = "19.0", PublicApiVersion = "17.0.0.0", PublicApiDirectory = @"C:\Siemens\Portal V19\PublicAPI\V17" },
                new OpennessApiCandidate { PortalVersionKey = "19.0", PublicApiVersion = "19.0.0.0", PublicApiDirectory = @"C:\Siemens\Portal V19\PublicAPI\V19" },
                new OpennessApiCandidate { PortalVersionKey = "20.0", PublicApiVersion = "17.0.0.0", PublicApiDirectory = @"C:\Siemens\Portal V20\PublicAPI\V17" },
                new OpennessApiCandidate { PortalVersionKey = "20.0", PublicApiVersion = "20.0.0.0", PublicApiDirectory = @"C:\Siemens\Portal V20\PublicAPI\V20" }
            };

            // A V17-compiled binary MUST select PublicAPI\V17 inside Portal V18, V19, and V20 to avoid strong-name FileLoadException
            foreach (int portalMajor in new[] { 18, 19, 20 })
            {
                OpennessResolutionResult res = OpennessVersionSelector.SelectBestCandidate(registryCandidates, portalMajor, compiledApiMajor: 17);
                Assert.NotNull(res);
                Assert.True(res.IsExactAbiMatch);
                Assert.True(res.IsLtsCompatibilityBinding);
                Assert.Equal("17.0.0.0", res.ResolvedPublicApiVersion);
                Assert.EndsWith($@"Portal V{portalMajor}\PublicAPI\V17", res.PublicApiDirectory);
            }

            // A natively V19-compiled binary should select PublicAPI\V19 inside Portal V19
            OpennessResolutionResult native19 = OpennessVersionSelector.SelectBestCandidate(registryCandidates, 19, compiledApiMajor: 19);
            Assert.NotNull(native19);
            Assert.True(native19.IsExactAbiMatch);
            Assert.False(native19.IsLtsCompatibilityBinding);
            Assert.Equal("19.0.0.0", native19.ResolvedPublicApiVersion);

            Assert.Equal(new[] { 18, 19, 20 }, OpennessVersionSelector.GetInstalledSupportedMajors(registryCandidates));
        }

        [Fact]
        public void OpennessVersionSelector_Flags_Abi_Mismatch_When_Lts_Folder_Missing()
        {
            var onlyV20Api = new List<OpennessApiCandidate>
            {
                new OpennessApiCandidate { PortalVersionKey = "20.0", PublicApiVersion = "20.0.0.0", PublicApiDirectory = @"C:\Siemens\Portal V20\PublicAPI\V20" }
            };

            OpennessResolutionResult res = OpennessVersionSelector.SelectBestCandidate(onlyV20Api, targetPortalMajor: 20, compiledApiMajor: 17);
            Assert.NotNull(res);
            Assert.False(res.IsExactAbiMatch);
            Assert.Equal("20.0.0.0", res.ResolvedPublicApiVersion);
        }

        [Fact]
        public void OpennessVersionSelector_Infers_Version_From_ManifestJson_And_Paths()
        {
            Assert.Equal(18, OpennessVersionSelector.InferMajorVersionFromManifestJson("{ \"tia\": { \"majorVersion\": 18 } }"));
            Assert.Equal(19, OpennessVersionSelector.InferMajorVersionFromManifestJson("{ \"tia\": { \"majorVersion\": 19 } }"));
            Assert.Equal(20, OpennessVersionSelector.InferMajorVersionFromManifestJson("{ \"tia\": { \"majorVersion\": 20 } }"));
            Assert.Null(OpennessVersionSelector.InferMajorVersionFromManifestJson("{ \"tia\": { \"majorVersion\": 21 } }"));

            Assert.Equal(18, OpennessVersionSelector.InferMajorVersionFromPath(@"D:\Proj\Line.ap18"));
            Assert.Equal(19, OpennessVersionSelector.InferMajorVersionFromPath(@"D:\Proj\Line.zap19"));
            Assert.Equal(20, OpennessVersionSelector.InferMajorVersionFromPath(@"D:\Lib\Std.al20"));
            Assert.Null(OpennessVersionSelector.InferMajorVersionFromPath(@"D:\Proj\Line.ap21"));
        }
    }
}
