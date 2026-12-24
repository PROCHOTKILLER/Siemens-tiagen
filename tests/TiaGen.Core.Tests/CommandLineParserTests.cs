using System;
using System.Collections.Generic;
using TiaGen.Core.CommandLine;
using TiaGen.Core.Export;
using Xunit;

namespace TiaGen.Core.Tests
{
    public sealed class CommandLineParserTests
    {
        [Fact]
        public void Apply_Command_Reads_Switches_Values_And_Repeated_Options()
        {
            ParsedCommand command = Parse("apply", "C:\\My Project\\A.ap17", "--file", "a.scl", "--file", "b.scl", "--dry-run", "--timeout", "600");

            Assert.Equal("apply", command.Name);
            Assert.Equal("C:\\My Project\\A.ap17", command.Positional(0));
            Assert.Equal(new[] { "a.scl", "b.scl" }, command.GetAll("--file"));
            Assert.True(command.Has("--dry-run"));
            Assert.False(command.Has("--no-save"));
            Assert.Equal(600, command.GetInt32("--timeout", 1, 86400));
            Assert.Null(command.Get("--patch"));
        }

        [Fact]
        public void Two_Word_Commands_And_Aliases_Are_Recognized()
        {
            ParsedCommand command = Parse("cax", "export", "A.ap17", "--out", "a.aml");

            Assert.Equal("cax export", command.Name);
            Assert.Equal("a.aml", command.Get("-o"));
        }

        [Theory]
        [InlineData("Unknown option '--dry-rn' for command 'apply', did you mean '--dry-run'?", "apply", "A.ap17", "--dry-rn")]
        [InlineData("Option '--patch' needs a value.", "apply", "A.ap17", "--patch", "--dry-run")]
        [InlineData("Option '--patch' needs a value.", "apply", "A.ap17", "--patch")]
        [InlineData("Option '--patch' is given more than once.", "apply", "A.ap17", "--patch", "a.json", "--patch", "b.json")]
        [InlineData("Missing argument.", "apply", "--dry-run")]
        [InlineData("Unexpected argument", "verify", "A.ap17", "B.ap17")]
        [InlineData("Command 'cax' needs a subcommand: cax export, cax import.", "cax", "A.ap17")]
        [InlineData("did you mean 'export'?", "exprt", "A.ap17")]
        public void Mistakes_Stop_The_Command(string expected, params string[] args)
        {
            Assert.Contains(expected, Assert.Throws<CommandLineException>(() => Parse(args)).Message);
        }

        [Theory]
        [InlineData("0")]
        [InlineData("ten")]
        [InlineData("99999999999")]
        public void Numbers_Out_Of_Range_Are_Rejected(string value)
        {
            ParsedCommand command = Parse("apply", "A.ap17", "--timeout", value);
            Assert.Throws<CommandLineException>(() => command.GetInt32("--timeout", 1, 86400));
        }

        [Fact]
        public void Choices_Accept_Names_Only()
        {
            Assert.Equal(ExportFormat.Both, Parse("export", "A.ap17", "--format", "both").GetChoice("--format", ExportFormat.Ai));
            Assert.Equal(ExportFormat.Ai, Parse("export", "A.ap17").GetChoice("--format", ExportFormat.Ai));
            Assert.Throws<CommandLineException>(() => Parse("export", "A.ap17", "--format", "1").GetChoice("--format", ExportFormat.Ai));
        }

        [Fact]
        public void Reading_An_Undeclared_Option_Is_A_Programming_Error()
        {
            Assert.Throws<InvalidOperationException>(() => Parse("verify", "A.ap17").Has("--dry-run"));
        }

        [Fact]
        public void Help_Names_Every_Command_And_Option()
        {
            string help = HelpText.Render("9.9.9");

            Assert.Contains("9.9.9", help);
            foreach (CommandSpec command in CommandCatalog.Commands)
            {
                Assert.Contains($"tiagen {command.Name}", help);
                foreach (string option in new[] { "--dry-run", "--backup", "--allow-safety", "--exit-code" })
                {
                    if (command.FindOption(option) != null) Assert.Contains(option, command.Usage);
                }
            }
        }

        [Fact]
        public void Every_Export_Scope_Is_A_Command_Line_Option()
        {
            CommandSpec export = Assert.Single(CommandCatalog.Commands, c => c.Name == "export");
            Assert.All(ExportScopes.Names, scope => Assert.NotNull(export.FindOption("--" + scope)));
        }

        [Fact]
        public void Export_Scopes_Switch_On_What_They_Name()
        {
            var request = new ExportRequest();
            ExportScopes.Enable(request, new List<string> { "plc-tags", "HMI-ALL" });

            Assert.True(request.ExportPlcTags);
            Assert.True(request.ExportHmiScreens && request.ExportHmiAlarms);
            Assert.False(request.AllScopes);
            Assert.False(request.ExportProgramBlocks);
            Assert.Throws<ArgumentException>(() => ExportScopes.Enable(request, new[] { "plc-tag" }));
        }

        private static ParsedCommand Parse(params string[] args) => CommandLineParser.Parse(args, CommandCatalog.Commands);
    }
}
