# Changelog

All notable changes to **TiaGen** are documented in this file.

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
