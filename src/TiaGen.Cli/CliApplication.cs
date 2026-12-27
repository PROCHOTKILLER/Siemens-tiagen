using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using TiaGen.Core.Apply;
using TiaGen.Core.CommandLine;
using TiaGen.Core.Export;
using TiaGen.Core.IO;
using TiaGen.Core.Localization;
using TiaGen.Core.Mcp;
using TiaGen.Core.Reporting;
using TiaGen.Core.Resources;
using TiaGen.Core.Runtime;
using TiaGen.Core.Schema;
using TiaGen.Openness.Cax;
using TiaGen.Openness.Export;
using TiaGen.Openness.Inspection;

namespace TiaGen.Cli
{
    /// <summary>Turns a command line into a call of the matching service.</summary>
    internal static class CliApplication
    {
        private const int MaxTimeoutSeconds = 24 * 60 * 60;

        public static int Run(string[] args, int tiaMajorVersion)
        {
            // [INTENT AND RATIONALE] The language comes first, so help and usage errors follow it too.
            string languageError = SelectLanguage(args);
            using (ConsoleEncoding.UseUtf8ForScreen())
                return RunCommand(LanguageOption.MoveBehindCommand(args), tiaMajorVersion, languageError);
        }

        private static int RunCommand(string[] args, int tiaMajorVersion, string languageError)
        {
            if (languageError == null)
            {
                if (args.Length == 0 || IsGiven(args, "-h") || IsGiven(args, "--help"))
                {
                    Console.WriteLine(HelpText.Render(ToolVersion.Current));
                    return 0;
                }
                if (IsVersionRequest(args))
                {
                    Console.WriteLine($"tiagen {ToolVersion.Current}");
                    return 0;
                }
            }

            var watch = Stopwatch.StartNew();
            string commandName = args.Length == 0 ? "tiagen" : args[0].ToLowerInvariant();
            ToolResult result;
            try
            {
                if (languageError != null) throw new CommandLineException(languageError);
                ParsedCommand command = CommandLineParser.Parse(args, CommandCatalog.Commands);
                commandName = command.Name;
                CheckTiaVersion(command);

                if (command.Name == "schema") return WriteSchema(command);
                if (command.Name == "mcp") return McpHost.Run(tiaMajorVersion, ReadPermissions(command));
                result = Execute(command, tiaMajorVersion);
            }
            catch (CommandLineException ex)
            {
                result = ToolCommands.Result(commandName, false, new List<DiagnosticIssue> { ToolCommands.Error("CLI_USAGE", ex.Message) });
            }
            catch (Exception ex)
            {
                result = ToolCommands.Result(commandName, false, new List<DiagnosticIssue> { ToolCommands.Error("CLI_UNHANDLED", ex.Message) });
            }

            result.DurationMs = watch.ElapsedMilliseconds;

            // [WARNINGS AND CONSEQUENCES] Standard output of "mcp" belongs to the protocol, also when the server did not start.
            if (commandName == "mcp") Console.SetOut(Console.Error);
            ConsoleReport.Print(result, IsGiven(args, "--json"));
            return result.ExitCode;
        }

        /// <summary>Applies the language and returns the usage error for a wrong --lang value, otherwise null.</summary>
        private static string SelectLanguage(string[] args)
        {
            try
            {
                UiLanguage.Apply(UiLanguage.Resolve(
                    LanguageOption.FindValue(args),
                    Environment.GetEnvironmentVariable(UiLanguage.EnvironmentVariable),
                    CultureInfo.CurrentUICulture));
                return null;
            }
            catch (UnsupportedLanguageException ex)
            {
                UiLanguage.Apply(UiLanguage.English);
                return ex.Message;
            }
        }

