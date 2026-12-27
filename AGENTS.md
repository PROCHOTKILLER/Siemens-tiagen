# AGENTS.md — TiaGen Engineering & AI Workflow Guide

This repository contains **TiaGen**, a single-file portable CLI (`tiagen.exe`) for automating **Siemens TIA Portal Openness** (V17+, `.NET Framework 4.8` host + `.NET Standard 2.0` core).

## 1. Repository Layout

- `Directory.Build.props` — single source of truth for `<Version>` and default `TiaOpennessApiDir`.
- `src/TiaGen.Core/` — TIA-independent models, manifest validation/planning, LAD compiler, SimaticML & HMI XML-to-AI summarizers (`netstandard2.0`). `Resources/` holds the message texts of **all three** projects, `Localization/` the choice of language.
- `src/TiaGen.Openness/` — TIA Portal Openness runtime loader, whitelist manager, hardware/SW builders, topology discovery, selective PLC/HMI/VFD exporters (`net48`).
- `src/TiaGen.Cli/` — single-file portable CLI host (`net48`); embeds non-Siemens managed DLLs and the German and Polish satellite assemblies via MSBuild `EmbedManagedDependencies` and resolves `Siemens.Engineering*.dll` dynamically from the local TIA Portal installation.
- `tests/TiaGen.Core.Tests/` — fast offline unit tests (`net10.0`) that run in CI without TIA Portal installed.
- `scripts/release.ps1` — builds, tests, packages and publishes a GitHub Release (reads `<Version>` from `Directory.Build.props`).

One type per file; group files by topic in subfolders. The namespace of `TiaGen.Core` follows the folder.

## 2. Hard Rules for Agents & Contributors

1. **Never commit or package `Siemens.*.dll`:** Siemens Openness assemblies are proprietary and must never enter Git or release ZIPs.
2. **Never add `using Siemens.*` or `using TiaGen.*` in `src/TiaGen.Cli/Program.cs`:** `Main()` must register the embedded-assembly resolver before JITting any method that touches external types.
3. **Read-only inspection/export:** `topology`, `inspect`, and `export` (even with `--compile-before-export`) must never save modifications back to the source `.ap17` project.
4. **Always run offline tests before finishing changes:**
   ```powershell
   dotnet test tests\TiaGen.Core.Tests\TiaGen.Core.Tests.csproj -c Release
   ```
5. **Never commit `.tiagen/`, `projects/` or real plant data:** temporary exports, staging directories and local probe outputs belong under `.tiagen/`, customer manifests under `projects/` (both gitignored). This repository is public: examples, tests and comments use neutral names only.
6. **Refresh Openness Whitelist after rebuilding `tiagen.exe`:** TIA Portal validates the SHA-256 hash of `tiagen.exe`; after `dotnet build -c Release`, run as Administrator:
   ```powershell
   Start-Process -FilePath ".\src\TiaGen.Cli\bin\Release\net48\tiagen.exe" -ArgumentList "setup", "whitelist", "--tia", "17" -Verb RunAs -Wait
   ```
7. **Never hide a failure:** a setting that could not be applied goes into `diagnostics` as a warning, an unreadable protection state counts as protected, and an unknown option or JSON field is an error. An empty `catch` is acceptable only for cleanup and for optional attributes read during an export.
8. **Every JSON result, plan and export goes through `ReportJson`,** which writes camelCase names and masks passwords from the manifest. Dictionary keys are written as they are, because they hold names from TIA Portal, so write literal keys in camelCase.
9. **Warnings are errors in `TiaGen.Core`.** Switch an analyzer rule off only in `.editorconfig`, with a reason.
10. **Give Openness only `new DirectoryInfo(<full path>)` or `new FileInfo(<full path>)`.** TIA Portal checks the text of the object. On .NET Framework the objects returned by `Directory.CreateDirectory`, `GetFiles`, `GetDirectories` and `Parent` give only the last path segment there, and TIA Portal rejects it as a relative path. The .NET 10 tests cannot detect this.
11. **Keep `net48` and do not call Windows APIs newer than Windows 7.** `net481` does not run on Windows 7.

### Languages

English is the base language. Messages for people are also available in German and Polish.

