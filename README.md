# TiaGen — project generator for TIA Portal V17–V20

A generator for Siemens **TIA Portal** projects, driven by JSON manifests and built on the official **TIA Portal Openness** API. The single file `tiagen.exe` creates projects (hardware, PLC, HMI), changes existing ones, exports them in a compact form for AI agents and compares exports. Every command can return its result as JSON (`--json`), for CI and agents.

Version history: [CHANGELOG.md](CHANGELOG.md). Repository rules and the workflow for AI agents: [AGENTS.md](AGENTS.md).

## Architecture

- **`src/TiaGen.Core` (`netstandard2.0`)** — no dependency on `Siemens.Engineering.dll`. Manifest models, offline validation (names, slot and I/O address conflicts, CPU protection, libraries, missing sources), the planner `ProjectPlanner`, the LAD compiler and HMI XML generator, the export comparison, the MCP server and the message texts in all languages.
- **`src/TiaGen.Openness` (`net48`)** — the Openness host: finding the DLLs through the registry, whitelist, TIA Portal session, building a project in one transaction, compilation, export and inspection.
- **`src/TiaGen.Cli` (`net48`)** — the console application `tiagen.exe`.
- **`tests/TiaGen.Core.Tests` (`net10.0`)** — tests of the `Core` layer; they run without TIA Portal, also in GitHub Actions (Windows and Linux).

## Requirements on the engineering station

1. 64-bit Windows with **TIA Portal V17, V18, V19 or V20** and the option **TIA Portal Openness**.
2. The Windows user is a member of the local group **`Siemens TIA Openness`** (log on again after being added).
3. To run: **.NET Framework 4.8** or newer (`tiagen doctor` checks it).
4. To build: **.NET 10 SDK** and **.NET Framework 4.8 Developer Pack** (Visual Studio is not required).

One `tiagen.exe` serves all four versions, because it uses the `PublicAPI\V17` library that ships with each of them. The version comes from `--tia`, from the project extension (`.ap17`–`.ap20`) or from `tia.majorVersion` in the manifest.

### Windows 7

`tiagen` is built to run on **Windows 7 SP1 64-bit** with .NET Framework 4.8, but **we have not tested it on that system yet**:

- **Without TIA Portal** (`plan`, `compile-lad`, `diff`, `schema`, `capabilities`): only .NET Framework 4.8 is needed.
- **With TIA Portal V17**: TIA Portal itself needs support for SHA-2 signatures, which is update **KB3033929**. The same file and the same library are used as on Windows 10. Before you work on a real project, go through the test in [docs/live-tests-on-tia.md](docs/live-tests-on-tia.md), section 6; a warning from `doctor` reminds you of it.
- **Building**: only on a newer Windows, because the .NET 10 SDK does not run on Windows 7. Copy the finished `tiagen.exe`.

Windows 7 no longer gets security updates, so keep such a station off the internet and the office network.

## Quick start

```powershell
# 1. Offline tests (no TIA Portal needed)
dotnet test tests\TiaGen.Core.Tests\TiaGen.Core.Tests.csproj

# 2. Build (on a station with TIA Portal)
dotnet build TiaGen.sln -c Release

# TIA Portal in a custom folder:
dotnet build TiaGen.sln -c Release -p:TiaOpennessApiDir="D:\Siemens\Portal V17\PublicAPI\V17"

# Shortcut used in the examples below
$tiagen = ".\src\TiaGen.Cli\bin\Release\net48\tiagen.exe"

# 3. Openness whitelist (as administrator; repeat after every build of tiagen.exe)
Start-Process -FilePath $tiagen -ArgumentList "setup", "whitelist", "--tia", "17" -Verb RunAs -Wait

# 4. Check the environment
& $tiagen doctor --tia 17

# 5. Validate a manifest and plan without starting TIA Portal
& $tiagen plan examples\demo-heating-zone\manifest.json -o .tiagen\stage --json

# 6. Create and compile a project; its path is in Data.projectPath
& $tiagen build examples\demo-heating-zone\manifest.json --json

# 7. Inspect a project or a global library
& $tiagen inspect "D:\Projects\Line.ap17" --json
& $tiagen inspect-library "D:\Libraries\CompanyStd.al17" --json
```

Exit codes: `0` — success, `1` — command line, validation or Openness error, safety guard, timeout or incomplete comparison, `2` — TIA compiler error, `3` — differences found (`diff --exit-code`).

