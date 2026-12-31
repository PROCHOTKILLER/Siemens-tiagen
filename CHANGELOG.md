# Changelog

All notable changes to **TiaGen** are documented in this file.

## [1.3.0] - Unreleased

### Added
- **`apply` deletes HMI screens.** A patch accepts `hmi.deleteScreens` and `hmi.deletePopups` with the names of screens and popup screens. On WinCC Comfort/Advanced they are found in any folder. They are deleted before the other HMI changes of the patch. A name that does not exist gives the warning `APPLY_DELETE_NOT_FOUND`, as for `deleteBlocks`. The V17 manual documents deleting screens, but not popup screens; if TIA Portal does not support it, `apply` stops with a message and leaves the project unchanged. Not yet tested on a live TIA Portal.

## [1.2.0] - 2026-12-31
Command names, options, existing diagnostic codes, exit codes and the manifest format are unchanged. **The spelling of JSON names in the output has changed**, see below. The live test on TIA Portal V17 passes (28 of 28 steps), including moving an IO device to another controller. A manual check in TIA Portal confirmed that both controllers of that project compile and that the moved device has the PROFINET name and number from the manifest. The live test does not trigger the warnings `PLC_SOFTWARE_UNITS_NOT_READ` and `DEVICE_SUBNET_MASK_NOT_SET`.

### Incompatible changes
- **All names in JSON output are camelCase**: the `--json` result, the MCP answers, `plan.json` and the exported JSON files. `Ok` is now `ok`, `Diagnostics` is `diagnostics`, `Rungs` is `rungs`. They used to be a mix of PascalCase and camelCase. Values, and names that come from TIA Portal (attributes, interface sections, event parameters), are unchanged. Readers that distinguish upper and lower case (Python, JavaScript, `jq`) have to be adapted; PowerShell scripts work without a change.
- `diff` still reads exports from older versions and compares them with new ones.

### Added
- **Messages in English, German and Polish.** The language comes from `--lang en|de|pl`, then `TIAGEN_LANG`, then the Windows display language, then English. An unsupported `--lang` value is a usage error (exit code 1). Generated files, Markdown reports, schemas and MCP tool descriptions stay English. The translations are embedded, so `tiagen.exe` is still a single file.
- **JSON result:** `schemaVersion`, `tool`, `version` and `language`; `capabilities` lists the supported languages.
- **Warning `PLC_SOFTWARE_UNITS_NOT_READ`** in `topology`, `inspect`, `export` and `export-blocks`. `tiagen` does not read the content of software units, and until now the result did not say so. `topology` lists their names in `plc.softwareUnits`.
- **`scripts/e2e-smoke.ps1`** checks the languages in its last step and runs `tiagen` in English, so logs from different stations can be compared. Three new steps build two IO systems with the same name and move an IO device between them.
- `CODEOWNERS`, a bug report form and a pull request template.

### Fixed
- **Projects with several controllers whose IO systems have the same name.** TIA Portal calls them all "PROFINET IO-System" by default. `topology` and `hardware.json` merged them into one, with the wrong controller for some IO devices. IO systems are now told apart by the TIA Portal object.
- **`build` left an IO device at its old controller** when the IO system of the new controller had the same name.
- **`build` with `OpenExisting` failed on an IO device that already belongs to an IO system** (`TIA_NOT_SUPPORTED`, `set_SubnetMask`), when the manifest has an `ip` section for it. Such a device takes the mask from its IO controller, so `build` no longer writes it there. If the mask differs from the manifest in the end, the result has the new warning `DEVICE_SUBNET_MASK_NOT_SET`.

### Changed
- **On a German or Polish Windows** the messages are no longer English by default. Scripts should check `code`, or set `TIAGEN_LANG=en`.
- **`--json` with redirected output** writes characters outside ASCII as `\uXXXX`. They used to be damaged when the reading program assumed another code page.
- **README and the guide for live tests** are in English; the guide is now `docs/live-tests-on-tia.md`. The example `demo-zbiornik` is now `demo-tank`.
- **CI** can be started by hand, stops an outdated run and has a time limit.

## [1.1.0] - 2026-12-26
The 1.0.0 features pass the live test on TIA Portal V17. Of the new features, `max`, `limit`, array indexes, bit slices, the startup OB, signal boards and the cyclic OB with `PID_Compact` build and compile there without errors. The generated WinCC Comfort panel (tags, text list, template, popup, two screens with buttons, I/O fields, switch, events and appearance) imports there, an export of the result contains everything the manifest declares, and the panel compiles without errors once a start screen is chosen. The changes to input checks, project safety and code structure listed below pass the same test, including the backup before `apply`.

Rebuilding a project from its export is confirmed on V17 for an S7-1200 with `PID_Compact`: the rebuilt project compiles without errors, its export is complete and matches the source apart from the intended changes, and device settings are written back both from `hardware.json` and from the manifest.