- **Every new message** is a key `Area_Meaning` in `CoreText`, `OpennessText` or `CliText` under `src/TiaGen.Core/Resources/`, in all three files (`.resx`, `.de.resx`, `.pl.resx`), and is formatted with `TextFormat.Format`. The tests compare keys and placeholders and report unused keys.
- **Never translate** commands, options, diagnostic codes, JSON names and values, exit codes, generated files, AI exports, Markdown reports, schemas, the MCP tool catalog, JSON-RPC errors and exceptions for programmer errors.
- **Never decide by the text of a message,** neither in code nor in scripts. Use `code`.
- **Language order:** `--lang`, `TIAGEN_LANG`, the Windows display language, English. Numbers always use the invariant culture.
- **Terms:** ladder = Kontaktplan = drabinka, rung = Strompfad = szczebel, controller = Steuerung = sterownik, block = Baustein = blok, tag = Variable = tag, device = Gerät = urządzenie, screen = Bild = ekran, backup = Sicherung = kopia zapasowa. German uses "Sie".

### Comments

Comments are in English and explain why. A longer explanation starts with one of these tags: `[INTENT AND RATIONALE]`, `[WARNINGS AND CONSEQUENCES]`, `[TODO]`, `[ARCHITECTURE AND ADR]`, `[ALGORITHM AND MATH]`, `[ERROR HANDLING AND EDGE CASES]`, `[PERFORMANCE]`. Do not compare the code with other projects.

## 3. Standard Two-Phase AI Workflow for Analyzing TIA Projects

`$tiagen` in the examples is the full path of the program, e.g. `$tiagen = "C:\tiagen\src\TiaGen.Cli\bin\Release\net48\tiagen.exe"`. Agents add `--lang en`, so messages do not depend on the Windows language.

Whenever asked to understand, audit, debug, or modify an existing TIA Portal project (`.ap17`), **always follow the two-phase workflow** instead of dumping everything blindly:

### Phase 1 — Discover Project Topology (fast, token-efficient)
```powershell
& $tiagen topology "D:\Path\Project.ap17" --depth summary --json
```
Use `--depth tree` when you need exact block/type/screen names before filtering. Always wrap paths containing spaces in quotes.

### Phase 2 — Selective AI-Optimized Export
Export only the devices, roles, or block groups relevant to the task using `--format ai` (compact JSON with reconstructed SCL/LAD rungs, HMI tag/screen/script summaries, and VFD telegram/parameter maps) or `--format both` when raw SimaticML XML is also needed:

```powershell
# PLC logic (add --compile-before-export if any blocks are inconsistent/uncompiled)
& $tiagen export "D:\Path\Project.ap17" -o .tiagen\ctx-plc --plc --block-group "03_Regulatory" --compile-before-export --format ai --json

# Specific blocks only
& $tiagen export "D:\Path\Project.ap17" -o .tiagen\ctx-blocks --device "ET 200SP station_1" --program-blocks --block "Main,Heating,Fans" --compile-before-export --format ai --json

# HMI (WinCC Comfort/Advanced & WinCC Unified) + VFD (SINAMICS Startdrive)
& $tiagen export "D:\Path\Project.ap17" -o .tiagen\ctx-hmi-vfd --hmi --vfd --hmi-all --drive-params --format ai --json

# Full project context (PLC + HMI + VFD + Hardware)
& $tiagen export "D:\Path\Project.ap17" -o .tiagen\ctx-all --all --compile-before-export --format ai --json
```

### Reading the Export Output
Start from `<output>/index.json`, then inspect only the targeted files:
- `hardware.json` — subnets, PROFINET `ioSystems`, device racks, slots, order numbers, and I/O byte addresses.
- `plc/<device>/plc-tags.json` — tag tables, addresses (`%I`, `%Q`, `%M`), types, and user constants.
- `plc/<device>/blocks-summary.json` — block interfaces + reconstructed LAD rungs (with `.%X` bit slices, `CTU.Q`, `GlobalConstant`, timers, calls) and SCL source.
- `plc/<device>/technology-objects-summary.json` — PID / motion TO instances and configured `startValue` parameters.
- `hmi/<device>/hmi-*.json` — HMI connections, tag tables (`plcTag` mapping), screens (`referencedTags`, `visibleTexts`, button `events`), VBScripts, and text lists.
- `drives/<device>/drive-params.json` — Startdrive `driveObjects`, PROFINET telegrams (`startAddress`, `lengthBits`), curated `keyParameters`, and full parameter list.

## 4. Generating / Verifying Projects from Manifests

```powershell
& $tiagen capabilities --json
& $tiagen schema
& $tiagen plan ".\manifest.json" --json
& $tiagen build ".\manifest.json" --json
& $tiagen verify "D:\Path\Project.ap17" --json   # takes a project, not a manifest
```

`build` returns the created project path in `data.projectPath`. With `CreateOrOverwrite` it moves an existing project aside as `<folder>.previous-<stamp>`, removes it only after the new one is saved, and refuses a folder that is not a TIA project. With `OpenExisting` it archives the project first (`--no-backup` turns that off).

## 5. Releasing a New Version

