# Testy na żywym TIA Portal

Skrypt `scripts/e2e-smoke.ps1` uruchamia `tiagen.exe` na prawdziwym TIA Portal i zapisuje wynik każdego kroku. Tworzy wyłącznie nowe projekty w swoim katalogu; istniejących projektów nie otwiera. Przykłady poniżej dotyczą V17; dla innej wersji zmień `17` na `18`, `19` lub `20`.

## 1. Przygotowanie (jednorazowo)

1. TIA Portal V17 z opcją **TIA Portal Openness**, STEP 7 Professional i WinCC Comfort lub Advanced.
2. Użytkownik Windows w grupie `Siemens TIA Openness`. Dodanie w PowerShell uruchomionym jako administrator, potem wylogowanie i ponowne zalogowanie:
   ```powershell
   Add-LocalGroupMember -Group "Siemens TIA Openness" -Member "$env:USERDOMAIN\$env:USERNAME"
   ```
   Jeśli PowerShell administratora działa na innym koncie, wpisz nazwę właściwego użytkownika ręcznie.
3. **.NET 10 SDK** i **.NET Framework 4.8 Developer Pack**.
4. Repozytorium w krótkiej ścieżce, np. `C:\tiagen`, bo TIA Portal ogranicza długość ścieżek:
   ```powershell
   git clone -b test https://github.com/PROCHOTKILLER/Siemens-tiagen.git C:\tiagen
   ```

## 2. Kompilacja

```powershell
Set-Location C:\tiagen
dotnet test tests\TiaGen.Core.Tests\TiaGen.Core.Tests.csproj -c Release
dotnet build TiaGen.sln -c Release
```

Po **każdej** kompilacji odśwież whitelist Openness. TIA Portal rozpoznaje program po sumie SHA-256, więc bez tego pokaże okno z pytaniem o dostęp i skrypt będzie na nie czekał:

```powershell
$exe = "$PWD\src\TiaGen.Cli\bin\Release\net48\tiagen.exe"
Start-Process $exe "setup whitelist --tia 17" -Verb RunAs -Wait
```

## 3. Uruchomienie

