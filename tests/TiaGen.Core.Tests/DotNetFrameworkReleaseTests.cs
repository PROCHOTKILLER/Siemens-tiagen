using TiaGen.Core.Runtime;
using Xunit;

namespace TiaGen.Core.Tests
{
    public sealed class DotNetFrameworkReleaseTests
    {
        [Theory]
        [InlineData(null, "older than 4.5", false)]
        [InlineData(378389, "4.5", false)]
        [InlineData(394802, "4.6.2", false)]
        [InlineData(461814, "4.7.2", false)]
        [InlineData(528039, "4.7.2", false)]
        [InlineData(528040, "4.8", true)]
        [InlineData(528049, "4.8", true)]
        [InlineData(533325, "4.8.1", true)]
        public void Release_number_gives_the_version_and_whether_tiagen_supports_it(int? release, string version, bool supported)
        {
            Assert.Equal(version, DotNetFrameworkRelease.Describe(release));
            Assert.Equal(supported, DotNetFrameworkRelease.IsSupported(release));
        }
    }
}