Development happens on branch `test`; `main` holds released code only. CI runs on both.

1. Bump `<Version>` in `Directory.Build.props`. Everything else reads it from the assembly (`ToolVersion`).
2. Push to `test`, wait for green CI, then run the live test on a machine with TIA Portal (`docs/live-tests-on-tia.md`).
3. After the maintainer approves, merge `test` into `main`, push it and wait for green CI.
4. Run the release script on `main`:
   ```powershell
   .\scripts\release.ps1 -DryRun        # build and package only
   .\scripts\release.ps1 -Prerelease    # tag and publish
   ```
   It refuses another branch, a dirty tree, a commit that is not on GitHub, a commit without green CI, and a package with a Siemens assembly or a local path. It pushes only the tag.

## 6. CAx / AutomationML (.aml) & PROFINET IoSystem (v0.6.0+)

- **Standalone CAx export/import:**
  ```powershell
  & $tiagen cax export "D:\Path\Project.ap17" -o .tiagen\project.aml [--device "PLC_1"] --json
  & $tiagen cax import "D:\Path\Project.ap17" --aml .tiagen\project.aml --option OverwriteTiaDevice --json
  ```
- **Export alongside AI context:** add `--cax` to `tiagen export ...` (opt-in scope; outputs `cax/<name>.aml` and `.export.log`).
- **Manifest hardware builds:** set `hardware.strategy = "Aml"` + `hardware.amlImportFile` (optional `amlImportOptions`), and/or declare `hardware.ioSystems` (`controllerDevice`, `subnet`, `ioDevices` with optional `pnDeviceName` and `deviceNumber`) to wire PROFINET IO-Systems automatically during `tiagen build`.

## 7. Extended LAD Compiler & Technology Objects (v0.7.0+)

- **LAD JSON (`compile-lad` & `plc.sources` with `kind: "Lad"`):** supports `sr`/`rs`, `ctu`/`ctd`/`ctud`, `tonr`, `not`, `in_range`/`out_range`, `add`/`sub`/`mul`/`div`/`mod`, `convert`, `norm_x`, `scale_x`, and `EN/ENO` series chaining via `then`. See `examples/lad-v07-extended.lad.json`.
- **Technology Objects (`plc.technologyObjects`):** create via `type` + `version` (e.g. `PID_Compact` `2.4`, `PID_Temp` `1.2`, `TO_SpeedAxis` `6.0`), `importXml`, or `fromMasterCopy`, and configure `parameters` (resolves `TechnologicalInstanceDB.Parameters` with fallback to nested `Interface.Members` `StartValue`). See `examples/to-and-lad-manifest.json`.

## 8. Multi-PLC, Device Groups & HMI Generation (v0.8.0+)

- **DeviceUserGroups:** set `hardware.devices[].group` (e.g. `"Line1/Controllers"`) to organize stations into nested folders.
- **Multi-PLC:** declare `plcs: [ { targetDevice: "PLC_1", ... }, { targetDevice: "PLC_2", ... } ]` (legacy single `plc` remains supported). `build` applies and compiles every targeted PLC and HMI station and merges diagnostics.
- **HMI builds (`hmis: [...]`):** supports `libraryImports`, `xmlImports` (auto-ordered `Cycle -> Connection -> TextList -> Graphic -> TagTable -> Tag -> Template -> Popup -> Screen -> Script`), declarative `tagTables`, `textLists`, and `screens` (SimaticML XML on Comfort/Advanced, native TagTables/Connections on Unified), `Slidein`/`GraphicList` XML imports, and optional per-station `compile: false`. See `examples/multi-plc-hmi-manifest.json`.

## 9. Incremental Patching (`apply`) & Offline Diffing (`diff`) (v0.9.0+)

- **AI-in-the-loop edit cycle on existing `.ap17` projects:**
  1. `tiagen export <project.ap17> -o .tiagen/before --all --format ai`
  2. Edit or generate a single `.scl` / `.lad.json` / `.xml` file or a lightweight `patch.json`.
  3. `tiagen apply <project.ap17> --device <PLC> --file <block.lad.json> --target-group <group> --json`
     - Automatically archives a `.zap17` backup before modifying the project, as `cax import` does. An existing `--backup` file is never overwritten.
     - `--timeout` stops at the next safe point without saving; `--attach` refuses a project with unsaved changes. Questions from TIA Portal are declined and recorded in the result.
     - Refuses to overwrite or delete Know-How Protected or Safety (`F_*`) blocks unless `--allow-protected` / `--allow-safety` is explicitly passed.
     - Compiles the modified device and skips `project.Save()` if compiler errors occur (unless `--save-on-error` is passed).
  4. `tiagen export <project.ap17> -o .tiagen/after --all --format ai`
  5. `tiagen diff .tiagen/before .tiagen/after -o .tiagen/diff.md --json`

