using System.Collections.Generic;

namespace TiaGen.Core.Apply
{
    /// <summary>Blocks (including Technology Objects) and PLC data types defined by one source file.</summary>
    public sealed class SourceNames
    {
        public SourceNames(IReadOnlyList<string> blocks, IReadOnlyList<string> types)
        {
            Blocks = blocks;
            Types = types;
        }

        public IReadOnlyList<string> Blocks { get; }
        public IReadOnlyList<string> Types { get; }
    }
}