**Not covered by the live test:** channel attributes (V17 lists 53 channels for the S7-1200 in the test, none with a writable attribute), Windows 7, drives (`devices[].drive`), importing project graphics, `--attach`, an expired `--timeout`, replacing an existing project with `CreateOrOverwrite`, the backup before `cax import` and `build`, declining questions from TIA Portal, `SetTag`, `InvertBit`, output-only symbolic I/O fields and a cycle time other than the default 100 ms (see `docs/live-tests-on-tia.md`).

### Added
- **Rebuilding a project from its export:**
  - Source kind `XmlDb` imports a data block from SimaticML, after UDT sources and before the other external sources.
  - `sources[].afterTechnologyObjects` imports a block after the technology objects it refers to, before the OBs.
  - `plcs[].tagTableImports` imports PLC tag tables from SimaticML, after library imports and before `tagTables`.
  - `hardware.json` of the export carries `path`, `attributes` and `channels` for device items; `devices[].itemSettings`, `itemSettingsFile` and `itemSettingsDevice` write them back. Names, comments, addresses, IP settings, PROFINET names and passwords are never taken from the file.
  - `devices[].drive` sets the telegram and parameters of a drive object.
  - Export scope `graphics` (part of the full export) and `project.graphicsDirectory` for the import.
- **Warnings for an incomplete export:** `EXPORT_ITEMS_SKIPPED` when TIA Portal refused to export an object, e.g. an inconsistent block, and `HARDWARE_READ_INCOMPLETE` when device settings could not be read.
- **Warning `HMI_OBJECTS_NOT_EXPORTABLE`** when WinCC Comfort screens are exported.
- **Interactive HMI items (WinCC Comfort/Advanced):** `Button`, `IOField`, `SymbolicIOField` and `Switch` with tag bindings, range-based `appearance` colors and `events` (`ActivateScreen`, `ShowPopupScreen`, `ClosePopup`, `SetBit`, `ResetBit`, `InvertBit`, `SetTag`, `IncreaseTag`, `DecreaseTag`).
- **Declarative HMI `templates` and `popups`**, plus `screens[].template` to link a screen to its template.
- **LAD instructions** `max`, `min` and `limit`, indexed array access (`DB.Arr[DB.Idx].Member`) and bit slices (`#Word.%X0`).
- **System FB calls** (`blockType: "SystemFB"` with `version`), e.g. `PID_Compact`.
- **Cyclic interrupt and startup OBs** from `.lad.json`, with `cyclicTimeUs` and `phaseOffsetUs`.
- **S7-1200 signal boards:** `modules[].parent: "Cpu"`.
- **Example `examples/demo-heating-zone`** covering the features above.
- **Tests** that plan or compile the shipped examples, check them against the JSON schemas and compare the reported version with `Directory.Build.props`.
- **Backup** before `cax import` and before `build` on an existing project (`--backup <path>` for `cax import`, `--no-backup` for both).
- **`doctor` reports the Windows and .NET Framework versions** (`WindowsVersion`, `DotNetFrameworkVersion`). A version older than 4.8 gives a warning and "not ready"; Windows 7 gives a warning only.
- **Windows 7 notes** in the README and steps for a live test in `docs/live-tests-on-tia.md`. `scripts/e2e-smoke.ps1` states that it needs PowerShell 5.1.
- `SECURITY.md`, `CONTRIBUTING.md`, `CODE_OF_CONDUCT.md`, `THIRD-PARTY-NOTICES.md` and `.editorconfig`.

