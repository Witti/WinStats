# WinStats

Systemmonitor für die Windows-Taskleiste, angelehnt an [Stats](https://github.com/exelban/stats) für macOS.

## Anzeige in der Taskleiste

Links neben dem Infobereich stehen CPU, RAM, GPU, SSD (aktive Zeit) und Netzwerk-Upload/-Download in normaler
Schriftgröße. Ein Klick auf eine Zeile öffnet das Panel des Moduls, ein Rechtsklick das Menü. Jede Zeile lässt sich im
Menü einzeln abschalten. Bei Vollbild-Anwendungen blendet sich die Anzeige aus.

Das Tray-Symbol zeigt zusätzlich die Netzwerkraten (als Zahlen oder Verlaufsgrafik) und öffnet das Netzwerk-Panel.

## Module

- **CPU:** Gesamtlast (System/Benutzer), Takt, Kerne, Laufzeit, Verlauf, Last pro Thread mit P- und E-Kernen,
  Prozesse/Threads/Handles, Top-Prozesse
- **Arbeitsspeicher:** Belegung, Aufteilung wie im Task-Manager (in Verwendung, geändert, Standby, frei),
  komprimiert, zugesichert, Pools, Top-Prozesse
- **Grafikkarte:** Last pro Engine, Temperatur, Lüfter, Leistung, Takt, Grafikspeicher, Top-Prozesse
- **Speicher:** Laufwerke mit Füllstand, Modell, Zustand und aktiver Zeit, Lese-/Schreibrate, Summen seit Systemstart,
  Top-Prozesse nach Ein-/Ausgabe
- **Netzwerk:** Raten, Verlauf, Summen seit Systemstart, Schnittstelle, Adressen, Latenz und Jitter,
  Top-Prozesse nach Datenverkehr

Bis auf den Netzwerkverkehr pro Prozess (ETW-Kernel-Events) braucht nichts Administratorrechte.
Die öffentliche IP wird nur abgefragt, wenn das im Menü eingeschaltet ist.

## Design

Im Menü unter „Design“: hell, dunkel oder wie Windows, dazu die Farbpaletten Standard, Ozean, Sonnenuntergang,
Wald, Lavendel, Graustufen und Windows-Akzentfarbe.

## Bauen und starten

Voraussetzung: .NET SDK 9.

```powershell
dotnet run --project WinStats
```

`WinStats.exe --snapshot <ordner>` schreibt alle Panels und die Taskleisten-Anzeige als PNG und beendet sich wieder;
`--theme Dark|Light|System` und `--palette <id>` wählen dafür ein Design, ohne es zu speichern.

Einstellungen liegen in `%APPDATA%\WinStats\settings.json`, Fehler in `%APPDATA%\WinStats\error.log`.

## Aufbau und Tests

- `WinStats` – die Windows-App (WPF): Datenquellen, Panels, Taskleiste, Tray
- `WinStats.Core` – plattformunabhängige Logik: Formatierung, Auswertung der Leistungsindikator-Namen,
  GPU-Lastberechnung, Gruppierung der Prozesslisten, Kontrast der Theme-Farben
- `WinStats.Tests` – xUnit-Tests für `WinStats.Core`; laufen unter Windows und Linux

```powershell
dotnet test WinStats.sln
```

## Pipelines

Für GitHub (`.github/workflows`) und Gitea (`.gitea/workflows`) gibt es je zwei Workflows:

- **CI** prüft jeden Pull Request: Build und alle Tests. Damit ein roter Check das Mergen blockiert, muss er in der
  Branch-Protection von `main` als erforderliche Statusprüfung eingetragen werden („Build und Tests“).
- **Release** läuft bei jedem Push auf `main` (also nach jedem Merge): Tests, dann eine eigenständige
  `WinStats.exe` (ohne installiertes .NET lauffähig) als ZIP in einem neuen Release `v1.0.<Laufnummer>`.

Auf GitHub laufen beide auf `windows-latest`. Für Gitea sind sie auf einen Linux-Runner (`ubuntu-latest`) ausgelegt;
die Windows-App wird dort mit `EnableWindowsTargeting` gebaut. Wer einen Windows-Runner hat, kann `runs-on` umstellen.

## Lizenz

[MIT](LICENSE) © 2026 Daniel Wittberger.

Verwendete Bibliotheken: [Microsoft.Diagnostics.Tracing.TraceEvent](https://github.com/microsoft/perfview) und
[System.Management](https://github.com/dotnet/runtime) (beide MIT), für die Tests [xUnit](https://github.com/xunit/xunit)
(Apache 2.0). WinStats ist von [Stats](https://github.com/exelban/stats) für macOS inspiriert, übernimmt aber keinen Code daraus.
