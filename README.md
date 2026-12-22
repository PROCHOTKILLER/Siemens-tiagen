# TiaGen — Generator projektów TIA Portal V17+ (`v1.0.0`)

Deterministyczny generator projektów Siemens **TIA Portal V17** oparty o manifesty JSON oraz oficjalne API **TIA Portal Openness** (`plan` → `build` → `verify` → `inspect` → `inspect-library` → `topology` → `export` → `compile-lad` → `export-blocks`, ustrukturyzowany wynik JSON dla CLI, CI i agentów AI).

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

## Obsługa Bibliotek Globalnych (`.al17`, od `v1.0.0`)

1. Zadeklaruj biblioteki w sekcji `libraries` manifestu (lub użyj wbudowanego aliasu `"ProjectLibrary"` przy pracy z szablonem `.zap17`).
2. Sprawdź dokładne ścieżki `MasterCopies` i wersje `Types` poleceniem `tiagen inspect-library <plik.al17> --json`.
3. Importuj obiekty w `plc.libraryImports` (`Udt`, `TagTable`, `BlockGroup`, `Block`) lub całe stacje sprzętowe przez `hardware.devices[].fromMasterCopy` — wzór znajdziesz w `examples/demo-libraries/manifest.json`.

## Obsługa programów LAD i SimaticML XML (od `v1.0.0`)

TIA Portal Openness nie obsługuje LAD przez `ExternalSources`, dlatego `tiagen` wspiera dwie ścieżki oparte o **SimaticML XML** (`Interface/v5` + `FlgNet/v4`):

1. **Deklaratywny format `.lad.json`** (`kind: "Lad"` / `"LadOb"` w `plc.sources`) — kompilowany offline przez `TiaGen.Core.Lad.LadXmlGenerator` do poprawnego XML dla TIA Portal V17 (styki NO/NC, gałęzie równoległe OR, zbocza `PBox`/`NBox`, komparatory, timery IEC `TON`/`TOF`/`TP`, `Move`, cewki `=`/`S`/`R`, wywołania `FB`/`FC`).
2. **Bezpośredni import i eksport SimaticML `.xml`** (`kind: "Xml"` / `"XmlOb"` oraz komenda `export-blocks`).

```powershell
# Kompilacja offline pojedynczego bloku LAD do SimaticML XML (działa bez TIA Portal)
.\src\TiaGen.Cli\bin\Release\net48\tiagen.exe compile-lad examples\demo-conveyor-lad\src\FB_ConveyorZone.lad.json -o .tiagen\FB_ConveyorZone.xml --json

# Generowanie i kompilacja pełnego projektu LAD (DemoConveyorLad_V17)
.\src\TiaGen.Cli\bin\Release\net48\tiagen.exe build examples\demo-conveyor-lad\manifest.json --json

# Eksport wszystkich bloków PLC z istniejącego projektu .ap17 do SimaticML XML
.\src\TiaGen.Cli\bin\Release\net48\tiagen.exe export-blocks D:\TiaBuilds\DemoConveyorLad_V17\DemoConveyorLad_V17.ap17 -o .tiagen\exported-lad --json
```

## Topologia i selektywny eksport pod agentów AI (od `v1.0.0`)

W projektach wielourządzeniowych (wiele PLC, HMI i falowników VFD w folderach `DeviceGroups`) praca z agentem AI przebiega dwuetapowo:

1. **Rozpoznanie topologii (`topology`)** — listuje podsieci, systemy PROFINET `IoSystem` (relacje Controller ↔ IO-Device), wszystkie urządzenia z ich rolami (`PLC`, `HMI`, `VFD`, `IO`), folderami `DeviceGroups`, adresami IP i strukturą bloków/UDT/tagów:
   ```powershell
   .\src\TiaGen.Cli\bin\Release\net48\tiagen.exe topology D:\TiaBuilds\DemoMieszalnia_V17\DemoMieszalnia_V17.ap17 --depth summary
   .\src\TiaGen.Cli\bin\Release\net48\tiagen.exe topology D:\TiaBuilds\DemoMieszalnia_V17\DemoMieszalnia_V17.ap17 --depth tree --json
   ```

