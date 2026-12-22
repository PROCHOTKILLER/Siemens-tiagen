# AGENTS.md — TiaGen Engineering & AI Workflow Guide

This repository contains **TiaGen**, a single-file portable CLI (`tiagen.exe`) for automating **Siemens TIA Portal Openness** (V17+, `.NET Framework 4.8` host + `.NET Standard 2.0` core).

## 1. Repository Layout

- `Directory.Build.props` — single source of truth for `<Version>` and default `TiaOpennessApiDir`.
- `src/TiaGen.Core/` — TIA-independent models, manifest validation/planning, LAD compiler, SimaticML & HMI XML-to-AI summarizers (`netstandard2.0`).
- `src/TiaGen.Openness/` — TIA Portal Openness runtime loader, whitelist manager, hardware/SW builders, topology discovery, selective PLC/HMI/VFD exporters (`net48`).
- `src/TiaGen.Cli/` — single-file portable CLI host (`net48`); embeds non-Siemens managed DLLs via MSBuild `EmbedManagedDependencies` and resolves `Siemens.Engineering*.dll` dynamically from the local TIA Portal installation.
- `tests/TiaGen.Core.Tests/` — fast offline unit tests (`net8.0`) that run in CI without TIA Portal installed.
- `scripts/release.ps1` — version-agnostic build, test, portable ZIP packaging, and GitHub Release publication script (reads `<Version>` from `Directory.Build.props`).

## 2. Hard Rules for Agents & Contributors

1. **Never commit or package `Siemens.*.dll`:** Siemens Openness assemblies are proprietary and must never enter Git or release ZIPs.
2. **Never add `using Siemens.*` or `using TiaGen.*` in `src/TiaGen.Cli/Program.cs`:** `Main()` must register the embedded-assembly resolver before JITting any method that touches external types.
3. **Read-only inspection/export:** `topology`, `inspect`, and `export` (even with `--compile-before-export`) must never save modifications back to the source `.ap17` project.
4. **Always run offline tests before finishing changes:**
   ```powershell
   dotnet test tests\TiaGen.Core.Tests\TiaGen.Core.Tests.csproj -c Release
   ```
5. **Never commit `.tiagen/`:** all temporary exports, staging directories, and local probe outputs belong under `.tiagen/` (gitignored).
6. **Refresh Openness Whitelist after rebuilding `tiagen.exe`:** TIA Portal validates the SHA-256 hash of `tiagen.exe`; after `dotnet build -c Release`, run as Administrator:
   ```powershell
   Start-Process -FilePath ".\src\TiaGen.Cli\bin\Release\net48\tiagen.exe" -ArgumentList "setup", "whitelist", "--tia", "17" -Verb RunAs -Wait
   ```

## 3. Standard Two-Phase AI Workflow for Analyzing TIA Projects

Whenever asked to understand, audit, debug, or modify an existing TIA Portal project (`.ap17`), **always follow the two-phase workflow** instead of dumping everything blindly:

### Phase 1 — Discover Project Topology (fast, token-efficient)
```powershell
.\tiagen.exe topology "D:\Path\Project.ap17" --depth summary --json
```
Use `--depth tree` when you need exact block/type/screen names before filtering. Always wrap paths containing spaces in quotes.

### Phase 2 — Selective AI-Optimized Export
Export only the devices, roles, or block groups relevant to the task using `--format ai` (compact JSON with reconstructed SCL/LAD rungs, HMI tag/screen/script summaries, and VFD telegram/parameter maps) or `--format both` when raw SimaticML XML is also needed:

```powershell
# PLC logic (add --compile-before-export if any blocks are inconsistent/uncompiled)
.\tiagen.exe export "D:\Path\Project.ap17" -o .tiagen\ctx-plc --plc --block-group "03_Regulatory" --compile-before-export --format ai --json

# Specific blocks only
.\tiagen.exe export "D:\Path\Project.ap17" -o .tiagen\ctx-blocks --device "ET 200SP station_1" --program-blocks --block "Main,Grzanie,Wentylatory" --compile-before-export --format ai --json

# HMI (WinCC Comfort/Advanced & WinCC Unified) + VFD (SINAMICS Startdrive)
.\tiagen.exe export "D:\Path\Project.ap17" -o .tiagen\ctx-hmi-vfd --hmi --vfd --hmi-all --drive-params --format ai --json

# Full project context (PLC + HMI + VFD + Hardware)
.\tiagen.exe export "D:\Path\Project.ap17" -o .tiagen\ctx-all --all --compile-before-export --format ai --json
```