### Changed
- **Strict input (breaking):** unknown command line options, options without a value, unknown JSON fields, `null` in a list, and unknown `accessLevel` or `masterSecretMode` values are errors. They used to be ignored, so `apply --dry-rn` changed the project.
- **MCP permissions (breaking):** `allowSafety`, `allowProtected` and `backup: false` need a server started with `--allow-safety`, `--allow-protected` or `--allow-no-backup`.
- **`build` with `CreateOrOverwrite`** moves the existing project aside as `<folder>.previous-<stamp>` and removes it only after the new project is saved. A folder that is not a TIA project is refused.
- **`apply --timeout`** stops at the next safe point without saving, instead of reporting an error while the work went on.
- **`--attach`** refuses a project with unsaved changes and an ambiguous choice of TIA Portal instances. Questions from TIA Portal are declined and recorded in the result.
- **AI export:** a counter whose output is not used in the rung lists its `CU`, `CD`, `R` and `LD` conditions.
- **`verify`** message paths start with the device name.
- **`ip.router`** is gone from the manifest schema, because it never had any effect.
- **Release script:** publishes only from a clean, pushed `main` with green CI, no longer pushes the branch, packs the licences and writes ZIP entries with `/`. `PathMap` keeps local paths out of `tiagen.exe`.
- **Tests and CI run on .NET 10,** because support for .NET 8 has ended. Building the solution needs the .NET 10 SDK. Newtonsoft.Json is 13.0.4.
- **Code structure:** one type per file, smaller classes, shared command handling for the CLI and MCP. Analyzer and compiler warnings are errors in `TiaGen.Core`.
- **`scripts/e2e-smoke.ps1` rewritten:** records every step instead of stopping at the first failure, no longer depends on drive `D:`, refuses an outdated `tiagen.exe`, builds the 1.1.0 example in three variants, builds one of them again from its own export and compares the two, fails a step whose export is incomplete, and packs masked logs and exports into one ZIP. `-Only Zone` repeats just the 1.1.0 example. Between steps it waits for the TIA Portal process to exit, and it repeats a build once after a TIA Portal crash, but not after a rejected import; the first failure stays in the results. The log of a failed build also lists leftover Siemens processes and related Windows application errors.
- **Fatal TIA Portal errors** list the exception type and inner exceptions, and failed `build` and `apply` results include the TIA Portal notifications.
- **README** rewritten; guide for live tests added in `docs/live-tests-on-tia.md`.

### Security
- Passwords from a manifest are masked in plans, logs and MCP answers.
- A block whose Safety or Know-How state cannot be read counts as protected.

### Fixed
- **A compilation that TIA Portal aborts** counts as failed. TIA Portal can report it with 0 errors, so `build`, `apply` and `verify` used to report success. The console output lists the first compiler errors.
- **Imported blocks with a number that is already in use:** a block with automatic numbering gets the next free number, with the warning `BLOCK_RENUMBERED`. TIA Portal otherwise keeps the duplicate and refuses to compile. OBs and blocks with manual numbering keep their number.
- **`diff`** reports a file it cannot read as an incomplete comparison (exit code 1) instead of "no differences", and it now compares `hardware.json`.
- **Settings that could not be applied** give a warning instead of disappearing.
- **`schemas/lad.schema.json`** describes the real `.lad.json` format.
- **MCP server:** `Content-Length` counts bytes, and a malformed request no longer ends the server.
- An existing `--backup` file is no longer deleted. Output files are written completely or not at all.
- **LAD `max`, `min`, `limit`** are written as the versioned library instructions `MAX`, `MIN` and `LIMIT`. TIA Portal V17 rejected the previous form ("ENO cannot be deactivated for the 'Max' instruction").
- **Cyclic OBs:** `CyclicTime` and `PhaseOffset` are no longer written to the XML, because TIA Portal V17 rejects the import ("Missing 'ReadOnly' XML attribute for the 'CyclicTime' attribute"). `build` and `apply` read the values after the import, set them where TIA Portal allows it and warn when they differ from the request (`Data.cyclicTimings`).
- **LAD OBs with a fixed number** (`TimeErrorInterrupt`, `DiagnosticErrorInterrupt`, `PullOrPlugOfModules`, `RackOrStationFailure` and the other types with a read-only `AutoNumber`): the attribute is no longer written to the XML, because TIA Portal V17 rejects the import ("Missing XML attribute 'ReadOnly' for attribute 'AutoNumber'").
- **LAD:** wires of unconnected input pins list `OpenCon` first, as in TIA Portal exports.
- **HMI tags:** `Coding` is written (`IEEE754Float` for `Real` and `LReal`, otherwise `Binary`). Without it TIA Portal V17 rejects every `Real` tag ("Coding is not possible for used data type"). `HmiDataType` now names the WinCC type, e.g. `UInt` for `Word`, `DInt` for `Time` and `WString` for `String`, and strings default to a length of 254 instead of 10.
- **HMI `IOField`:** `FlashingOnLimitViolation` is no longer written, because TIA Portal has it only on symbolic I/O fields and switches. `SymbolicIOField` includes `TextOff` and `TextOn`, as in exports.
- **HMI `SetTag`, `IncreaseTag`, `DecreaseTag`:** the first parameter is named `Tag` and numeric values use `System.Double`, as in WinCC exports.
- **CI:** every run failed at checkout because the repository uses the SHA-256 object format; `actions/checkout` is now v7. JSON files and PowerShell syntax are checked as well.
- `--version`, `--help` and `doctor` take the version from the assembly instead of a hard-coded `1.0.0`.
- README commands contained control characters in place of `\b`, `\n` and `\t`.

