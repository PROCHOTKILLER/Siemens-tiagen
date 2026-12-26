# TiaGen — generator projektów TIA Portal V17–V20

Generator projektów Siemens **TIA Portal** oparty na manifestach JSON i oficjalnym API **TIA Portal Openness**. Jeden plik `tiagen.exe` tworzy projekty (sprzęt, PLC, HMI), zmienia istniejące, eksportuje je w zwięzłej postaci dla agentów AI i porównuje eksporty. Każde polecenie może zwrócić wynik w JSON (`--json`), z myślą o CI i agentach.

Historia wersji: [CHANGELOG.md](CHANGELOG.md). Zasady pracy w repozytorium i przebieg pracy agentów AI: [AGENTS.md](AGENTS.md).

## Architektura

- **`src/TiaGen.Core` (`netstandard2.0`)** — bez zależności od `Siemens.Engineering.dll`. Modele manifestu, walidacja offline (nazwy, kolizje slotów i adresów I/O, zabezpieczenia CPU, biblioteki, brakujące źródła), planista `ProjectPlanner`, kompilator LAD i generator XML HMI, porównywanie eksportów, serwer MCP.
- **`src/TiaGen.Openness` (`net48`)** — host Openness: wykrywanie DLL z rejestru, whitelist, sesja TIA Portal, budowanie projektu w jednej transakcji, kompilacja, eksport i inspekcja.
- **`src/TiaGen.Cli` (`net48`)** — aplikacja konsolowa `tiagen.exe`.
- **`tests/TiaGen.Core.Tests` (`net10.0`)** — testy warstwy `Core`; działają bez TIA Portal, także w GitHub Actions (Windows i Linux).

## Wymagania na stacji inżynierskiej

1. Windows 64-bit z **TIA Portal V17, V18, V19 lub V20** oraz opcją **TIA Portal Openness**.
2. Użytkownik Windows w lokalnej grupie **`Siemens TIA Openness`** (po dodaniu trzeba się ponownie zalogować).
3. Do uruchamiania: **.NET Framework 4.8** lub nowszy (sprawdza go `tiagen doctor`).
4. Do kompilacji: **.NET 10 SDK** i **.NET Framework 4.8 Developer Pack** (Visual Studio nie jest wymagane).

Jeden plik `tiagen.exe` obsługuje wszystkie cztery wersje, bo używa biblioteki `PublicAPI\V17` dostarczanej z każdą z nich. Wersję określa `--tia`, rozszerzenie projektu (`.ap17`–`.ap20`) albo pole `tia.majorVersion` w manifeście.

### Windows 7

`tiagen` jest zbudowany tak, aby działał na **Windows 7 SP1 64-bit** z .NET Framework 4.8, ale **nie sprawdziliśmy go jeszcze na tym systemie**:

- **Bez TIA Portal** (`plan`, `compile-lad`, `diff`, `schema`, `capabilities`): potrzebny jest tylko .NET Framework 4.8.
- **Z TIA Portal V17**: samo TIA Portal wymaga obsługi podpisów SHA-2, czyli aktualizacji **KB3033929**. Używany jest ten sam plik i ta sama biblioteka co na Windows 10. Przed pracą na prawdziwym projekcie przejdź próbę z [docs/testy-na-zywym-tia.md](docs/testy-na-zywym-tia.md), sekcja 6; `doctor` przypomina o niej ostrzeżeniem.
- **Kompilacja**: tylko na nowszym Windows, bo .NET 10 SDK nie działa na Windows 7. Gotowy `tiagen.exe` trzeba skopiować.

Windows 7 nie dostaje już poprawek bezpieczeństwa, więc taką stację odetnij od internetu i sieci biurowej.

## Szybki start

```powershell
# 1. Testy offline (działają bez TIA Portal)
dotnet test tests\TiaGen.Core.Tests\TiaGen.Core.Tests.csproj

# 2. Kompilacja (na stacji z TIA Portal)
dotnet build TiaGen.sln -c Release

# TIA Portal w niestandardowym katalogu:
dotnet build TiaGen.sln -c Release -p:TiaOpennessApiDir="D:\Siemens\Portal V17\PublicAPI\V17"

# Skrót używany w dalszych przykładach
$tiagen = ".\src\TiaGen.Cli\bin\Release\net48\tiagen.exe"

# 3. Whitelist Openness (jako administrator; powtórz po każdej kompilacji tiagen.exe)
Start-Process -FilePath $tiagen -ArgumentList "setup", "whitelist", "--tia", "17" -Verb RunAs -Wait

# 4. Sprawdzenie środowiska
& $tiagen doctor --tia 17

# 5. Walidacja manifestu i plan bez uruchamiania TIA Portal
& $tiagen plan examples\demo-heating-zone\manifest.json -o .tiagen\stage --json

# 6. Utworzenie i kompilacja projektu; ścieżka projektu jest w Data.projectPath
& $tiagen build examples\demo-heating-zone\manifest.json --json

# 7. Inspekcja projektu lub biblioteki globalnej
& $tiagen inspect "D:\Projekty\Linia.ap17" --json
& $tiagen inspect-library "D:\Biblioteki\CompanyStd.al17" --json
```