## 10. MCP Server, JSON Schemas & TIA V17–V20 (v1.0.0+)

- **MCP Mode:** run `tiagen mcp [--tia 17..20]` as a stdio MCP server (see `examples/mcp/`). Stdout is strictly reserved for JSON-RPC 2.0 frames. `allowSafety`, `allowProtected` and `backup: false` are refused unless the server was started with `--allow-safety`, `--allow-protected` or `--allow-no-backup`.
- **Schemas:** use `schemas/manifest.schema.json`, `schemas/lad.schema.json`, and `schemas/apply-patch.schema.json` (or `tiagen schema --kind all -o schemas`) to validate files before running Openness.
- **Dry-Run & In-Place TO Update:** prefer `tiagen apply <proj> --patch <file> --dry-run --json` before live edits, and use `ifExists: "Update"` on `technologyObjects` to tune existing PID/Motion parameters without recreating the object.
- **Exit Codes:** `0` = success, `1` = command line/validation/Openness/guard/timeout error or incomplete `diff`, `2` = TIA compiler error, `3` = differences detected (`diff --exit-code`).

## 11. Interactive HMI, System FBs & Signal Boards (v1.1.0+)

Reference example: `examples/demo-heating-zone/`.

- **LAD:** `max`/`min` (`in1`, `in2` or a list of inputs) and `limit` (`min`, `value`, `max`, `out`), array indexes (`DB_Plant.Steps[DB_Plant.CurrentStep].TempSP`) and bit slices (`#Word.%X0`) in any operand.
- **System FB calls:** `"op": "call"` with `blockType: "SystemFB"`, `version` and `instance` naming the Technology Object. The version must match the TO and the CPU (e.g. `PID_Compact` `2.3` on S7-1200, `2.4` on S7-1500).
- **OBs:** `secondaryType: "CyclicInterrupt"` with `number`, `cyclicTimeUs`, `phaseOffsetUs`; `secondaryType: "Startup"` with `number: 100`. Use `kind: "LadOb"` in `sources`.
- **Signal boards:** set `"parent": "Cpu"` on the module. Slot numbers are unique per parent.
- **HMI (Comfort/Advanced only):** `templates`, `popups` and `screens[].template`; items `Button`, `IOField`, `SymbolicIOField`, `Switch`; `appearance` and `events`. `ClosePopup` accepts `target: "self"`. On WinCC Unified these sections are skipped with the warning `HMI_UNIFIED_SECTION_SKIPPED`.
- **Start screen:** not settable by TiaGen, so use `compile: false` for a generated panel until it has been chosen in TIA Portal.

### SimaticML rules for the generators

An import reports only its first error, so compare a new construct with a real TIA Portal export before the live test.

- **Built-in instructions** (`Add`, `Mul`, `Sub`, `Div`, `Move`, `Convert`, `Normalize`, `Scale_X`): no `Version`, template values `Card`/`SrcType`/`DestType`, lower-case pins.
- **Library instructions** (`MIN`, `MAX`, `LIMIT`, timers, counters, system FBs): upper-case name, `Version`, template values `card`/`value_type`/`time_type`, upper-case pins (`IN1`, `MN`, `OUT`); `en`/`eno` stay lower-case. `MIN`, `MAX` and `LIMIT` carry `DisabledENO="true"`.
- **Wires** list the source first: `OpenCon` before an unconnected input, after an unconnected output. Exports list every pin of a system FB, so declare unused parameters without `value`.
- **Cyclic OBs:** never write `CyclicTime` or `PhaseOffset` to the XML. V17 rejects a plain `CyclicTime`, and attributes marked `ReadOnly="true"` are ignored. `CyclicInterruptTiming` handles both after the import. Openness returns the cycle in ms or µs depending on CPU and TIA version, so never assume the unit.
- **HMI tags:** always write `Coding` (`IEEE754Float` for floating point, otherwise `Binary`). `DataType` is the PLC type, `HmiDataType` the WinCC type (`Word` → `UInt`, `Byte` → `USInt`, `Time` → `DInt`, `String` → `WString`, `Date_And_Time` → `DateTime`).
- **HMI items:** attributes differ per item type, e.g. `FlashingOnLimitViolation` exists on `SymbolicIOField` and `Switch` but not on `IOField`. An unknown attribute can fail the import, so check each one against an export of the same item type.
- **HMI functions:** `SetTag`, `IncreaseTag` and `DecreaseTag` take `Tag` and `Value` (`System.Double`, whole numbers included).
