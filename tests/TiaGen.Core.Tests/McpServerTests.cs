using System.IO;
using System.Text;
using TiaGen.Core.Mcp;
using TiaGen.Core.Reporting;
using TiaGen.Core.Runtime;
using TiaGen.Core.Schema;
using Xunit;

namespace TiaGen.Core.Tests
{
    public sealed class McpServerTests
    {
        [Fact]
        public void McpServer_Handles_Initialize_Ping_ToolsList_And_ToolCall()
        {
            var server = new McpServer((name, args) =>
            {
                if (name == "tiagen_capabilities")
                {
                    return new ToolResult
                    {
                        Command = "capabilities",
                        Ok = true,
                        ExitCode = 0,
                        Data = CapabilitiesProvider.GetCapabilities()
                    };
                }
                return null;
            });

            string initResp = server.HandleJsonRpcMessage("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{}}");
            Assert.Contains("\"protocolVersion\":\"2024-11-05\"", initResp);
            Assert.Contains("\"name\":\"tiagen\"", initResp);
            Assert.Contains($"\"version\":\"{ToolVersion.Current}\"", initResp);

            Assert.Null(server.HandleJsonRpcMessage("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}"));

            string pingResp = server.HandleJsonRpcMessage("{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"ping\"}");
            Assert.Contains("\"id\":2", pingResp);
            Assert.Contains("\"result\":{}", pingResp);

            string listResp = server.HandleJsonRpcMessage("{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"tools/list\"}");
            Assert.Contains("tiagen_apply", listResp);
            Assert.Contains("tiagen_diff", listResp);
            Assert.Contains("tiagen_export", listResp);
            Assert.Equal(10, server.Tools.Count);

            string callResp = server.HandleJsonRpcMessage("{\"jsonrpc\":\"2.0\",\"id\":4,\"method\":\"tools/call\",\"params\":{\"name\":\"tiagen_capabilities\",\"arguments\":{}}}");
            Assert.Contains("\"isError\":false", callResp);
            Assert.Contains(ToolVersion.Current, callResp);

            string unknownResp = server.HandleJsonRpcMessage("{\"jsonrpc\":\"2.0\",\"id\":5,\"method\":\"tools/call\",\"params\":{\"name\":\"tiagen_bogus\",\"arguments\":{}}}");
            Assert.Contains("-32601", unknownResp);
        }

        [Fact]
        public void McpServer_StdioLoop_Supports_Newline_And_ContentLength_Framing()
        {
            var server = new McpServer((name, args) => new ToolResult { Command = name, Ok = true });

            string plain = Exchange(server, "{\"jsonrpc\":\"2.0\",\"id\":10,\"method\":\"ping\"}\n");
            Assert.Contains("\"id\":10", plain);
            Assert.DoesNotContain("Content-Length:", plain);

            string framed = Exchange(server, Frame("{\"jsonrpc\":\"2.0\",\"id\":11,\"method\":\"ping\"}"));
            Assert.Contains("Content-Length:", framed);
            Assert.Contains("\"id\":11", framed);
        }

        [Fact]
        public void ContentLength_Counts_Bytes_Not_Characters()
        {
            var server = new McpServer((name, args) => new ToolResult { Command = name, Ok = true });

            // The second frame is only found when the first body was read by its length in bytes.
            string output = Exchange(server,
                Frame("{\"jsonrpc\":\"2.0\",\"id\":\"gęś\",\"method\":\"ping\"}") +
                Frame("{\"jsonrpc\":\"2.0\",\"id\":12,\"method\":\"ping\"}"));

            Assert.Contains("gęś", output);
            Assert.Contains("\"id\":12", output);
        }

        [Fact]
        public void Malformed_Message_Is_Answered_And_The_Loop_Continues()
        {
            var server = new McpServer((name, args) => new ToolResult { Command = name, Ok = true });

            string output = Exchange(server,
                "{\"jsonrpc\":\"2.0\",\"id\":20,\"method\":{\"x\":1}}\n" +
                "{not json\n" +
                "{\"jsonrpc\":\"2.0\",\"id\":21,\"method\":\"ping\"}\n");

            Assert.Contains("\"error\"", output);
            Assert.Contains("\"id\":21", output);
        }

        private static string Frame(string body)
        {
            return $"Content-Length: {Encoding.UTF8.GetByteCount(body)}\r\n\r\n{body}";
        }

        private static string Exchange(McpServer server, string input)
        {
            using var source = new MemoryStream(Encoding.UTF8.GetBytes(input));
            using var target = new MemoryStream();
            server.RunStdioLoop(source, target);
            return Encoding.UTF8.GetString(target.ToArray());
        }
    }
}