Kody wyjścia: `0` — sukces, `1` — błąd poleceń, walidacji lub Openness, blokada bezpieczeństwa, przekroczony czas albo niepełne porównanie, `2` — błąd kompilatora TIA, `3` — znaleziono różnice (`diff --exit-code`).

Nieznana opcja, nieznane pole w JSON i `null` na liście są błędem, więc literówka nie zmieni po cichu działania polecenia.

`build` w trybie `CreateOrOverwrite` nie kasuje od razu istniejącego projektu: odkłada jego folder jako `<folder>.previous-<data>` i usuwa go dopiero po zapisaniu nowego. Folderu, który nie jest projektem TIA, nie rusza.

## Przykłady

| Przykład | Zawartość |
| :--- | :--- |
| `examples/demo-heating-zone/` | S7-1200 z Signal Board, instrukcje LAD z 1.1.0, `PID_Compact` w OB30, panel Comfort z szablonem, popupem i zdarzeniami |
| `examples/demo-zbiornik/` | Program SCL z UDT |
| `examples/demo-conveyor-lad/` | Program LAD z plików `.lad.json` |
| `examples/lad-v07-extended.lad.json` | Pojedynczy blok: przerzutniki, liczniki, obliczenia i łączenie przez `EN/ENO` |
| `examples/demo-libraries/` | Import z biblioteki globalnej (wymaga własnego pliku `.al17`) |
| `examples/multi-plc-hmi-manifest.json` | Dwa sterowniki i panel HMI w grupach urządzeń |
| `examples/profinet-iosystem-manifest.json` | PROFINET IO-System |
| `examples/to-and-lad-manifest.json` | Obiekty technologiczne i rozszerzony LAD |
| `examples/apply-patch-example.json` | Zmiana istniejącego projektu poleceniem `apply` |
| `examples/mcp/` | Konfiguracje serwera MCP dla Claude, Cursor i VS Code |

## Generowanie projektów

### Program LAD (`.lad.json`) i SimaticML XML

Openness nie importuje LAD przez `ExternalSources`, dlatego `tiagen` korzysta z SimaticML XML:

1. **Format deklaratywny `.lad.json`** (`kind: "Lad"` lub `"LadOb"` w `sources`), kompilowany offline do XML.
2. **Bezpośredni import XML** (`kind: "Xml"` lub `"XmlOb"`) i eksport poleceniem `export-blocks`.

| Grupa | Instrukcje |
| :--- | :--- |
| Logika | `no`, `nc`, `not`, `and`, `or`, `p_trig`, `n_trig`, `cmp`, `in_range`, `out_range` |
| Cewki i przerzutniki | `coil`, `ncoil`, `set`, `reset`, `sr`, `rs` |
| Timery i liczniki | `ton`, `tof`, `tp`, `tonr`, `ctu`, `ctd`, `ctud` |
| Obliczenia | `move`, `add`, `sub`, `mul`, `div`, `mod`, `max`, `min`, `limit`, `convert`, `norm_x`, `scale_x` |
| Wywołania | `call` dla `FB`, `FC` i `SystemFB` (np. `PID_Compact` z polem `version`) |

Bloki można łączyć szeregowo przez `EN/ENO` (`then`). Operandy przyjmują indeks tablicy (`DB_Plant.Steps[DB_Plant.CurrentStep].TempSP`) i wycinek bitowy (`#sAlarmWord.%X0`). OB przerwania cyklicznego ma pola `cyclicTimeUs` i `phaseOffsetUs`. Według dokumentacji V17 i V18 Openness tylko odczytuje te wartości, więc `build` i `apply` sprawdzają je po imporcie i ostrzegają, gdy różnią się od żądanych. Czas cyklu inny niż domyślne 100 ms trzeba wtedy ustawić we właściwościach OB w TIA Portal.

```powershell
# Kompilacja pojedynczego bloku bez TIA Portal
& $tiagen compile-lad examples\demo-conveyor-lad\src\FB_ConveyorZone.lad.json -o .tiagen\FB_ConveyorZone.xml --json

# Eksport wszystkich bloków PLC do SimaticML XML
& $tiagen export-blocks "D:\Projekty\Linia.ap17" -o .tiagen\exported-lad --json
```

### Sprzęt

- **Grupy urządzeń:** `hardware.devices[].group`, np. `Line1/Controllers`.
- **Signal Board S7-1200:** moduł z polem `"parent": "Cpu"`.
- **PROFINET IO-System:** `hardware.ioSystems` łączy kontroler z urządzeniami IO.
- **CAx / AutomationML:** `hardware.strategy: "Aml"` z plikiem `.aml` albo polecenia `cax export` i `cax import`.