### Known limitations
- The Siemens manuals for V17 and V18 list `CyclicTime` and `PhaseOffset` as read-only, although V17 reports both as writable. Setting a cycle other than the TIA Portal default (100 ms) is untested; if TIA Portal refuses, TiaGen warns and the cycle has to be set in the OB properties.
- Declarative screens, templates, popups and text lists are skipped on WinCC Unified, with the warning `HMI_UNIFIED_SECTION_SKIPPED`.
- The start screen of a panel is not set; choose it in TIA Portal before compiling the HMI.
- Rebuilding a project with `itemSettingsFile` reports `ATTRIBUTE_NOT_SET` for `OverwriteDeviceNames` when `DeviceReplacementWithoutExchangeableMedium` is off, because TIA Portal accepts the first setting only when the second is on.

## [1.0.0] - 2026-12-22
### Added
- **Built-in MCP Server (`tiagen mcp`):** JSON-RPC 2.0 server over `stdio` exposing 10 tools (`tiagen_doctor`, `tiagen_capabilities`, `tiagen_plan`, `tiagen_compile_lad`, `tiagen_diff`, `tiagen_topology`, `tiagen_export`, `tiagen_build`, `tiagen_apply`, `tiagen_verify`) with ready-to-use configs for Claude Desktop/Code, Cursor, and VS Code Copilot (`examples/mcp/`).
- **Formal Draft-07 JSON Schemas:** `schemas/manifest.schema.json`, `schemas/lad.schema.json`, and `schemas/apply-patch.schema.json`, plus `tiagen schema --kind manifest|lad|patch|all [-o <path>]`.
- **TIA Portal V17-V20 Support (Single-Binary LTS):** ABI-safe LTS PublicAPI resolution (`Portal V18/V19/V20\PublicAPI\V17`), automatic version inference from `--tia`, `.ap17`-`.ap20`/`.al17`-`.al20`, or manifest `majorVersion`, `setup whitelist --tia all`, `--tia-api-dir` / `TIAGEN_TIA_API_DIR` override, V19/V20 UMAC security resilience, zero-config V18-V20 `Directory.Build.props` discovery, and `--version` / `-v`.
- **In-Place Technology Object Updates:** `ifExists: "Update"` updates parameters on an existing Technology Object without deleting/recreating it.
- **Incremental Apply Safety & Ergonomics:** `tiagen apply --dry-run` offline preview, `--timeout <sec>` STA execution guard, and Know-How Protection checks for PLC UDT/types.
- **Per-Block Semantic Diff:** `tiagen diff` breaks down `blocks-summary.json` and `plc-types.json` by individual block/UDT name for crisp change reports.
- **CI & Verification:** GitHub Actions workflow (`.github/workflows/ci.yml`), live TIA smoke-test script (`scripts/e2e-smoke.ps1`), and MIT `LICENSE`.

## [0.9.0] - 2026-12-22
### Added
- **`tiagen apply`:** incremental patching of existing TIA projects (CLI flags + `patch.json`) with automatic `.zap` backup, Know-How & Safety (`F_*`) block guards, and compile-before-save protection.
- **`tiagen diff`:** offline semantic + unified diff between two `tiagen export` directories with Markdown/JSON output and `--exit-code`.

## [0.8.0] - 2026-12-22
### Added
- Multi-PLC manifest builds (`plcs: [...]`) with per-CPU compilation and merged diagnostics.
- Nested `DeviceUserGroup` folders via `hardware.devices[].group`.
- HMI generation & import (`hmis: [...]`) for WinCC Comfort/Advanced (`HmiTarget`) and WinCC Unified (`HmiSoftware`), including declarative `tagTables`, `textLists`, `screens`, `xmlImports`, `libraryImports`, and per-station `compile` toggle.

## [0.7.0] - 2026-12-22
### Added
- Technology Object provisioning (`PID_Compact`, `PID_Temp`, `TO_SpeedAxis`, `TO_PositioningAxis`, XML import, MasterCopy) with nested `Interface` parameter overrides.
- Extended declarative LAD compiler (`SR`, `RS`, `TOF`, `TP`, `CTU`, `CTD`, `CTUD`, `Move`, `Eq`/`Ne`/`Gt`/`Ge`/`Lt`/`Le`, `InRange`/`OutRange`, `Add`/`Sub`/`Mul`/`Div`, `NormX`, `ScaleX`).

## [0.6.0] - 2026-12-21
### Added
- PROFINET IO-System creation & IO-Device linking (`hardware.ioSystems`).
- Standalone & manifest-integrated CAx / AutomationML (`.aml`) hardware import/export (`tiagen cax export|import`).
- Expanded HMI/VFD export scopes (`--hmi-alarms`, `--cax`, `--include-readonly-drive-params`).

## [0.1.0 - 0.5.0]
- Core Openness host (`doctor`, `setup whitelist`, `plan`, `build`, `verify`, `inspect`, `inspect-library`, `topology`, `export`, `compile-lad`), Global Libraries, SCL/UDT/DB/LAD generation, and portable single-file build pipeline.
