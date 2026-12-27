# Roadmap

**English** · [Deutsch](#deutsch)

What’s done, what’s still open, and what this app won’t do. Updated 27 December 2026.

## Done

**Mac 2.2 and Windows 1.2**

- [x] Both apps start in English
- [x] Switch between English and German in Settings. The whole app changes right away and remembers your choice.
- [x] Everything is translated: buttons, hints, error messages, empty states, notifications, the menu bar and tray panel, the widget and the installers
- [x] A check that stops a text from being added in only one language ([`Scripts/check-language.py`](Scripts/check-language.py))
- [x] Mac: apps that belong to macOS (App Store, installers) can now be removed. Finder asks for the administrator password.
- [x] Mac: if an app can’t be removed, Abu Cleaner says why and opens the right setting
- [x] README in English and German

**Mac 2.1 and Windows 1.1**

- [x] First public version for Mac and Windows
- [x] Clean Up, Storage, Duplicates, Apps, Maintenance and History
- [x] Network test on both systems
- [x] Full Disk Access on the Mac survives updates

## Still open

- [ ] Windows: test on a real PC. So far it has only run in a simulated Windows environment. The checklist is in [`Windows/README.md`](Windows/README.md#prüfliste-für-einen-echten-windows-pc).
- [ ] Mac: confirm removing an app with Finder’s password prompt on real Macs, including macOS 14 to 26. So far it’s covered by automated tests with a stand-in for Finder.
- [ ] Mac: check the widget’s language after switching on an installed copy
- [ ] Translate the technical docs in `Mac/` and `Windows/`, which are in German

## Good to know

- System questions and the installers follow your computer’s language, not the setting in the app. An app can’t change that.
- Registering the app with Apple and Microsoft would remove the warning when you first open it. It costs money, so it isn’t planned for now.

## Not planned

- Antivirus or malware scanning
- Deleting anything without your OK

---

## Deutsch

Was fertig ist, was noch offen ist und was die App nicht machen wird. Stand: 27. Dezember 2026.

### Fertig

**Mac 2.2 und Windows 1.2**

- [x] Beide Apps starten auf Englisch
- [x] In den Einstellungen zwischen Englisch und Deutsch wechseln. Die ganze App schaltet sofort um und merkt sich die Auswahl.
- [x] Alles ist übersetzt: Knöpfe, Hinweise, Fehlermeldungen, leere Ansichten, Mitteilungen, das Fenster in Menüleiste und Infobereich, das Widget und die Installationsprogramme
- [x] Eine Prüfung verhindert, dass ein Text nur in einer Sprache dazukommt ([`Scripts/check-language.py`](Scripts/check-language.py))
- [x] Mac: Programme, die macOS gehören (App Store, Installationsprogramme), lassen sich jetzt entfernen. Der Finder fragt nach dem Administrator-Passwort.
- [x] Mac: Lässt sich ein Programm nicht entfernen, nennt Abu Cleaner den Grund und öffnet die richtige Einstellung
- [x] README auf Englisch und Deutsch

**Mac 2.1 und Windows 1.1**

- [x] Erste öffentliche Fassung für Mac und Windows
- [x] Bereinigen, Speicher, Doppeltes, Programme, Wartung und Verlauf
- [x] Netzwerktest auf beiden Systemen
- [x] Der Festplattenvollzugriff auf dem Mac übersteht Updates

### Noch offen

- [ ] Windows: auf einem echten PC testen. Bisher lief die App nur in einer nachgebildeten Windows-Umgebung. Die Prüfliste steht in [`Windows/README.md`](Windows/README.md#prüfliste-für-einen-echten-windows-pc).
- [ ] Mac: das Entfernen mit der Passwortabfrage des Finders auf echten Macs bestätigen, auch unter macOS 14 bis 26. Bisher prüfen das automatische Tests mit einem Ersatz für den Finder.
- [ ] Mac: nach dem Umschalten die Sprache des Widgets bei einer installierten App prüfen
- [ ] Die technischen Texte in `Mac/` und `Windows/` ins Englische übersetzen

### Gut zu wissen

- Fragen des Systems und die Installationsprogramme richten sich nach der Sprache des Computers, nicht nach der Einstellung in der App. Das kann eine App nicht ändern.
- Eine Registrierung bei Apple und Microsoft würde die Warnung beim ersten Öffnen verhindern. Sie kostet Geld und ist vorerst nicht geplant.

### Nicht geplant

- Virenschutz oder Suche nach Schadsoftware
- Etwas ohne dein Okay löschen