### Obiekty technologiczne

`technologyObjects` tworzy obiekt z biblioteki systemowej (`type` i `version`), z XML (`importXml`) lub z biblioteki (`fromMasterCopy`) i ustawia jego parametry. `ifExists: "Update"` zmienia parametry istniejącego obiektu bez tworzenia go od nowa. Wersja musi pasować do sterownika: przykłady używają `PID_Compact` 2.3 dla S7-1200 i 2.4 dla S7-1500.

### Wiele sterowników i HMI

- `plcs: [...]` konfiguruje kilka CPU w jednym manifeście; pojedyncze `plc` nadal działa.
- `hmis: [...]` obsługuje import XML i bibliotek oraz deklaratywne tagi, listy tekstowe, szablony, popupy i ekrany.
- Elementy ekranów: `TextField`, `Rectangle`, `Button`, `IOField`, `SymbolicIOField`, `Switch`.
- Funkcje zdarzeń: `ActivateScreen`, `ShowPopupScreen`, `ClosePopup`, `SetBit`, `ResetBit`, `InvertBit`, `SetTag`, `IncreaseTag`, `DecreaseTag`.
- `appearance` zmienia kolory elementu zależnie od wartości tagu.
- `compile: false` pomija kompilację wybranej stacji.

**Ograniczenia:**

- Deklaratywne ekrany, szablony, popupy i listy tekstowe działają tylko na WinCC Comfort/Advanced. Na **WinCC Unified** `tiagen` tworzy tylko połączenia i tagi, a pominięte sekcje zgłasza ostrzeżeniem `HMI_UNIFIED_SECTION_SKIPPED`.
- `tiagen` nie ustawia ekranu startowego. Wybierz go w TIA Portal przed kompilacją panelu.

### Biblioteki globalne (`.al17`–`.al20`)

1. Zadeklaruj biblioteki w sekcji `libraries` manifestu albo użyj aliasu `"ProjectLibrary"` przy pracy z szablonem `.zap17`.
2. Odczytaj ścieżki `MasterCopies` i wersje `Types` poleceniem `inspect-library`.
3. Importuj obiekty przez `libraryImports` lub całe stacje przez `hardware.devices[].fromMasterCopy`.

### Odbudowa projektu z eksportu

Pola manifestu, którymi wraca to, co zapisał `export`. Odbudowa nie jest jeszcze potwierdzona na TIA Portal: w ostatniej próbie na V17 import przeszedł, ale kompilację zatrzymał konflikt numerów bloków, poprawiony później.

| Pole | Działanie |
| --- | --- |
| `sources[].kind: "XmlDb"` | Import bloku danych z SimaticML, po źródłach UDT, a przed pozostałymi źródłami zewnętrznymi. |
| `sources[].afterTechnologyObjects` | Import po obiektach technologicznych, przed blokami OB. |
| `plcs[].tagTableImports[]` (`file`, `targetGroup`) | Import tabel tagów z XML, przed `tagTables`. |
| `hardware.devices[].itemSettings[]` (`item`, `attributes`, `channels[]`: `number`, `type`, `ioType`, `attributes`) | Atrybuty elementów urządzenia i kanałów, np. nastawy wejść analogowych. `item` to nazwa lub ścieżka od urządzenia. |
| `devices[].itemSettingsFile`, `itemSettingsDevice` | Te same nastawy z `hardware.json` eksportu, opcjonalnie z urządzenia o innej nazwie. Nazwy, komentarze, adresy, IP, nazwy PROFINET i hasła nie są z pliku przenoszone. |
| `devices[].drive` (`telegram`: `number`, `startAddressIn`, `startAddressOut`; `parameters[]`: `name`, `value`) | Telegram i parametry napędu, np. `p1120[0]`. |
| `project.graphicsDirectory` | Import wszystkich plików `*.xml` z katalogu (bez podkatalogów) do grafik projektu, przed HMI. Eksport: zakres `graphics`. |

Niezapisane ustawienia są zgłaszane ostrzeżeniami (`HARDWARE_ITEM_NOT_FOUND`, `ATTRIBUTE_NOT_SET`, `DRIVE_PARAMETER_NOT_SET` i podobne).

Przed odbudową sprawdź, czy eksport jest kompletny. `EXPORT_ITEMS_SKIPPED` oznacza, że TIA Portal nie wyeksportował części obiektów, zwykle niespójnych bloków; pomaga `--compile-before-export`. `HARDWARE_READ_INCOMPLETE` oznacza nieodczytane ustawienia sprzętu.