An unknown option, an unknown JSON field and `null` in a list are errors, so a typo cannot silently change what a command does.

With `CreateOrOverwrite`, `build` does not delete an existing project at once: it moves the folder aside as `<folder>.previous-<stamp>` and removes it only after the new project is saved. It does not touch a folder that is not a TIA project.

## Language

Messages for people are available in English (default), German and Polish. `tiagen` uses the first match:

1. the option `--lang en|de|pl`,
2. the environment variable `TIAGEN_LANG`,
3. the Windows display language,
4. English.

```powershell
& $tiagen doctor --lang de
$env:TIAGEN_LANG = "en"    # for the whole PowerShell session
```

An unsupported `--lang` value is a usage error (exit code `1`); an unsupported `TIAGEN_LANG` value is ignored. Commands, options, diagnostic codes, JSON names and values, exit codes, exported files and Markdown reports are the same in every language, so scripts should check `code` and not `message`. JSON names are written in camelCase. The JSON result names its language in `language` and its format in `schemaVersion`. When the output is redirected, `--json` writes characters outside ASCII as `\uXXXX`, so every program reads them correctly.

Messages that come from TIA Portal keep the language of TIA Portal.

## Examples

| Example | Contents |
| :--- | :--- |
| `examples/demo-heating-zone/` | S7-1200 with a signal board, the LAD instructions of 1.1.0, `PID_Compact` in OB30, a Comfort panel with a template, a popup and events |
| `examples/demo-tank/` | SCL program with a UDT |
| `examples/demo-conveyor-lad/` | LAD program from `.lad.json` files |
| `examples/lad-v07-extended.lad.json` | A single block: latches, counters, math and chaining through `EN/ENO` |
| `examples/demo-libraries/` | Import from a global library (needs your own `.al17` file) |
| `examples/multi-plc-hmi-manifest.json` | Two controllers and an HMI panel in device groups |
| `examples/profinet-iosystem-manifest.json` | PROFINET IO system |
| `examples/to-and-lad-manifest.json` | Technology objects and extended LAD |
| `examples/apply-patch-example.json` | Changing an existing project with `apply` |
| `examples/mcp/` | MCP server configurations for Claude, Cursor and VS Code |

## Generating projects

### LAD program (`.lad.json`) and SimaticML XML

Openness does not import LAD through `ExternalSources`, so `tiagen` uses SimaticML XML:

1. **Declarative format `.lad.json`** (`kind: "Lad"` or `"LadOb"` in `sources`), compiled to XML offline.
2. **Direct XML import** (`kind: "Xml"` or `"XmlOb"`) and export with `export-blocks`.

| Group | Instructions |
| :--- | :--- |
| Logic | `no`, `nc`, `not`, `and`, `or`, `p_trig`, `n_trig`, `cmp`, `in_range`, `out_range` |
| Coils and latches | `coil`, `ncoil`, `set`, `reset`, `sr`, `rs` |
| Timers and counters | `ton`, `tof`, `tp`, `tonr`, `ctu`, `ctd`, `ctud` |
| Math | `move`, `add`, `sub`, `mul`, `div`, `mod`, `max`, `min`, `limit`, `convert`, `norm_x`, `scale_x` |
| Calls | `call` for `FB`, `FC` and `SystemFB` (e.g. `PID_Compact` with the `version` field) |

Blocks can be chained through `EN/ENO` (`then`). Operands accept an array index (`DB_Plant.Steps[DB_Plant.CurrentStep].TempSP`) and a bit slice (`#sAlarmWord.%X0`). A cyclic interrupt OB has the fields `cyclicTimeUs` and `phaseOffsetUs`. According to the V17 and V18 documentation, Openness can only read these values, so `build` and `apply` check them after the import and warn when they differ from the requested ones. A cycle time other than the default 100 ms then has to be set in the OB properties in TIA Portal.

```powershell
# Compile a single block without TIA Portal
& $tiagen compile-lad examples\demo-conveyor-lad\src\FB_ConveyorZone.lad.json -o .tiagen\FB_ConveyorZone.xml --json

# Export all PLC blocks to SimaticML XML
& $tiagen export-blocks "D:\Projects\Line.ap17" -o .tiagen\exported-lad --json
```

### Hardware