2. **Selektywny eksport (`export`)** — w jednej sesji TIA Portal eksportuje wyłącznie wybrane urządzenia/foldery/bloki w formacie natywnym (`raw`), zwięzłym pod AI (`ai` — automatyczna rekonstrukcja sieci LAD i kodu SCL z SimaticML XML) lub obu jednocześnie (`both`):
   ```powershell
   # Pełny eksport projektu (index.json, hardware.json, plc-tags.json, types, blocks, technology-objects)
   .\src\TiaGen.Cli\bin\Release\net48\tiagen.exe export D:\TiaBuilds\DemoConveyorLad_V17\DemoConveyorLad_V17.ap17 -o .tiagen\ctx-lad --all --format both --json

   # Precyzyjny wycinek dla agenta AI (tylko 1 sterownik, tagi i 1 podgrupa bloków w lekkim formacie AI)
   .\src\TiaGen.Cli\bin\Release\net48\tiagen.exe export D:\TiaBuilds\DemoMieszalnia_V17\DemoMieszalnia_V17.ap17 -o .tiagen\ctx-motors --device PLC_Mieszalnia_1 --plc-tags --plc-types --program-blocks --block-group "02_Equipment/Motors" --format ai --json
   ```

   # Eksport starszego/edytowanego projektu z kompilacją w pamięci (odblokowuje bloki oznaczone jako niespójne, bez nadpisywania pliku .ap17)
   .\src\TiaGen.Cli\bin\Release\net48\tiagen.exe export "D:\Projekty\Linia.ap17" -o .tiagen\ctx-linia --all --compile-before-export --format ai --json

   # Eksport HMI (tagi, połączenia, ekrany, skrypty VB, listy tekstowe) i falowników SINAMICS Startdrive (telegramy + parametry)
   .\src\TiaGen.Cli\bin\Release\net48\tiagen.exe export "D:\Projekty\Linia.ap17" -o .tiagen\ctx-hmi-vfd --hmi --vfd --hmi-all --drive-params --format ai --json

   # Eksport / import topologii sprzętowej CAx / AutomationML (.aml)
   .\tiagen.exe cax export "D:\Projekty\Linia.ap17" -o .tiagen\linia.aml --json
   .\tiagen.exe cax import "D:\Projekty\Linia.ap17" --aml .tiagen\linia.aml --option OverwriteTiaDevice --json
   .\tiagen.exe export "D:\Projekty\Linia.ap17" -o .tiagen\ctx-cax --cax --json

### Rozszerzony kompilator LAD/FBD oraz Technology Objects (`v1.0.0`)
- Kompilacja `.lad.json` do SimaticML XML (`FlgNet/v4`): `no`, `nc`, `not`, `and`, `or`, `p_trig`, `n_trig`, `cmp`, `in_range`, `out_range`, `coil`, `ncoil`, `set`, `reset`, `sr`, `rs`, `ton`, `tof`, `tp`, `tonr`, `ctu`, `ctd`, `ctud`, `move`, `add`, `sub`, `mul`, `div`, `mod`, `convert`, `norm_x`, `scale_x`, `call` oraz łańcuchy `EN/ENO` (`then`).
- Generowanie obiektów technologicznych (`plc.technologyObjects`): tworzenie z biblioteki systemowej (`type` + `version`, np. `PID_Compact` `2.4`, `PID_Temp` `1.2`, `TO_PositioningAxis` `6.0`), import z XML (`importXml`) lub `fromMasterCopy` oraz nadpisywanie parametrów (`parameters`) i zagnieżdżonych `StartValue`.