Importowany blok z numeracją automatyczną, którego numer jest już zajęty, dostaje następny wolny numer i ostrzeżenie `BLOCK_RENUMBERED`. Bloki OB i bloki z numeracją ręczną zachowują swój numer.

## Praca na istniejących projektach

### Topologia i eksport dla agentów AI

Zacznij od `topology`, a potem wyeksportuj tylko potrzebny fragment. `--format ai` daje zwięzły JSON z odtworzonym LAD i SCL, `raw` natywny XML, a `both` oba.

```powershell
# Sieci, urządzenia, role, adresy IP; --depth tree dodaje bloki, typy i ekrany
& $tiagen topology "D:\Projekty\Linia.ap17" --depth summary --json

# Jeden sterownik: tagi, typy i wybrana grupa bloków
& $tiagen export "D:\Projekty\Linia.ap17" -o .tiagen\ctx-motors --device PLC_1 --plc-tags --plc-types --program-blocks --block-group "02_Equipment/Motors" --format ai --json

# Cały projekt; kompilacja w pamięci odblokowuje niespójne bloki i nie zapisuje projektu
& $tiagen export "D:\Projekty\Linia.ap17" -o .tiagen\ctx-linia --all --compile-before-export --format ai --json

# HMI i falowniki SINAMICS Startdrive
& $tiagen export "D:\Projekty\Linia.ap17" -o .tiagen\ctx-hmi-vfd --hmi --vfd --hmi-all --drive-params --format ai --json

# Sprzęt jako CAx / AutomationML
& $tiagen cax export "D:\Projekty\Linia.ap17" -o .tiagen\linia.aml --json
& $tiagen cax import "D:\Projekty\Linia.ap17" --aml .tiagen\linia.aml --option OverwriteTiaDevice --json
```

### Zmiany (`apply`) i porównanie (`diff`)

```powershell
# Podgląd zmian bez otwierania projektu do zapisu
& $tiagen apply "D:\Projekty\Linia.ap17" --patch examples\apply-patch-example.json --dry-run --json

# Zmiana z automatyczną kopią .zap17
& $tiagen apply "D:\Projekty\Linia.ap17" --patch examples\apply-patch-example.json --json

# Porównanie dwóch eksportów (offline)
& $tiagen diff .tiagen\before .tiagen\after -o .tiagen\diff.md
```

- `apply` przyjmuje `.scl`, `.udt`, `.db`, `.xml` i `.lad.json`, tagi, wartości startowe DB i parametry obiektów technologicznych.
- Przed zmianą powstaje archiwum projektu; tak samo działają `cax import` i `build` na istniejącym projekcie. `--no-backup` je wyłącza, a `--backup <plik>` nie nadpisze istniejącego pliku.
- `--timeout` zatrzymuje pracę w najbliższym bezpiecznym miejscu i nie zapisuje projektu.
- `--attach` łączy się z otwartym TIA Portal. Odmawia, gdy projekt ma niezapisane zmiany albo nie wiadomo, którą instancję wybrać.
- Na pytania TIA Portal `tiagen` odpowiada odmownie i zapisuje je w wyniku.
- Bloki chronione hasłem i bloki Safety (`F_*`) są blokowane, dopóki nie podasz `--allow-protected` lub `--allow-safety`.
- Przy błędzie kompilacji projekt nie jest zapisywany, chyba że podasz `--save-on-error`.

## Serwer MCP i schematy JSON

- `tiagen mcp` uruchamia serwer Model Context Protocol po `stdio` z 10 narzędziami (`tiagen_doctor`, `tiagen_plan`, `tiagen_build`, `tiagen_export` i inne).
- Klient MCP nie może sam wyłączyć zabezpieczeń. Zmianę bloków Safety, bloków chronionych i pracę bez kopii dopuszczają dopiero opcje podane przy starcie serwera: `--allow-safety`, `--allow-protected`, `--allow-no-backup`.
- `schemas/` zawiera schematy JSON Draft-07 manifestu, bloku LAD i pliku `patch`. Te same schematy wypisuje `tiagen schema --kind manifest|lad|patch|all`.

## Testy na żywym TIA Portal

Testy automatyczne nie obejmują Openness, bo GitHub Actions nie ma TIA Portal. Pełny przebieg na stacji inżynierskiej wykonuje `scripts/e2e-smoke.ps1`; instrukcja: [docs/testy-na-zywym-tia.md](docs/testy-na-zywym-tia.md).

## Współpraca i bezpieczeństwo

Zasady zmian: [CONTRIBUTING.md](CONTRIBUTING.md). Zgłaszanie podatności i zakres ochrony: [SECURITY.md](SECURITY.md).

## Licencja

[MIT](LICENSE). Licencja wbudowanej biblioteki Newtonsoft.Json: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). Biblioteki `Siemens.Engineering*.dll` są własnością firmy Siemens i nie wchodzą w skład repozytorium ani paczek.
