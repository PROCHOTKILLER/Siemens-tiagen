# Tests on a live TIA Portal

The script `scripts/e2e-smoke.ps1` runs `tiagen.exe` against a real TIA Portal and records the result of every step. It creates only new projects in its own folder and does not open existing projects. The examples below are for V17; for another version replace `17` with `18`, `19` or `20`.

## 1. Preparation (once)

1. TIA Portal V17 with the option **TIA Portal Openness**, STEP 7 Professional and WinCC Comfort or Advanced.
2. The Windows user is a member of the group `Siemens TIA Openness`. Add the user in PowerShell started as administrator, then log off and on again:
   ```powershell
   Add-LocalGroupMember -Group "Siemens TIA Openness" -Member "$env:USERDOMAIN\$env:USERNAME"
   ```
   If the administrator PowerShell runs under another account, type the name of the right user by hand.
3. **.NET 10 SDK** and **.NET Framework 4.8 Developer Pack**.
4. The repository in a short path, e.g. `C:\tiagen`, because TIA Portal limits the length of paths:
   ```powershell
   git clone -b test https://github.com/PROCHOTKILLER/Siemens-tiagen.git C:\tiagen
   ```

## 2. Build

```powershell
Set-Location C:\tiagen
dotnet test tests\TiaGen.Core.Tests\TiaGen.Core.Tests.csproj -c Release
dotnet build TiaGen.sln -c Release
```

Refresh the Openness whitelist after **every** build. TIA Portal recognizes the program by its SHA-256 hash, so without this step it shows a dialog that asks for access, and the script waits for it:

```powershell
$exe = "$PWD\src\TiaGen.Cli\bin\Release\net48\tiagen.exe"
Start-Process $exe "setup whitelist --tia 17" -Verb RunAs -Wait
```

## 3. Running the script

