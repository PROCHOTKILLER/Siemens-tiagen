using System;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;
using TiaGen.Core.CommandLine;
using TiaGen.Core.Localization;
using TiaGen.Core.Reporting;
using TiaGen.Core.Resources;
using Xunit;

namespace TiaGen.Core.Tests
{
    [Collection(UiCultureSerialGroup.Name)]
    public sealed class LocalizationTests
    {
        [Theory]
        [InlineData("de-DE", "de")]
        [InlineData("de-AT", "de")]
        [InlineData("pl-PL", "pl")]
        [InlineData("en-US", "en")]
        [InlineData("fr-FR", "en")]
        [InlineData("", "en")]
        public void System_Language_Is_Used_When_Nothing_Else_Is_Given(string systemCulture, string expected)
        {
            Assert.Equal(expected, UiLanguage.Resolve(null, null, CultureInfo.GetCultureInfo(systemCulture)));
        }

        [Theory]
        [InlineData(null, "pl", "pl")]
        [InlineData("de", "pl", "de")]
        [InlineData("DE", null, "de")]
        [InlineData(" pl ", null, "pl")]
        [InlineData(null, "fr", "de")]
        public void Option_Beats_Environment_And_Environment_Beats_System(string requested, string environment, string expected)
        {
            Assert.Equal(expected, UiLanguage.Resolve(requested, environment, CultureInfo.GetCultureInfo("de-DE")));
        }

        [Theory]
        [InlineData("xx")]
        [InlineData("de-DE")]
        [InlineData("")]
        public void Unsupported_Option_Value_Is_Rejected_In_English(string requested)
        {
            WithLanguage("pl", () =>
            {
                var ex = Assert.Throws<UnsupportedLanguageException>(
                    () => UiLanguage.Resolve(requested, null, CultureInfo.InvariantCulture));

                Assert.Equal(requested, ex.Requested);
                Assert.Equal($"Unsupported language '{requested}'. Supported languages: en, de, pl.", ex.Message);
            });
        }

        [Fact]
        public void Texts_Of_All_Three_Projects_Follow_The_Language()
        {
            var readers = new Func<string>[]
            {
                () => CoreText.Help_Commands, () => OpennessText.Doctor_Windows7, () => CliText.Usage_BackupConflict
            };
            foreach (Func<string> read in readers)
            {
                string[] texts = UiLanguage.Supported.Select(code => InLanguage(code, read)).ToArray();
                Assert.Equal(3, texts.Distinct().Count());
            }
            Assert.Equal("en", UiLanguage.ActiveCode);
        }

        [Fact]
        public void Regional_System_Culture_Is_Kept_When_It_Matches()
        {
            WithLanguage("en", () =>
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de-AT");
                UiLanguage.Apply("de");
                Assert.Equal("de-AT", CultureInfo.CurrentUICulture.Name);
                UiLanguage.Apply("pl");
                Assert.Equal("pl-PL", CultureInfo.CurrentUICulture.Name);
            });
        }

        [Fact]
        public void Applying_An_Unsupported_Code_Throws()
        {
            Assert.Throws<ArgumentException>(() => UiLanguage.Apply("xx"));
        }

        [Fact]
        public void Usage_Error_And_Help_Follow_The_Language_But_Commands_Do_Not()
        {
            string english = UsageError();
            string englishHelp = HelpText.Render("9.9.9");
            WithLanguage("de", () =>
            {
                Assert.NotEqual(english, UsageError());
                Assert.Contains("--dry-rn", UsageError());

                string help = HelpText.Render("9.9.9");
                Assert.NotEqual(englishHelp, help);
                foreach (CommandSpec command in CommandCatalog.Commands)
                    Assert.Contains($"tiagen {command.Name}", help);
            });
        }

        [Fact]
        public void Json_Result_Names_The_Contract_And_The_Language()
        {
            JObject json = JObject.Parse(InLanguage("pl", () => new ToolResult { Ok = true, Command = "doctor" }.ToJson()));

            Assert.Equal(1, (int)json["schemaVersion"]);
            Assert.Equal("tiagen", (string)json["tool"]);
            Assert.False(string.IsNullOrEmpty((string)json["version"]));
            Assert.Equal("pl", (string)json["language"]);
            Assert.True((bool)json["ok"]);
            Assert.Equal("doctor", (string)json["command"]);
        }

        [Fact]
        public void Json_For_Another_Program_Can_Be_Written_In_Ascii()
        {
            var result = new ToolResult { Command = "zażółć Größe" };

            string json = result.ToJson(asciiOnly: true);

            Assert.All(json, character => Assert.InRange(character, '\n', '~'));
            Assert.Equal(result.Command, (string)JObject.Parse(json)["command"]);
            Assert.Contains(result.Command, result.ToJson());
        }

        [Theory]
        [InlineData("doctor --lang de", "de")]
        [InlineData("doctor --LANG pl --json", "pl")]
        [InlineData("doctor --lang --json", null)]
        [InlineData("doctor --lang", null)]
        [InlineData("doctor", null)]
        public void Language_Is_Found_Before_Parsing(string commandLine, string expected)
        {
            Assert.Equal(expected, LanguageOption.FindValue(commandLine.Split(' ')));
        }

        [Theory]
        [InlineData("--lang de doctor --json", "doctor --json --lang de")]
        [InlineData("doctor --lang de", "doctor --lang de")]
        [InlineData("--lang de", "")]
        [InlineData("--lang", "--lang")]
        public void Language_May_Stand_Before_The_Command(string commandLine, string expected)
        {
            Assert.Equal(expected, string.Join(" ", LanguageOption.MoveBehindCommand(commandLine.Split(' '))));
        }

        [Fact]
        public void Every_Command_Accepts_The_Language_Option()
        {
            foreach (CommandSpec command in CommandCatalog.Commands)
                Assert.NotNull(command.FindOption(UiLanguage.OptionName));
        }

        private static string UsageError() => Assert.Throws<CommandLineException>(
            () => CommandLineParser.Parse(new[] { "apply", "p.ap17", "--dry-rn" }, CommandCatalog.Commands)).Message;

        private static string InLanguage(string code, Func<string> read)
        {
            string text = null;
            WithLanguage(code, () => text = read());
            return text;
        }

        private static void WithLanguage(string code, Action check)
        {
            UiLanguage.Apply(code);
            try
            {
                check();
            }
            finally
            {
                UiLanguage.Apply(UiLanguage.English);
            }
        }
    }
}