### Multi-PLC, grupy urządzeń i generowanie HMI (`v1.0.0`)
- **`hardware.devices[].group`:** tworzenie zagnieżdżonych folderów `DeviceUserGroup` (np. `Line1/Controllers`, `Line1/HMI`) spójnych z `tiagen topology`.
- **Multi-PLC (`plcs: [...]`):** konfiguracja wielu sterowników PLC w jednym manifeście (z zachowaniem pełnej zgodności wstecznej z pojedynczym `plc`), niezależnymi przestrzeniami nazw tagów i łączną kompilacją wszystkich CPU.
- **Generowanie i import HMI (`hmis: [...]`):** obsługa WinCC Comfort/Advanced (`HmiTarget`) oraz WinCC Unified (`HmiSoftware`) — import XML (`Connection`, `TagTable`, `Tag`, `Screen`, `Template`, `Popup`, `Script`, `TextList`, `Cycle`, `Graphic`), `libraryImports` oraz deklaratywne `tagTables`, `textLists` i `screens` (kompilowane do SimaticML XML na Comfort/Advanced lub tworzone natywnie na Unified), import `Slidein`/`GraphicList` oraz flaga `compile: false` per PLC/HMI. Zobacz `examples/multi-plc-hmi-manifest.json`.

### Przyrostowa praca na istniejących projektach (`tiagen apply` i `tiagen diff`, `v1.0.0`)
- **`tiagen apply <projekt.ap17>`:** aktualizacja pojedynczych bloków (`.scl`, `.udt`, `.db`, `.xml`, `.lad.json`), tagów PLC/HMI, wartości `StartValue` w DB oraz parametrów TO bez pisania pełnego manifestu. Automatycznie tworzy backup `.zap17` przed zmianą (`--no-backup` aby pominąć), chroni bloki **Know-How Protected** i **Safety (`F_*`)** (`--allow-protected` / `--allow-safety`) oraz wstrzymuje zapis projektu przy błędzie kompilacji (`--save-on-error` aby wymusić). Zobacz `examples/apply-patch-example.json`.
- **`tiagen diff <export_A> <export_B>`:** 100% offline'owe porównanie dwóch katalogów z `tiagen export` — wykrywa zmiany sprzętu (`hardware.json`), tagów PLC/HMI, parametrów napędów SINAMICS oraz generuje skrócony unified diff dla bloków SCL/LAD/UDT/DB i ekranów HMI (`-o raport.md`, `--exit-code`, `--json`).

### Serwer MCP, schematy JSON i wsparcie TIA V17–V20 (`v1.0.0`)
- **Serwer MCP (`tiagen mcp`):** uruchamia serwer Model Context Protocol (JSON-RPC 2.0 po `stdio`) z 10 narzędziami (`tiagen_doctor`, `tiagen_plan`, `tiagen_compile_lad`, `tiagen_topology`, `tiagen_export`, `tiagen_diff`, `tiagen_build`, `tiagen_apply`, `tiagen_verify`, `tiagen_capabilities`). Gotowe konfiguracje znajdują się w `examples/mcp/`.
- **Formalne schematy JSON Draft-07 (`schemas/`):** `manifest.schema.json`, `lad.schema.json` oraz `apply-patch.schema.json` — dostępne też bezpośrednio z CLI przez `tiagen schema --kind manifest|lad|patch|all [-o <dir>]`.
- **TIA Portal V17–V20 (jeden plik binarny przez Siemens LTS PublicAPI):** `tiagen.exe` automatycznie dopasowuje zgodną ABI bibliotekę `PublicAPI\V17` wewnątrz instalacji Portal V17, V18, V19 i V20, wnioskuje wersję z `--tia`, rozszerzenia `.ap17`–`.ap20` lub pola `tia.majorVersion` w manifeście, wspiera `setup whitelist --tia all`, `--tia-api-dir` / `TIAGEN_TIA_API_DIR` oraz odporną obsługę UMAC/Legacy Access Control w V19–V20.
- **Usprawnienia produkcyjne:** `ifExists: "Update"` dla aktualizacji parametrów istniejących Technology Objects w miejscu, `tiagen apply --dry-run` i `--timeout <sec>`, ochrona UDT oraz semantyczny diff per-blok dla `blocks-summary.json`.