        private static ToolResult Execute(ParsedCommand command, int tiaMajorVersion)
        {
            string target = command.Positional(0);
            switch (command.Name)
            {
                case "doctor":
                    return ToolCommands.Doctor(tiaMajorVersion, command.Get("--tia-api-dir"));
                case "setup whitelist":
                    return IsAllVersions(command)
                        ? ToolCommands.SetupWhitelistForAllVersions()
                        : ToolCommands.SetupWhitelist(tiaMajorVersion);
                case "capabilities":
                    return ToolCommands.Capabilities();
                case "plan":
                    return ToolCommands.Plan(target, command.Get("-o"));
                case "build":
                    return ToolCommands.Build(target, command.Has("--ui"), command.Has("--attach"), !command.Has("--no-backup"));
                case "apply":
                    return ToolCommands.Apply(ReadApplyRequest(command, tiaMajorVersion));
                case "diff":
                    return ToolCommands.Diff(target, command.Positional(1), command.Get("-o"), command.Has("--exit-code"));
                case "verify":
                    return new ProjectInspector().Verify(target, command.Has("--attach"));
                case "inspect":
                    return new ProjectInspector().Inspect(target, command.Has("--attach"));
                case "inspect-library":
                    return new LibraryInspector().InspectLibrary(target, command.Has("--attach"));
                case "topology":
                    return new ProjectTopologyService().GetTopology(
                        target, command.GetChoice("--depth", TopologyDepth.Summary), command.Has("--attach"));
                case "export":
                    return new ProjectExporter().Export(ReadExportRequest(command));
                case "cax export":
                    return CaxService.ExportStandalone(
                        target, command.Get("-o") ?? InCurrentDirectory(Path.GetFileNameWithoutExtension(target) + ".aml"),
                        command.Get("--device"), command.Has("--attach"));
                case "cax import":
                    return CaxService.ImportStandalone(ReadCaxImportRequest(command));
                case "compile-lad":
                    return ToolCommands.CompileLad(target, command.Get("-o"), tiaMajorVersion);
                case "export-blocks":
                    return new BlockExporter().ExportBlocks(
                        target, command.Get("-o") ?? InCurrentDirectory("exported-blocks"), command.Has("--attach"));
                default:
                    throw new InvalidOperationException($"Command '{command.Name}' is in the catalog but has no handler.");
            }
        }

        private static ApplyRequest ReadApplyRequest(ParsedCommand command, int tiaMajorVersion)
        {
            RejectBackupConflict(command);
            string projectPath = command.Positional(0);
            return new ApplyRequest
            {
                ProjectPath = projectPath,
                DeviceName = command.Get("--device"),
                PatchFile = command.Get("--patch"),
                SourceFiles = command.GetAll("--file"),
                TargetGroup = command.Get("--target-group"),
                CliTags = command.GetAll("--tag"),
                CliStartValues = command.GetAll("--set-start-value"),
                DeleteBlocks = command.GetAll("--delete-block"),
                BackupEnabled = !command.Has("--no-backup"),
                BackupPath = command.Get("--backup"),
                Compile = !command.Has("--no-compile"),
                Save = !command.Has("--no-save"),
                SaveOnCompileError = command.Has("--save-on-error"),
                AllowProtected = command.Has("--allow-protected"),
                AllowSafety = command.Has("--allow-safety"),
                DryRun = command.Has("--dry-run"),
                TimeoutSeconds = command.GetInt32("--timeout", 1, MaxTimeoutSeconds),
                AttachRunning = command.Has("--attach"),
                ForceUi = command.Has("--ui"),
                TiaMajorVersion = ApplyPatchPlanner.InferTiaMajorVersionFromPath(projectPath, tiaMajorVersion)
            };
        }

        private static ExportRequest ReadExportRequest(ParsedCommand command)
        {
            var request = new ExportRequest
            {
                ProjectPath = command.Positional(0),
                OutputDirectory = command.Get("-o") ?? InCurrentDirectory("tiagen-export"),
                AttachRunning = command.Has("--attach"),
                Format = command.GetChoice("--format", ExportFormat.Both),
                DevicePatterns = ExportSelector.SplitPatterns(command.GetAll("--device")),
                GroupPatterns = ExportSelector.SplitPatterns(command.GetAll("--group")),
                Roles = new[] { "PLC", "HMI", "VFD", "IO" }.Where(r => command.Has("--" + r.ToLowerInvariant())).ToList(),
                BlockGroupPatterns = ExportSelector.SplitPatterns(command.GetAll("--block-group")),
                BlockPatterns = ExportSelector.SplitPatterns(command.GetAll("--block")),
                IncludeReadOnlyDriveParams = command.Has("--include-readonly-drive-params"),
                IncludeSystemBlocks = command.Has("--include-system-blocks"),
                CompileBeforeExport = command.Has("--compile-before-export")
            };
            ExportScopes.Enable(request, ExportScopes.Names.Where(s => command.Has("--" + s)));
            return request;
        }

