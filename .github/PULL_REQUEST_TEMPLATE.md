## Scope of changes

<!-- Describe what was changed and why. The target branch is test. -->

## Verification

- [ ] `dotnet test tests\TiaGen.Core.Tests\TiaGen.Core.Tests.csproj -c Release`
- [ ] New messages exist in English, German and Polish
- [ ] For changes in `TiaGen.Openness` or `TiaGen.Cli`: `scripts/e2e-smoke.ps1` on a machine with TIA Portal (state the version)

## Risks and impact

<!-- List changes to the manifest or .lad.json format, JSON output, diagnostic codes, exit codes or command line options. -->