Zamknij TIA Portal i uruchom w zwykłym PowerShell (bez uprawnień administratora):

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\e2e-smoke.ps1 -TiaVersion 17
```

Skrypt nie przerywa pracy po błędzie: zapisuje go i przechodzi do następnego kroku. Kroki zależne od nieudanego mają status `SKIP`. Prawie każdy krok uruchamia TIA Portal od nowa, więc całość trwa dłużej niż pojedyncza kompilacja.

| Kroki | Co sprawdzają |
| :--- | :--- |
| 1–6 | Schematy, kompilacja LAD i plany manifestów, bez TIA Portal |
| 7 | `doctor`: Openness, grupa użytkowników, whitelist |
| 8–14 | Funkcje z 1.0.0: budowa projektu z dwoma PLC i HMI, topologia, eksport, `apply`, `diff` |
| 15–16 | 1.1.0, wariant `plc`: Signal Board, `max`, `limit`, indeksy tablic, wycinki bitowe, OB100 |
| 17–18 | 1.1.0, wariant `pid`: dodatkowo `PID_Compact` i OB30 |
| 19–20 | 1.1.0, wariant `full`: dodatkowo panel z szablonem, popupem i zdarzeniami |
| 21–24 | 1.1.0, odbudowa z eksportu: wariant `pid` zbudowany drugi raz z własnego eksportu (`XmlDb`, `tagTableImports`, `afterTechnologyObjects`, `itemSettingsFile`, `itemSettings`) i z dodanym OB82, potem eksport, porównanie i kontrola ustawień |

Eksport z ostrzeżeniem `EXPORT_ITEMS_SKIPPED` ma status `FAIL`, bo jest niekompletny.

Krok 23 porównuje odbudowany projekt ze źródłowym (`export\rebuild-diff.md`). Ma status `FAIL`, gdy w odbudowanym czegoś brakuje albo nie ma dodanego OB82. Tabela tagów celowo zmienia grupę na `01_IO`. Pliki zmienione skrypt tylko wypisuje i trzeba je przejrzeć; oczekiwane różnice to numery `DB_ZoneControl` (z ostrzeżeniem `BLOCK_RENUMBERED` w kroku 21) i `PID_Zone`, ustawienia z kroku 24 oraz brak `OverwriteDeviceNames` (ostrzeżenie `ATTRIBUTE_NOT_SET` w kroku 21), bo TIA Portal przyjmuje to ustawienie tylko przy włączonym `DeviceReplacementWithoutExchangeableMedium`.

Krok 24 sprawdza dwa celowo odwrócone ustawienia CPU: `DeviceReplacementWithoutExchangeableMedium` interfejsu PROFINET (z pliku) i `EndOfTopologyDiscovery` portu 1 (z manifestu). Ustawienie kanału sprawdza tylko wtedy, gdy eksport zawiera kanał z włączoną flagą; w przeciwnym razie zapisuje w logu, że kanałów nie sprawdzono. Skrypt nie sprawdza napędów (`devices[].drive`) ani importu grafik.

Między krokami skrypt czeka do 60 s na zamknięcie procesu TIA Portal. Jeśli TIA Portal zamknie się podczas budowy (`TIA_FATAL_001` lub `TIA_OBJ_DISPOSED`), powtarza ją raz jako osobny krok z dopiskiem `retry`; pierwszy błąd zostaje w wynikach, a dalsze numery kroków przesuwają się o 1. Odrzuconego importu nie powtarza, bo ten sam plik XML zawsze da ten sam błąd. Do logu nieudanej budowy dopisuje procesy Siemens, które po niej zostały, i związane z nią błędy z dziennika Windows; może wtedy czekać dodatkowe 60 s.

Przydatne opcje:

- `-Only Zone` — bez kroków 8–14. Do powtórzenia próby po poprawce, gdy funkcje z 1.0.0 już przeszły; numery dalszych kroków są wtedy mniejsze o 7. Przed wydaniem uruchom całość.
- `-OfflineOnly` — tylko kroki bez TIA Portal.
- `-WorkRoot C:\t` — krótszy katalog wyników, gdy TIA Portal zgłasza zbyt długą ścieżkę.
- `-IgnoreDoctor` — kroki z TIA Portal mimo błędu `doctor`.

## 4. Sprawdzenie ręczne

Skrypt kompiluje sterowniki, ale nie panel, bo Openness nie ustawia ekranu startowego. Otwórz w TIA Portal projekt `SmokeZone_full` z katalogu `projects` i sprawdź:

1. Panel `HMI_Zone` ma ekrany `01_Overview` i `02_Settings`, szablon `Template_Zone` i popup `Popup_Setpoint`.
2. Na ekranie `01_Overview` widać teksty, pola i przyciski, a w zdarzeniach przycisków przypisane funkcje.
3. Po ustawieniu `01_Overview` jako ekranu startowego panel kompiluje się bez błędów.
4. OB30 ma czas cyklu 100 ms (właściwości bloku, „Przerwanie cykliczne”). Odczyt z Openness jest w logu budowy, w `Data.cyclicTimings`.

## 5. Co odesłać

- Plik `tiagen-<wersja>-smoke-v17.zip` (ścieżkę wypisuje skrypt na końcu). Zawiera logi, podsumowanie i eksporty projektów testowych. Nazwa użytkownika, nazwa komputera i ścieżki lokalne są w nim zamaskowane; przed wysłaniem poza firmę mimo to go przejrzyj.
- Wynik sprawdzenia ręcznego z punktu 4; przy błędach kompilacji panelu treść komunikatów.

## 6. Próba na Windows 7

Dotyczy TIA Portal V17. Wymagania na stacji:

- Windows 7 SP1 64-bit i **.NET Framework 4.8** (Runtime wystarczy).
- **Obsługa podpisów SHA-2**, czyli aktualizacja **KB3033929**. Bez niej TIA Portal się nie uruchomi. Czy jest zainstalowana, pokazuje `Get-HotFix -Id KB3033929`; brak wpisu nie przesądza sprawy, bo mogła ją zastąpić nowsza aktualizacja.
- **Windows PowerShell 5.1**, czyli pakiet WMF 5.1. Windows 7 ma fabrycznie wersję 2.0, na której skrypt się nie uruchomi. Wersję pokazuje `$PSVersionTable.PSVersion`.
- TIA Portal V17 z opcją **TIA Portal Openness**.

Kolejność:

1. Na stacji z nowszym Windows skompiluj program (sekcja 2) i skopiuj cały katalog `C:\tiagen` razem z `src\TiaGen.Cli\bin` na Windows 7, w to samo miejsce. .NET 10 SDK nie działa na Windows 7.
2. Dodaj użytkownika do grupy w wierszu poleceń administratora, potem wyloguj się i zaloguj ponownie:
   ```powershell
   net localgroup "Siemens TIA Openness" "$env:USERDOMAIN\$env:USERNAME" /add
   ```
3. Odśwież whitelist (druga część sekcji 2). Wpis z innej stacji nie działa na tej.
4. Uruchom kroki bez TIA Portal, a gdy przejdą, całość:
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\scripts\e2e-smoke.ps1 -TiaVersion 17 -OfflineOnly
   powershell -ExecutionPolicy Bypass -File .\scripts\e2e-smoke.ps1 -TiaVersion 17
   ```

Wersja Windows i PowerShell jest zapisana w `summary.json`, więc wystarczy odesłać paczkę ZIP z obu przebiegów.
