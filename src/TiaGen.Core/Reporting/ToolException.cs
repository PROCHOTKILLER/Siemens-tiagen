using System;

namespace TiaGen.Core.Reporting
{
    /// <summary>A refusal or failure with a stable diagnostic code that the user can act on.</summary>
    public sealed class ToolException : Exception
    {
        public ToolException(string code, string message, string path = null, Exception inner = null)
            : base(message, inner)
        {
            Code = code;
            Path = path;
        }

        public string Code { get; }
        public string Path { get; }
    }
}
