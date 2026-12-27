using Xunit;

namespace TiaGen.Core.Tests
{
    /// <summary>Serial collection: these tests change the UI culture of the whole process.</summary>
    [CollectionDefinition(Name, DisableParallelization = true)]
    public sealed class UiCultureSerialGroup
    {
        public const string Name = "UiCulture";
    }
}
