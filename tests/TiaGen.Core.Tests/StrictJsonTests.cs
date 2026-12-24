using System.IO;
using TiaGen.Core.Json;
using TiaGen.Core.Lad;
using TiaGen.Core.Manifest;
using TiaGen.Core.Reporting;
using Xunit;

namespace TiaGen.Core.Tests
{
    public sealed class StrictJsonTests
    {
        [Fact]
        public void Unknown_Field_Is_Reported_With_Path_Line_And_Suggestion()
        {
            string message = Rejected<ProjectManifest>(
                "{ \"project\": { \"name\": \"A\", \"targetDirectory\": \"out\" },\n  \"plc\": { \"complie\": false } }");

            Assert.Contains("'m.json'", message);
            Assert.Contains("unknown field 'plc.complie' (line 2), did you mean 'compile'?", message);
        }

        [Fact]
        public void All_Unknown_Fields_Are_Reported_At_Once()
        {
            string message = Rejected<ProjectManifest>("{ \"foo\": 1, \"plcs\": [ { \"zzzzz\": 1 } ] }");

            Assert.Contains("2 invalid field(s)", message);
            Assert.Contains("'foo'", message);
            Assert.Contains("'plcs[0].zzzzz'", message);
        }

        [Theory]
        [InlineData("{ \"name\": \"A\", \"name\": \"B\" }", "is not valid JSON")]
        [InlineData("{ \"name\": \"A\", \"Name\": \"B\" }", "is given more than once")]
        [InlineData("{ \"name\": ", "is not valid JSON")]
        [InlineData("{ \"name\": \"A\" } { }", "is not valid JSON")]
        [InlineData("{ \"name\": \"A\", \"networks\": [ { }, null ] }", "list item 'networks[1]' (line 1) is null")]
        [InlineData("null", "is empty")]
        [InlineData("", "is not valid JSON")]
        public void Ambiguous_Or_Broken_Documents_Are_Rejected(string json, string expected)
        {
            Assert.Contains(expected, Rejected<LadBlockSpec>(json));
        }

        [Fact]
        public void Dollar_Fields_Comments_And_Culture_Keys_Are_Allowed()
        {
            var spec = StrictJson.Deserialize<LadBlockSpec>(
                "{ \"$schema\": \"x\", /* note */ \"name\": \"FB_A\", \"title\": { \"pl-PL\": \"Silnik\" } }", "a.lad.json");

            Assert.Equal("FB_A", spec.Name);
            Assert.Equal("Silnik", spec.Title["pl-PL"]);
        }

        [Fact]
        public void Null_Means_The_Same_As_A_Missing_Field()
        {
            var spec = StrictJson.Deserialize<LadBlockSpec>("{ \"name\": \"FB_A\", \"networks\": null }", "a.lad.json");

            Assert.Empty(spec.Networks);
        }

        [Fact]
        public void Values_Keep_Their_Written_Form()
        {
            var node = StrictJson.Deserialize<LadOutputNode>(
                "{ \"op\": \"move\", \"from\": 100.0, \"to\": \"2026-12-24T10:00:00Z\" }", "a.lad.json");

            Assert.Equal("100.0", node.From);
            Assert.Equal("2026-12-24T10:00:00Z", node.To);
        }

        [Fact]
        public void Reports_Mask_Passwords_But_Keep_Missing_Ones_Visible()
        {
            var security = new DeviceSecuritySpec { FullAccessPassword = "S3cret!", ReadAccessPassword = "" };
            var result = new ToolResult { Command = "plan", Ok = true };
            result.Data["security"] = security;

            string json = result.ToJson(indented: false);

            Assert.DoesNotContain("S3cret!", json);
            Assert.Contains("\"FullAccessPassword\":\"***\"", json);
            Assert.Contains("\"ReadAccessPassword\":\"\"", json);
            Assert.Equal("S3cret!", security.FullAccessPassword);
        }

        private static string Rejected<T>(string json) where T : class =>
            Assert.Throws<InvalidDataException>(() => StrictJson.Deserialize<T>(json, "m.json")).Message;
    }
}
