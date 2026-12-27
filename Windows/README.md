# Abu Cleaner für Windows

*Technical notes, in German. The English guide is on the [front page](../README.md).*

Eigene Fassung für Windows 10 und 11 (64 Bit), in C# mit .NET 10 und Avalonia, unabhängig von der [Mac-Version](../Mac/README.md).

**Nur benutzen?** Download und Schritt-für-Schritt-Anleitung stehen auf der [Startseite](../README.de.md#windows-installieren-und-starten).

| Ordner | Inhalt |
|---|---|
| `Core` | Suchen, Sicherheitsregeln, Papierkorb, Programme, Verlauf. Ohne Oberfläche. |
| `App` | Oberfläche, Lichtraum, Symbol neben der Uhr |
| `Tests` | Prüfprogramm für den Kern, läuft auf Mac und Windows, nur mit eigenen Testdateien |
| `UiTests` | Zeichnet jede Ansicht und bedient die App mit Maus und Tastatur, nur mit Beispieldaten |
| `Installer` | Installer (NSIS) und Anleitung zum Prüfprogramm |
| `Lizenzen` | Lizenzen der verwendeten Software |

## Bauen

Braucht das .NET SDK 10 und NSIS 3. `Scripts/build.sh` läuft auf dem Mac und schreibt nach `dist/` neben diesem Ordner:

- `Abu Cleaner Setup.exe`: Installer
- `Abu Cleaner Pruefung.zip`: Prüfprogramm für einen echten PC

## Was unter Windows anders ist

| Mac | Windows |
|---|---|
| Papierkorb über den Finder | Papierkorb über die Windows-Schnittstelle. Passt etwas nicht hinein, bleibt es liegen und wird nicht endgültig gelöscht. |
| App in den Papierkorb legen | Das Programm deinstalliert sich mit seinem eigenen Deinstallierer. Das lässt sich nicht zurückholen. |
| Reste über die App-Kennung | Reste nur am Namen erkennbar, deshalb nie vorausgewählt (außer der Startmenü-Verknüpfung) |
| `~/Library/Caches`, Protokolle | `%LOCALAPPDATA%`, `%APPDATA%`, `%TEMP%` nach festen Regeln je Programm |
| Anmeldeobjekte, LaunchAgents | Autostart in Registrierung und Startmenü. Einträge für alle Benutzer und Dienste werden nur gezeigt. |
| Menüleiste | Symbol neben der Uhr |
| Finder-Dienst, Kurzbefehle | Rechtsklick „Mit Abu Cleaner ansehen“, Adressen `abucleaner://…` |
| Festplattenvollzugriff | Nicht nötig, läuft ohne Administratorrechte |
| 1 GB = 1000 MB | 1 GB = 1024 MB, wie im Explorer |

Nicht enthalten: Widget, Temperaturanzeige, Entfernen von Store-Apps (dafür führt ein Knopf in die Windows-Einstellungen), geplante Aufgaben.

## Sprache

Die App startet auf Englisch, in den Einstellungen gibt es Deutsch. Jeder Text steht als Paar im Code: `L("English", "Deutsch")` für sofort Angezeigtes, `P(…)` für alles, was gespeichert oder später gezeigt wird (`Core/Language.cs`). `python3 Scripts/check-language.py` im Hauptordner meldet Texte, die nur in einer Sprache da sind. Der Installer richtet sich nach der Sprache von Windows. Das Prüfprogramm ist auf Deutsch.

## Netzwerktest

Windows bringt keinen eigenen Test mit, deshalb misst `Core/NetworkTest.cs` selbst: acht Verbindungen gleichzeitig, je 5 Sekunden herunter und hinauf, der Anlauf zählt nicht. Beim Upload gilt nur, was der Server bestätigt hat. Einstufung, Anzeigen und Testserver entsprechen der Mac-Version.

- **Windows 11:** Apples Testserver, wie auf dem Mac. Sie verlangen TLS 1.3.
- **Windows 10:** kennt kein TLS 1.3 und weicht auf Cloudflares öffentlichen Testserver aus. Der begrenzt große Tests je Internetanschluss; dann steht dort „Testserver ausgelastet“.
- **Von Windows selbst** (`Core/Platform/NetworkFacts.cs`): ob eine Verbindung besteht, ob sie getaktet ist (Hotspot, Mobilfunk), Kabel oder WLAN und der Empfang in dBm. Den WLAN-Namen fragt die App nie ab, dafür bräuchte sie die Standortfreigabe.

Ohne Internet ausprobieren: `"Abu Cleaner.exe" --demo <Ordner> --netz schwach`, auch `mittel`, `gut`, `mobil`, `hotspot`, `offline`, `server`, `voll`, `fehler`. Mit `--sprache de` startet das Beispiel auf Deutsch. Beispielordner anlegen: `"Abu Cleaner Pruefung.exe" --demo-anlegen <Ordner>`.

## Bleibt das Fenster leer?

Dann streikt meist der Grafiktreiber. An die Verknüpfung ` --grafik software` anhängen.

## Prüfliste für einen echten Windows-PC

1. **Prüfprogramm:** ZIP entpacken, `Abu Cleaner Pruefung.exe` starten. Am Ende muss „Alles in Ordnung“ stehen. Das prüft auch den echten Papierkorb. Mit `--netz` dahinter misst es zusätzlich die Internetverbindung.
2. **Installer:** installieren, App aus dem Startmenü öffnen, Rundgang ansehen. Ist alles auf Englisch? Läuft der Lichtraum flüssig? In den Einstellungen auf Deutsch umschalten, beenden, neu öffnen: noch Deutsch?
3. **Bereinigen:** Schnell bereinigen, Liste ansehen, bestätigen, danach „Zurückholen“. Ist alles wieder da?
4. **Große Datei:** eine Testdatei über 50 MB anlegen, unter „Speicher“ entfernen und im Papierkorb nachsehen.
5. **Programm:** ein unwichtiges Programm deinstallieren. Startet dessen Deinstallierer, und verschwindet es aus der Liste?
6. **Symbol neben der Uhr:** Öffnet ein Klick das kleine Fenster an der richtigen Stelle? Stimmen RAM und CPU ungefähr mit dem Task-Manager überein?
7. **Netzwerktest:** im Fenster neben der Uhr starten, mit WLAN, mit Kabel und ohne Verbindung. Passt der Wert zu einem anderen Speedtest? Stimmt „WLAN“ oder „Kabel“? Fragt er im Handy-Hotspot vorher nach?
8. **Wartung:** „Explorer neu starten“ und „Vorschaubilder erneuern“. Kommt die Taskleiste zurück?
9. **Explorer:** Rechtsklick auf einen Ordner, „Mit Abu Cleaner ansehen“ (Windows 11: erst „Weitere Optionen anzeigen“). Einen Ordner ins Fenster ziehen.
10. **Skalierung:** Anzeige auf 125 % oder 150 % stellen. Ist alles scharf und nichts abgeschnitten?
11. **OneDrive,** falls genutzt: Dateien, die nur online liegen, dürfen beim Suchen nicht heruntergeladen werden.
12. **Entfernen:** Abu Cleaner über die Windows-Einstellungen deinstallieren.