### Reading the Export Output
Start from `<output>/index.json`, then inspect only the targeted files:
- `hardware.json` — subnets, PROFINET `ioSystems`, device racks, slots, order numbers, and I/O byte addresses.
- `plc/<device>/plc-tags.json` — tag tables, addresses (`%I`, `%Q`, `%M`), types, and user constants.
- `plc/<device>/blocks-summary.json` — block interfaces + reconstructed LAD rungs (with `.%X` bit slices, `CTU.Q`, `GlobalConstant`, timers, calls) and SCL source.
- `plc/<device>/technology-objects-summary.json` — PID / motion TO instances and configured `StartValue` parameters.
- `hmi/<device>/hmi-*.json` — HMI connections, tag tables (`PlcTag` mapping), screens (`ReferencedTags`, `VisibleTexts`, button `Events`), VBScripts, and text lists.
- `drives/<device>/drive-params.json` — Startdrive `DriveObjects`, PROFINET telegrams (`startAddress`, `lengthBits`), curated `keyParameters`, and full parameter list.

## 4. Generating / Verifying Projects from Manifests

```powershell
.\tiagen.exe capabilities --json
.\tiagen.exe schema
.\tiagen.exe plan ".\manifest.json" --json
.\tiagen.exe build ".\manifest.json" --json
.\tiagen.exe verify ".\manifest.json" --json
```

## 5. Releasing a New Version

1. Bump `<Version>` in `Directory.Build.props` (and update `CapabilitiesProvider.cs` / `ExportIndexReport.ToolVersion` if applicable).
2. Commit your changes to `main`.
3. Run the release script (no version argument needed):
   ```powershell
   .\scripts\release.ps1 -Prerelease
   ```

## 6. CAx / AutomationML (.aml) & PROFINET IoSystem (v0.6.0+)

- **Standalone CAx export/import:**
  ```powershell
  .\tiagen.exe cax export "D:\Path\Project.ap17" -o .tiagen\project.aml [--device "PLC_1"] --json
  .\tiagen.exe cax import "D:\Path\Project.ap17" --aml .tiagen\project.aml --option OverwriteTiaDevice --json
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
     - Automatically archives a `.zap17` backup before modifying the project.
     - Refuses to overwrite or delete Know-How Protected or Safety (`F_*`) blocks unless `--allow-protected` / `--allow-safety` is explicitly passed.
     - Compiles the modified device and skips `project.Save()` if compiler errors occur (unless `--save-on-error` is passed).
  4. `tiagen export <project.ap17> -o .tiagen/after --all --format ai`
  5. `tiagen diff .tiagen/before .tiagen/after -o .tiagen/diff.md --json`

## 10. MCP Server, JSON Schemas & TIA V17–V20 (v1.0.0+)

- **MCP Mode:** run `tiagen mcp [--tia 17..20]` as a stdio MCP server (see `examples/mcp/`). Stdout is strictly reserved for JSON-RPC 2.0 frames.
- **Schemas:** use `schemas/manifest.schema.json`, `schemas/lad.schema.json`, and `schemas/apply-patch.schema.json` (or `tiagen schema --kind all -o schemas`) to validate files before running Openness.
- **Dry-Run & In-Place TO Update:** prefer `tiagen apply <proj> --patch <file> --dry-run --json` before live edits, and use `ifExists: "Update"` on `technologyObjects` to tune existing PID/Motion parameters without recreating the object.
- **Exit Codes:** `0` = success, `1` = validation/Openness/guard/timeout error, `2` = TIA compiler error, `3` = differences detected (`diff --exit-code`).