        private static CaxImportRequest ReadCaxImportRequest(ParsedCommand command)
        {
            RejectBackupConflict(command);
            return new CaxImportRequest
            {
                ProjectPath = command.Positional(0),
                AmlPath = command.Get("--aml") ?? throw new CommandLineException(TextFormat.Format(CliText.Usage_AmlRequired, command.Spec.Usage)),
                ImportOption = command.Get("--option") ?? "OverwriteTiaDevice",
                BackupEnabled = !command.Has("--no-backup"),
                BackupPath = command.Get("--backup"),
                Save = !command.Has("--no-save"),
                AttachRunning = command.Has("--attach")
            };
        }

        private static McpPermissions ReadPermissions(ParsedCommand command) => new McpPermissions
        {
            AllowSafety = command.Has("--allow-safety"),
            AllowProtected = command.Has("--allow-protected"),
            AllowNoBackup = command.Has("--allow-no-backup")
        };

        private static int WriteSchema(ParsedCommand command)
        {
            string kind = command.Get("--kind") ?? command.Positional(0) ?? "manifest";
            string output = command.Get("-o");

            if (string.Equals(kind, "all", StringComparison.OrdinalIgnoreCase))
            {
                string directory = Path.GetFullPath(output ?? "schemas");
                foreach (string name in SchemaLibrary.SupportedKinds)
                    AtomicFile.WriteAllText(Path.Combine(directory, SchemaLibrary.GetDefaultFileName(name)), SchemaLibrary.GetSchemaJson(name));
                ReportSchema(TextFormat.Format(CliText.Schema_WroteAll, SchemaLibrary.SupportedKinds.Count, directory));
                return 0;
            }

            string json = SchemaLibrary.GetSchemaJson(kind);
            if (output == null)
            {
                Console.WriteLine(json);
                return 0;
            }

            string file = Path.GetFullPath(output);
            if (Directory.Exists(file) || !file.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                file = Path.Combine(file, SchemaLibrary.GetDefaultFileName(kind));
            AtomicFile.WriteAllText(file, json);
            ReportSchema(TextFormat.Format(CliText.Schema_WroteFile, file));
            return 0;
        }

        private static void ReportSchema(string message) => Console.WriteLine($"[schema] {CliText.Status_Ok} - {message}");

        // Program.cs reads --tia before the parser runs, so a wrong value is reported here.
        private static void CheckTiaVersion(ParsedCommand command)
        {
            if (command.Name == "setup whitelist" && IsAllVersions(command)) return;
            command.GetInt32("--tia", 17, 20);
        }

        private static bool IsAllVersions(ParsedCommand command) =>
            string.Equals(command.Get("--tia"), "all", StringComparison.OrdinalIgnoreCase);

        private static void RejectBackupConflict(ParsedCommand command)
        {
            if (command.Has("--backup") && command.Has("--no-backup"))
                throw new CommandLineException(CliText.Usage_BackupConflict);
        }

        private static bool IsVersionRequest(string[] args) =>
            new[] { "--version", "-v", "version" }.Contains(args[0], StringComparer.OrdinalIgnoreCase) &&
            (args.Length == 1 || (args.Length == 3 && LanguageOption.FindValue(args) != null));

        private static string InCurrentDirectory(string name) => Path.Combine(Environment.CurrentDirectory, name);

        private static bool IsGiven(string[] args, string text) =>
            args.Any(a => string.Equals(a, text, StringComparison.OrdinalIgnoreCase));
    }
}
