using System.Collections.Generic;
using System.Linq;
using TiaGen.Core.Export;
using TiaGen.Core.Localization;

namespace TiaGen.Core.CommandLine
{
    /// <summary>Every command of tiagen.exe. An option that is missing here is rejected by the parser.</summary>
    public static class CommandCatalog
    {
        private const string Common = " [--json]";

        public static readonly IReadOnlyList<CommandSpec> Commands = new[]
        {
            Command("doctor", "[--tia 17..20] [--tia-api-dir <dir>]", 0, 0),
            Command("setup whitelist", "[--tia 17..20|all]", 0, 0),
            Command("capabilities", "", 0, 0),
            Command("schema", "[--kind manifest|lad|patch|all] [-o <file|dir>]", 0, 1,
                OptionSpec.Value("--kind"), Output()),
            Command("mcp", "[--tia 17..20] [--allow-safety] [--allow-protected] [--allow-no-backup]", 0, 0,
                OptionSpec.Switch("--allow-safety"), OptionSpec.Switch("--allow-protected"), OptionSpec.Switch("--allow-no-backup")),

            Command("plan", "<manifest.json> [-o <outDir>]", 1, 1, Output()),
            Command("build", "<manifest.json> [--no-backup] [--ui] [--attach]", 1, 1,
                OptionSpec.Switch("--no-backup"), OptionSpec.Switch("--ui"), Attach()),
            Command("apply",
                "<project.ap17..20> [--device <name>] [--patch <patch.json>] [--file <src> ...] [--target-group <grp>] " +
                "[--set-start-value <DB.Member=Val> ...] [--tag <Table:Name:Type:Addr> ...] [--delete-block <name> ...] " +
                "[--dry-run] [--backup <path.zap> | --no-backup] [--allow-protected] [--allow-safety] " +
                "[--timeout <sec>] [--no-compile] [--no-save] [--save-on-error] [--ui] [--attach]", 1, 1,
                OptionSpec.Value("--device"), OptionSpec.Value("--patch"), OptionSpec.Values("--file"),
                OptionSpec.Value("--target-group"), OptionSpec.Values("--set-start-value"), OptionSpec.Values("--tag"),
                OptionSpec.Values("--delete-block"), OptionSpec.Switch("--dry-run"),
                OptionSpec.Value("--backup"), OptionSpec.Switch("--no-backup"),
                OptionSpec.Switch("--allow-protected"), OptionSpec.Switch("--allow-safety"), OptionSpec.Value("--timeout"),
                OptionSpec.Switch("--no-compile"), OptionSpec.Switch("--no-save"), OptionSpec.Switch("--save-on-error"),
                OptionSpec.Switch("--ui"), Attach()),

            Command("diff", "<baseExportDir> <targetExportDir> [-o <report.md>] [--exit-code]", 2, 2,
                Output(), OptionSpec.Switch("--exit-code")),
            Command("verify", "<project.ap17..20> [--attach]", 1, 1, Attach()),
            Command("inspect", "<project.ap17..20> [--attach]", 1, 1, Attach()),
            Command("inspect-library", "<library.al17..20> [--attach]", 1, 1, Attach()),
            Command("topology", "<project.ap17..20> [--depth summary|tree] [--attach]", 1, 1,
                OptionSpec.Value("--depth"), Attach()),

            Command("export",
                "<project.ap17..20> [-o <outDir>] [--format raw|ai|both] [--device <pat> ...] [--group <pat> ...] " +
                "[--plc] [--hmi] [--vfd] [--io] [--block-group <pat> ...] [--block <pat> ...] " +
                string.Join(" ", ExportScopes.Names.Select(s => $"[--{s}]")) +
                " [--include-system-blocks] [--include-readonly-drive-params] [--compile-before-export] [--attach]", 1, 1,
                new[]
                {
                    Output(), OptionSpec.Value("--format"), Attach(),
                    OptionSpec.Values("--device"), OptionSpec.Values("--group"),
                    OptionSpec.Values("--block-group"), OptionSpec.Values("--block"),
                    OptionSpec.Switch("--plc"), OptionSpec.Switch("--hmi"), OptionSpec.Switch("--vfd"), OptionSpec.Switch("--io"),
                    OptionSpec.Switch("--include-readonly-drive-params"), OptionSpec.Switch("--include-system-blocks"),
                    OptionSpec.Switch("--compile-before-export")
                }.Concat(ExportScopes.Names.Select(s => OptionSpec.Switch("--" + s))).ToArray()),

            Command("cax export", "<project.ap17..20> [-o <out.aml>] [--device <name>] [--attach]", 1, 1,
                OptionSpec.Value("-o", "--out", "--aml"), OptionSpec.Value("--device"), Attach()),
            Command("cax import",
                "<project.ap17..20> --aml <in.aml> [--option OverwriteTiaDevice|RetainTiaDevice|MoveToParkingLot] " +
                "[--backup <path.zap> | --no-backup] [--no-save] [--attach]", 1, 1,
                OptionSpec.Value("--aml", "-i", "--in"), OptionSpec.Value("--option"),
                OptionSpec.Value("--backup"), OptionSpec.Switch("--no-backup"), OptionSpec.Switch("--no-save"), Attach()),

            Command("compile-lad", "<block.lad.json> [-o <out.xml>]", 1, 1, Output()),
            Command("export-blocks", "<project.ap17..20> [-o <outDir>] [--attach]", 1, 1, Output(), Attach())
        };

        private static OptionSpec Output() => OptionSpec.Value("-o", "--out");

        private static OptionSpec Attach() => OptionSpec.Switch("--attach");

        // These options work with every command.
        private static CommandSpec Command(string name, string syntax, int min, int max, params OptionSpec[] options)
        {
            var common = new[]
            {
                OptionSpec.Switch("--json"), OptionSpec.Value("--tia"), OptionSpec.Value("--tia-api-dir"),
                OptionSpec.Value(UiLanguage.OptionName)
            };
            string usage = $"tiagen {name} {syntax}".TrimEnd() + Common;
            return new CommandSpec(name, usage, min, max, options.Concat(common).ToArray());
        }
    }
}
