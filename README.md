# TiaGen — Generator projektów TIA Portal V17+ (`v0.3.0`)

Deterministyczny generator projektów Siemens **TIA Portal V17** oparty o manifesty JSON oraz oficjalne API **TIA Portal Openness** (`plan` → `build` → `verify` → `inspect` → `inspect-library`, ustrukturyzowany wynik JSON dla CLI, CI i agentów AI).

## Architektura

- **`src/TiaGen.Core` (`netstandard2.0`)** — zero zależności od `Siemens.Engineering.dll`. Modele manifestu JSON, walidator offline (nazwy TIA, kolizje slotów i adresów I/O, weryfikacja bezpieczeństwa CPU V17, walidacja bibliotek `.al17` i importów, brakujące źródła), planista `ProjectPlanner` i kontrakt `ToolResult`.
- **`src/TiaGen.Openness` (`net48`)** — host wykonawczy Openness V17: wykrywanie DLL z rejestru, `AssemblyResolve`, `WhitelistManager` (SHA-256 + `InvariantCulture`), `TiaSession` (`SearchInProject = false`, handlery `Confirmation`/`Notification`/`Disposed`), `GlobalLibraryRegistry` (`MasterCopies` i wersjonowane `Types`), `BuildOrchestrator` z 4-fazową granicą transakcji, kompilator oraz inspektory projektu i bibliotek.
- **`src/TiaGen.Cli` (`net48`)** — aplikacja konsolowa (`tiagen.exe`) z izolacją JIT w `Program.cs` (`[STAThread]`, `[MethodImpl(NoInlining)]`).
- **`tests/TiaGen.Core.Tests` (`net8.0`)** — testy jednostkowe warstwy `Core` (uruchamiane również automatycznie w GitHub Actions na Linuxie bez TIA Portal).

## Wymagania na maszynie inżynierskiej (TIA Portal V17)

1. Windows 64-bit z zainstalowanym **TIA Portal V17** oraz opcją **TIA Portal Openness V17**.
2. Bieżący użytkownik Windows dodany do lokalnej grupy **`Siemens TIA Openness`** (po dodaniu wymagane ponowne zalogowanie).
3. **.NET 8 SDK** oraz **.NET Framework 4.8 Developer Pack** (Visual Studio nie jest wymagane).

## Szybki start

```powershell
# 1. Testy offline warstwy Core (działa również bez TIA Portal)
dotnet test tests\TiaGen.Core.Tests\TiaGen.Core.Tests.csproj

# 2. Kompilacja pełnej solucji (na maszynie z TIA Portal V17)
dotnet build TiaGen.sln -c Release

# Jeśli TIA Portal V17 jest w niestandardowej ścieżce:
dotnet build TiaGen.sln -c Release -p:TiaOpennessApiDir="D:\Siemens\Portal V17\PublicAPI\V17"

# 3. Sprawdzenie środowiska Openness V17
.\src\TiaGen.Cliin\Release
et48	iagen.exe doctor --json

# 4. Aktualizacja Whitelist Openness (wymaga uprawnień Administratora; powtarzać po rekompilacji tiagen.exe)
Start-Process -FilePath ".\src\TiaGen.Cliin\Release
et48	iagen.exe" -ArgumentList "setup", "whitelist", "--tia", "17" -Verb RunAs -Wait

# 5. Walidacja i planowanie offline
.\src\TiaGen.Cliin\Release
et48	iagen.exe plan examples\demo-zbiornik\manifest.json -o .tiagen\stage --json

# 6. Generowanie i kompilacja projektu (headless)
.\src\TiaGen.Cliin\Release
et48	iagen.exe build examples\demo-zbiornik\manifest.json --json

# 7. Inspekcja projektu (.ap17) lub biblioteki globalnej (.al17)
.\src\TiaGen.Cliin\Release
et48	iagen.exe inspect D:\TiaBuilds\DemoZbiornik_V17\DemoZbiornik_V17.ap17 --json
.\src\TiaGen.Cliin\Release
et48	iagen.exe inspect-library D:\TiaLibraries\CompanyStd\CompanyStd.al17 --json
```

## Obsługa Bibliotek Globalnych (`.al17`, od `v0.3.0`)

1. Zadeklaruj biblioteki w sekcji `libraries` manifestu (lub użyj wbudowanego aliasu `"ProjectLibrary"` przy pracy z szablonem `.zap17`).
2. Sprawdź dokładne ścieżki `MasterCopies` i wersje `Types` poleceniem `tiagen inspect-library <plik.al17> --json`.
3. Importuj obiekty w `plc.libraryImports` (`Udt`, `TagTable`, `BlockGroup`, `Block`) lub całe stacje sprzętowe przez `hardware.devices[].fromMasterCopy` — wzór znajdziesz w `examples/demo-libraries/manifest.json`.