- **Device groups:** `hardware.devices[].group`, e.g. `Line1/Controllers`.
- **S7-1200 signal board:** a module with the field `"parent": "Cpu"`.
- **PROFINET IO system:** `hardware.ioSystems` connects the controller with the IO devices. An IO device takes the subnet mask from its controller; if `ip.mask` of the device (default `255.255.255.0`) is different, `build` reports `DEVICE_SUBNET_MASK_NOT_SET`.
- **CAx / AutomationML:** `hardware.strategy: "Aml"` with an `.aml` file, or the commands `cax export` and `cax import`.

### Technology objects

`technologyObjects` creates an object from the system library (`type` and `version`), from XML (`importXml`) or from a library (`fromMasterCopy`) and sets its parameters. `ifExists: "Update"` changes the parameters of an existing object without creating it again. The version must match the controller: the examples use `PID_Compact` 2.3 for S7-1200 and 2.4 for S7-1500.

### Several controllers and HMI

- `plcs: [...]` configures several CPUs in one manifest; a single `plc` still works.
- `hmis: [...]` supports XML and library imports as well as declarative tags, text lists, templates, popups and screens.
- Screen items: `TextField`, `Rectangle`, `Button`, `IOField`, `SymbolicIOField`, `Switch`.
- Event functions: `ActivateScreen`, `ShowPopupScreen`, `ClosePopup`, `SetBit`, `ResetBit`, `InvertBit`, `SetTag`, `IncreaseTag`, `DecreaseTag`.
- `appearance` changes the colors of an item depending on a tag value.
- `compile: false` skips the compilation of a station.

**Limits:**

- Declarative screens, templates, popups and text lists work only on WinCC Comfort/Advanced. On **WinCC Unified** `tiagen` creates only connections and tags, and reports the skipped sections with the warning `HMI_UNIFIED_SECTION_SKIPPED`.
- `tiagen` does not set the start screen. Choose it in TIA Portal before you compile the panel.

### Global libraries (`.al17`–`.al20`)

1. Declare the libraries in the `libraries` section of the manifest, or use the alias `"ProjectLibrary"` when you work with a `.zap17` template.
2. Read the paths of the `MasterCopies` and the versions of the `Types` with `inspect-library`.
3. Import objects with `libraryImports`, or whole stations with `hardware.devices[].fromMasterCopy`.

### Rebuilding a project from its export

Manifest fields that write back what `export` has saved. The rebuild is confirmed on TIA Portal V17 for an S7-1200 with `PID_Compact`; channel settings, drives and the graphics import have not been tested live yet.

| Field | Effect |
| --- | --- |
| `sources[].kind: "XmlDb"` | Imports a data block from SimaticML, after the UDT sources and before the other external sources. |
| `sources[].afterTechnologyObjects` | Imports after the technology objects, before the OBs. |
| `plcs[].tagTableImports[]` (`file`, `targetGroup`) | Imports tag tables from XML, before `tagTables`. |
| `hardware.devices[].itemSettings[]` (`item`, `attributes`, `channels[]`: `number`, `type`, `ioType`, `attributes`) | Attributes of device items and channels, e.g. analog input settings. `item` is a name or a path from the device. |
| `devices[].itemSettingsFile`, `itemSettingsDevice` | The same settings from the `hardware.json` of an export, optionally from a device with another name. Names, comments, addresses, IP settings, PROFINET names and passwords are not taken from the file. |
| `devices[].drive` (`telegram`: `number`, `startAddressIn`, `startAddressOut`; `parameters[]`: `name`, `value`) | Telegram and parameters of a drive, e.g. `p1120[0]`. |
| `project.graphicsDirectory` | Imports all `*.xml` files of a folder (without subfolders) into the project graphics, before the HMI. Export: scope `graphics`. |

Settings that could not be written are reported as warnings (`HARDWARE_ITEM_NOT_FOUND`, `ATTRIBUTE_NOT_SET`, `DRIVE_PARAMETER_NOT_SET` and similar).

Before a rebuild, check that the export is complete. `EXPORT_ITEMS_SKIPPED` means that TIA Portal did not export some objects, usually inconsistent blocks; `--compile-before-export` helps. `HARDWARE_READ_INCOMPLETE` means that some hardware settings could not be read. `PLC_SOFTWARE_UNITS_NOT_READ` means that the PLC has software units: `tiagen` does not read their blocks, data types and tags, so they are missing in `topology`, `inspect`, `export` and `export-blocks`.

