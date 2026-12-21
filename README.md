# TiaGen — Generator projektów TIA Portal V17 (Sprint 1 Starter)

Deterministyczny generator projektów Siemens **TIA Portal V17** oparty o oficjalne API **TIA Portal Openness**, wzorowany na architekturze `visilogic-vlgen` (`plan` → `build` → `verify` → `inspect`, ustrukturyzowany wynik JSON dla CLI, CI i agentów AI).

## Architektura

- **`src/TiaGen.Core` (`netstandard2.0`)** — zero zależności od `Siemens.Engineering.dll`. Modele manifestu JSON, walidator offline (nazwy TIA, kolizje slotów i adresów I/O, brakujące pliki źródeł), planista `ProjectPlanner` i kontrakt `ToolResult`.
- **`src/TiaGen.Openness` (`net48`)** — host wykonawczy Openness V17: wykrywanie DLL z rejestru, `AssemblyResolve`, `WhitelistManager` (SHA-256), `TiaSession` (`SearchInProject = false`, handlery `Confirmation`/`Notification`/`Disposed`), `BuildOrchestrator` z 4-fazową granicą transakcji, kompilator i inspektor projektu.
- **`src/TiaGen.Cli` (`net48`)** — aplikacja konsolowa (`tiagen.exe`) z izolacją JIT w `Program.cs` (`[STAThread]`, `[MethodImpl(NoInlining)]`).
- **`tests/TiaGen.Core.Tests` (`net8.0`)** — testy jednostkowe warstwy `Core` (działają bez zainstalowanego TIA Portal).

## Wymagania na maszynie z TIA Portal V17

1. Windows 64-bit z zainstalowanym **TIA Portal V17** oraz opcją **TIA Portal Openness V17**.
2. Bieżący użytkownik Windows dodany do lokalnej grupy **`Siemens TIA Openness`** (po dodaniu wymagane ponowne zalogowanie).
3. .NET Framework 4.8 Developer Pack + Visual Studio 2022 / MSBuild lub .NET SDK.

## Szybki start

```powershell
# 1. Zbuduj solucję (na maszynie z TIA Portal V17)
dotnet build TiaGen.sln -c Release

# Jeśli TIA Portal V17 jest w niestandardowej ścieżce:
dotnet build TiaGen.sln -c Release -p:TiaOpennessApiDir="D:\Siemens\Portal V17\PublicAPI\V17"

# 2. Uruchom testy offline warstwy Core (działa także bez TIA Portal)
dotnet test tests/TiaGen.Core.Tests/TiaGen.Core.Tests.csproj

# 3. Sprawdź środowisko Openness V17
.\src\TiaGen.Cli\bin\Release\net48\tiagen.exe doctor --json

# 4. (Opcjonalnie, jako Administrator) Dodaj tiagen.exe do Whitelist Openness
.\src\TiaGen.Cli\bin\Release\net48\tiagen.exe setup whitelist --tia 17

# 5. Walidacja i planowanie offline (bez uruchamiania TIA Portal)
.\src\TiaGen.Cli\bin\Release\net48\tiagen.exe plan examples\demo-zbiornik\manifest.json -o .tiagen\stage --json

# 6. Wygenerowanie i skompilowanie projektu w TIA Portal V17 (headless)
.\src\TiaGen.Cli\bin\Release\net48\tiagen.exe build examples\demo-zbiornik\manifest.json --json

# 7. Podgląd z GUI lub inspekcja istniejącego projektu
.\src\TiaGen.Cli\bin\Release\net48\tiagen.exe build examples\demo-zbiornik\manifest.json --ui
.\src\TiaGen.Cli\bin\Release\net48\tiagen.exe inspect D:\TiaBuilds\DemoZbiornik\DemoZbiornik.ap17 --json
```

## Połączenie z bazą wiedzy Openness

Rozpakuj wcześniej wygenerowaną paczkę `tia-openness-agent-docs.zip` do katalogu głównego tego repozytorium (utworzy folder `docs/openness/`), a następnie uruchom `docs/openness/scripts/DumpOpennessApi.cs`, aby wygenerować `docs/openness/api-reference/` bezpośrednio z lokalnego `Siemens.Engineering.dll` V17.
