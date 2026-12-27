# Contributing

Open pull requests against **`test`**. `main` holds released code only.

## Before you start

Open an issue first when a change concerns the manifest or `.lad.json` format, the `--json` output, or the protection of Safety and Know-How blocks.

## Code rules

- C# 10. `TiaGen.Core` (`netstandard2.0`) must not reference Siemens assemblies; everything that needs them belongs in `TiaGen.Openness` (`net48`).
- Compiler and analyzer warnings are errors in `TiaGen.Core`. A rule may be switched off only in `.editorconfig`, with a reason.
- Compare strings with an explicit `StringComparison` and format numbers with `CultureInfo.InvariantCulture`.
- Never hide a failed change: a setting that could not be applied has to appear in the result.
- Comments are in English and explain why, not what. Longer explanations start with a tag from [AGENTS.md](AGENTS.md), section 2.
- A message for people is a key in `src/TiaGen.Core/Resources/` with its English, German and Polish text. Codes, options and JSON names are never translated.
- A new manifest field needs its model, its validation, its schema in `schemas/` and a test.

The rules for generated SimaticML and HMI XML are in [AGENTS.md](AGENTS.md).

## Tests

```powershell
dotnet test tests\TiaGen.Core.Tests\TiaGen.Core.Tests.csproj -c Release
```

They need the .NET 10 SDK and no TIA Portal. CI cannot compile `TiaGen.Openness` and `TiaGen.Cli`, so a change there also needs a run of `scripts/e2e-smoke.ps1` on a machine with TIA Portal.

## Never commit

- `Siemens.*.dll` or excerpts from Siemens manuals,
- customer projects, plant, device or person names, real IP addresses, passwords,
- `.tiagen/` and `projects/`.