An imported block with automatic numbering whose number is already in use gets the next free number and the warning `BLOCK_RENUMBERED`. OBs and blocks with manual numbering keep their number.

## Working on existing projects

### Topology and export for AI agents

Start with `topology`, then export only the part you need. `--format ai` gives compact JSON with reconstructed LAD and SCL, `raw` the native XML, and `both` gives both.

```powershell
# Networks, devices, roles, IP addresses; --depth tree adds blocks, types and screens
& $tiagen topology "D:\Projects\Line.ap17" --depth summary --json

# One controller: tags, types and a selected block group
& $tiagen export "D:\Projects\Line.ap17" -o .tiagen\ctx-motors --device PLC_1 --plc-tags --plc-types --program-blocks --block-group "02_Equipment/Motors" --format ai --json

# The whole project; compiling in memory unlocks inconsistent blocks and does not save the project
& $tiagen export "D:\Projects\Line.ap17" -o .tiagen\ctx-line --all --compile-before-export --format ai --json

# HMI and SINAMICS Startdrive drives
& $tiagen export "D:\Projects\Line.ap17" -o .tiagen\ctx-hmi-vfd --hmi --vfd --hmi-all --drive-params --format ai --json

# Hardware as CAx / AutomationML
& $tiagen cax export "D:\Projects\Line.ap17" -o .tiagen\line.aml --json
& $tiagen cax import "D:\Projects\Line.ap17" --aml .tiagen\line.aml --option OverwriteTiaDevice --json
```

### Changes (`apply`) and comparison (`diff`)

```powershell
# Preview the changes without opening the project for writing
& $tiagen apply "D:\Projects\Line.ap17" --patch examples\apply-patch-example.json --dry-run --json

# Change with an automatic .zap17 backup
& $tiagen apply "D:\Projects\Line.ap17" --patch examples\apply-patch-example.json --json

# Compare two exports (offline)
& $tiagen diff .tiagen\before .tiagen\after -o .tiagen\diff.md
```

- `apply` accepts `.scl`, `.udt`, `.db`, `.xml` and `.lad.json`, tags, DB start values and parameters of technology objects.
- A patch can also delete: `plc.deleteBlocks`, `hmi.deleteScreens` and `hmi.deletePopups` take lists of names. Screens that still open a deleted popup screen cause a compiler error, so change them first.
- The project is archived before a change; `cax import` and `build` on an existing project do the same. `--no-backup` turns this off, and `--backup <file>` does not overwrite an existing file.
- `--timeout` stops the work at the next safe point and does not save the project.
- `--attach` connects to an open TIA Portal. It refuses when the project has unsaved changes or when it is not clear which instance to use.
- `tiagen` declines questions from TIA Portal and records them in the result.
- Password-protected blocks and Safety blocks (`F_*`) are locked until you pass `--allow-protected` or `--allow-safety`.
- After a compiler error the project is not saved, unless you pass `--save-on-error`.

## MCP server and JSON schemas

- `tiagen mcp` starts a Model Context Protocol server on `stdio` with 10 tools (`tiagen_doctor`, `tiagen_plan`, `tiagen_build`, `tiagen_export` and others).
- An MCP client cannot switch the safeguards off by itself. Changes to Safety blocks and protected blocks and work without a backup need options given when the server starts: `--allow-safety`, `--allow-protected`, `--allow-no-backup`.
- `schemas/` contains the JSON Schemas (Draft-07) of the manifest, the LAD block and the `patch` file. `tiagen schema --kind manifest|lad|patch|all` writes the same schemas.

## Tests on a live TIA Portal

The automated tests do not cover Openness, because GitHub Actions has no TIA Portal. `scripts/e2e-smoke.ps1` runs the full test on an engineering station; guide: [docs/live-tests-on-tia.md](docs/live-tests-on-tia.md).

## Contributing and security

Rules for changes: [CONTRIBUTING.md](CONTRIBUTING.md). Reporting vulnerabilities and the scope of protection: [SECURITY.md](SECURITY.md).

## License

[MIT](LICENSE). License of the embedded Newtonsoft.Json library: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). The `Siemens.Engineering*.dll` libraries belong to Siemens and are not part of the repository or the packages.