Close TIA Portal and run this in a normal PowerShell (without administrator rights):

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\e2e-smoke.ps1 -TiaVersion 17
```

The script does not stop after an error: it records it and goes on with the next step. Steps that depend on a failed one get the status `SKIP`. Almost every step starts TIA Portal again, so the whole run takes longer than a single compilation. The script runs `tiagen` in English, whatever the Windows language is, so that logs from different stations can be compared.

| Steps | What they check |
| :--- | :--- |
| 1–6 | Schemas, LAD compilation and manifest plans, without TIA Portal |
| 7 | `doctor`: Openness, user group, whitelist |
| 8–14 | Features of 1.0.0: building a project with two PLCs and an HMI, topology, export, `apply`, `diff` |
| 15–16 | 1.1.0, variant `plc`: signal board, `max`, `limit`, array indexes, bit slices, OB100 |
| 17–18 | 1.1.0, variant `pid`: also `PID_Compact` and OB30 |
| 19–20 | 1.1.0, variant `full`: also a panel with a template, a popup and events |
| 21–24 | 1.1.0, rebuild from an export: variant `pid` built a second time from its own export (`XmlDb`, `tagTableImports`, `afterTechnologyObjects`, `itemSettingsFile`, `itemSettings`) with OB82 added, then export, comparison and a check of the settings |
| 25–27 | 1.2.0, IO systems with the same name: a project with one controller and an IO device, a second build in the mode `OpenExisting` that adds a controller and moves the IO device to it, then a check of the topology |
| 28 | 1.2.0, languages: `--lang` and `TIAGEN_LANG` with `en`, `de` and `pl`, refusal of an unsupported code; without TIA Portal |

An export with the warning `EXPORT_ITEMS_SKIPPED` has the status `FAIL`, because it is incomplete.

Step 23 compares the rebuilt project with the source (`export\rebuild-diff.md`). Its status is `FAIL` when something is missing in the rebuilt project or the added OB82 is not there. The tag table changes its group to `01_IO` on purpose. The script only lists changed files, and you have to review them; the expected differences are the numbers of `DB_ZoneControl` (with the warning `BLOCK_RENUMBERED` in step 21) and `PID_Zone`, the settings from step 24, and the missing `OverwriteDeviceNames` (warning `ATTRIBUTE_NOT_SET` in step 21), because TIA Portal accepts this setting only when `DeviceReplacementWithoutExchangeableMedium` is on.

Step 24 checks two CPU settings that were inverted on purpose: `DeviceReplacementWithoutExchangeableMedium` of the PROFINET interface (from the file) and `EndOfTopologyDiscovery` of port 1 (from the manifest). It checks a channel setting only when the export contains a channel with an enabled flag; otherwise it writes to the log that the channels were not checked. The script does not check drives (`devices[].drive`) or the graphics import.

Step 27 passes when both IO systems are listed with their own controller and `ET200SP_RIO1` belongs only to `PLC_Line2`. If the console says that TIA Portal gave the IO systems different names, the case of equal names was not tested. The script does not check the warning `PLC_SOFTWARE_UNITS_NOT_READ`, because `tiagen` cannot create software units.

Between steps the script waits up to 60 s for the TIA Portal process to exit. If TIA Portal closes during a build (`TIA_FATAL_001` or `TIA_OBJ_DISPOSED`), the script repeats the build once as a separate step marked `retry`; the first error stays in the results, and the following step numbers move up by 1. It does not repeat a rejected import, because the same XML file always gives the same error. It adds to the log of a failed build the Siemens processes that were left behind and the related errors from the Windows event log; this can take another 60 s.

Useful options:

- `-Only Zone` — without steps 8–14 and 25–27. For repeating a test after a fix, when the other features have already passed; steps 15–24 then have numbers lower by 7, and the languages are step 18. Run the whole script before a release.
- `-OfflineOnly` — only the steps without TIA Portal: 1–6 and the languages, which are then step 7.
- `-WorkRoot C:\t` — a shorter results folder, when TIA Portal reports that a path is too long.
- `-IgnoreDoctor` — runs the TIA Portal steps in spite of a `doctor` error.

## 4. Manual check

The script compiles the controllers but not the panel, because Openness cannot set the start screen. Open the project `SmokeZone_full` from the folder `projects` in TIA Portal and check:

1. The panel `HMI_Zone` has the screens `01_Overview` and `02_Settings`, the template `Template_Zone` and the popup `Popup_Setpoint`.
2. The screen `01_Overview` shows texts, fields and buttons, and the button events have functions assigned.
3. After you set `01_Overview` as the start screen, the panel compiles without errors.
4. OB30 has a cycle time of 100 ms (block properties, "Cyclic interrupt"). The value read through Openness is in the build log, in `data.cyclicTimings`.

## 5. What to send back

- The file `tiagen-<version>-smoke-v17.zip` (the script prints its path at the end). It contains the logs, the summary and the exports of the test projects. The user name, the computer name and local paths are masked in it; review it anyway before you send it outside the company.
- The result of the manual check from section 4, and the message texts if the panel does not compile.

## 6. Test on Windows 7

For TIA Portal V17. Requirements on the station:

- Windows 7 SP1 64-bit and **.NET Framework 4.8** (the Runtime is enough).
- **Support for SHA-2 signatures**, which is update **KB3033929**. TIA Portal does not start without it. `Get-HotFix -Id KB3033929` shows whether it is installed; a missing entry does not settle the matter, because a newer update may have replaced it.
- **Windows PowerShell 5.1**, which is the WMF 5.1 package. Windows 7 ships with version 2.0, which cannot run the script. `$PSVersionTable.PSVersion` shows the version.
- TIA Portal V17 with the option **TIA Portal Openness**.

Order of work:

1. Build the program on a station with a newer Windows (section 2) and copy the whole folder `C:\tiagen`, including `src\TiaGen.Cli\bin`, to the same place on Windows 7. The .NET 10 SDK does not run on Windows 7.
2. Add the user to the group in an administrator prompt, then log off and on again:
   ```powershell
   net localgroup "Siemens TIA Openness" "$env:USERDOMAIN\$env:USERNAME" /add
   ```
3. Refresh the whitelist (second part of section 2). An entry from another station does not work on this one.
4. Run the steps without TIA Portal, and when they pass, the whole script:
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\scripts\e2e-smoke.ps1 -TiaVersion 17 -OfflineOnly
   powershell -ExecutionPolicy Bypass -File .\scripts\e2e-smoke.ps1 -TiaVersion 17
   ```

The Windows and PowerShell versions are stored in `summary.json`, so it is enough to send back the ZIP files of both runs.
