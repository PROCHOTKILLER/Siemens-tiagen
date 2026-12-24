using Newtonsoft.Json.Linq;
using TiaGen.Core.Mcp;
using TiaGen.Core.Reporting;
using Xunit;

namespace TiaGen.Core.Tests
{
    public sealed class McpPermissionTests
    {
        [Theory]
        [InlineData("\"allowSafety\":true", "--allow-safety")]
        [InlineData("\"allowProtected\":true", "--allow-protected")]
        [InlineData("\"backup\":false", "--allow-no-backup")]
        public void Dangerous_Arguments_Need_A_Server_Started_For_Them(string argument, string option)
        {
            Assert.Contains(option, Refused(null, argument, "MCP_NOT_PERMITTED"));

            var all = new McpPermissions { AllowSafety = true, AllowProtected = true, AllowNoBackup = true };
            Assert.True(Call(all, argument, out _));
        }

        [Theory]
        [InlineData("\"allowSafety\":true,\"dryRun\":true")]
        [InlineData("\"allowSafety\":false,\"backup\":true")]
        public void Harmless_Calls_Pass(string arguments) => Assert.True(Call(null, arguments, out _));

        [Theory]
        [InlineData("\"dryrun\":true")]
        [InlineData("\"dryRun\":\"true\"")]
        [InlineData("\"timeoutSeconds\":0")]
        [InlineData("\"files\":\"a.scl\"")]
        public void Wrong_Arguments_Never_Reach_The_Tool(string arguments) => Refused(null, arguments, "MCP_INVALID_ARGUMENT");

        [Fact]
        public void Missing_Required_Argument_Is_Refused()
        {
            var server = new McpServer((name, args) => new ToolResult { Command = name, Ok = true });
            Assert.Contains("MCP_INVALID_ARGUMENT", server.HandleJsonRpcMessage(Request("tiagen_apply", "{}")));
        }

        private static string Refused(McpPermissions permissions, string arguments, string code)
        {
            Assert.False(Call(permissions, arguments, out JObject response));
            Assert.True((bool)response["result"]["isError"]);
            string text = (string)response["result"]["content"][0]["text"];
            Assert.Contains(code, text);
            return text;
        }

        /// <returns>True when the tool itself was called.</returns>
        private static bool Call(McpPermissions permissions, string arguments, out JObject response)
        {
            bool called = false;
            var server = new McpServer((name, args) =>
            {
                called = true;
                return new ToolResult { Command = name, Ok = true };
            }, permissions);
            response = JObject.Parse(server.HandleJsonRpcMessage(
                Request("tiagen_apply", "{\"projectPath\":\"A.ap17\"," + arguments + "}")));
            return called;
        }

        private static string Request(string tool, string arguments) =>
            "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"" + tool + "\",\"arguments\":" + arguments + "}}";
    }
}
