namespace TiaGen.Core.Mcp
{
    /// <summary>One message read from the client, or the reason why it could not be read.</summary>
    internal sealed class McpMessage
    {
        public string Text { get; set; }

        public string Error { get; set; }

        /// <summary>The next message cannot be located any more, so the session has to end.</summary>
        public bool IsFatal { get; set; }

        public bool UsesContentLength { get; set; }
    }
}
