using System;

namespace TiaGen.Core.CommandLine
{
    /// <summary>The command line was not understood. Nothing has been executed.</summary>
    public sealed class CommandLineException : Exception
    {
        public CommandLineException(string message) : base(message)
        {
        }
    }
}
