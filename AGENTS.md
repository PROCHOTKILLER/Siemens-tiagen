# AGENTS.md — TiaGen (TIA Portal V17 Generator)

## Knowledge Base
- Before changing anything in `src/TiaGen.Openness/`, read `docs/openness/AGENTS.md` and `docs/openness/CONSTRAINTS.md`.
- Keep `src/TiaGen.Core/` completely free of `Siemens.Engineering.*` references.

## Hard Invariants in This Repo
1. **JIT Isolation:** `src/TiaGen.Cli/Program.cs` must NEVER contain `using Siemens.*` or reference any type from `TiaGen.Openness` that touches `Siemens.Engineering.*` before `OpennessAssemblyLoader.Register(...)` runs. Keep `RunCliHost` marked `[MethodImpl(MethodImplOptions.NoInlining)]`.
2. **CopyLocal = False:** `Siemens.Engineering.dll` references must keep `<Private>false</Private>`.
3. **Transaction Boundary:** Never call `Projects.Create`, `Open`, `OpenWithUpgrade`, `Save`, `SaveAs`, `Close`, `Archive`, `GlobalLibraries.Open/Close`, or `ICompilable.Compile()` inside `ExclusiveAccess.Transaction(...)`.
4. **Absolute Paths:** Always normalize paths via `Path.GetFullPath(...)` before passing `FileInfo` / `DirectoryInfo` to Openness.
5. **CLI Contract:** Every command must support `--json` and return a deterministic `ToolResult` envelope.
