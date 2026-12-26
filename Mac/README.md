# Abu Cleaner für Mac

Nativ in SwiftUI, ohne fremde Bibliotheken, ab macOS 14 auf Apple-Chips und Intel. Ins Internet geht nur der Netzwerktest, und nur auf Klick.

**Nur benutzen?** Download und Schritt-für-Schritt-Anleitung stehen auf der [Startseite](../README.md#mac-installieren-und-starten). Hier geht es um Einzelheiten und ums Selberbauen. Alle Befehle laufen in diesem Ordner.

Beim ersten Start zeigt ein kurzer Rundgang die fünf Bereiche Bereinigen, Speicher, Doppeltes, Programme und Wartung. Er lässt sich überspringen. Noch einmal ansehen: Einstellungen > „Einführung“.

## Was sie kann

| Bereich | Funktion |
| --- | --- |
| Übersicht | Mac untersuchen, belegten und freien Platz im Lichtspeicher sehen, begründete Vorschläge mit Risiko |
| Bereinigen | Geführt in wenigen Klicks, als „Schnell“ oder „Gründlich“ |
| Speicher | Der Lichtspeicher zeigt links den ganzen Mac (oben frei, unten belegt), rechts den geöffneten Ordner in Schichten: je höher, desto mehr Platz. Daneben dieselben Einträge der Größe nach, ein Klick öffnet die nächste Ebene. Dazu Dateitypen und große Dateien |
| Bereinigen, Ansicht „Einzeln“ | Zwischenspeicher, Protokolle, Temporäres, abgebrochene Downloads, alte Installationsdateien, Entwicklerdaten |
| Doppeltes | Gleiche Dateien und ähnliche Fotos vergleichen; mindestens eine Fassung bleibt immer |
| Programme | Programm samt zugehöriger Dateien entfernen; Autostart verstehen und Dienste anhalten |
| Wartung | Papierkorb leeren, Temporäres prüfen, kleine Handgriffe, Anleitungen |
| Verlauf | Bericht je Sitzung, Entferntes zurücklegen, Kurve des freien Speichers |

### Geführt bereinigen

Variante wählen, Fund ansehen, bestätigen, Ergebnis sehen. Danach lässt sich alles zurücklegen oder der Platz mit einer zweiten Bestätigung sofort freigeben. Dabei wird nur gelöscht, was eben aufgeräumt wurde.

| | Schnell | Gründlich |
| --- | --- | --- |
| Zwischenspeicher | Programme und Browser, ab 1 MB | alle bekannten, ab 100 KB |
| Protokolle, Temporäres, abgebrochene Downloads | ja | ja |
| Entwicklerdaten, verwaiste Autostart-Einträge | nein | ja |
| Alte Installationsdateien, Papierkorb | zum Dazuwählen | zum Dazuwählen |
| Doppelte Dateien ab 1 MB | nein | zum Dazuwählen |

- Vorausgewählt ist nur, was Programme selbst neu anlegen oder laden, und Autostart-Einträge ohne Programm. Persönliches wählst du selbst dazu.
- „Schnell“ beginnt nach 20 Sekunden keinen neuen Ordner mehr und sagt es, falls etwas fehlt.
- Daten laufender Programme bleiben außen vor. Beende die Programme und suche neu, wenn du sie einschließen willst.
- Kopien in iCloud Drive und Kopien, die keinen eigenen Platz belegen, werden nicht angeboten. Du findest sie unter „Doppeltes“.
- Große alte Dateien und selten benutzte Programme löscht der geführte Ablauf nie. „Gründlich“ verweist am Ende darauf.

**Erscheinungsbild:** In den Einstellungen wählst du „Wie macOS“, „Hell“ oder „Dunkel“, nur für Abu Cleaner.

**Was wird gelöscht?** Neben jedem Eintrag, der sich entfernen lässt, steht ein kleines „i“. Es erklärt, was das ist, was gerade darin liegt und was nach dem Löschen passiert. Die Texte stehen in `Sources/Core/Explanation.swift` und müssen mit, wenn sich die Löschregeln ändern.

**Einfacher Modus:** zeigt nur Übersicht, Bereinigen, Speicher, Doppeltes, Programme und Verlauf. Entwicklerdaten, Terminalbefehle und unsicher zugeordnete Programmreste blendet er aus.

## Überall erreichbar

- **Menüleiste:** nur das Symbol. Ein Klick zeigt RAM, CPU, freien Speicher, Netzwerk und Akku sowie „RAM bereinigen“, „Bereinigen“, „Papierkorb“, „Große Dateien“, „Netzwerktest“ und „Apps beenden“. Gemessen wird nur, solange das Fenster offen ist. Abschaltbar.
- **RAM bereinigen:** Abu Cleaner fordert kurz Speicher an (höchstens ein Viertel des RAM, nie über 4 GB) und gibt ihn sofort zurück. macOS wirft dabei entbehrliche Puffer weg und komprimiert Ungenutztes. Angezeigt wird der gemessene Unterschied vorher/nachher. Bei Speicherdruck oder beginnender Auslagerung hört es sofort auf. Es beendet keine App.
- **Apps beenden:** zeigt die größten Programme im RAM. Beendet wird erst nach einer Rückfrage und nie erzwungen, Ungesichertes fragt die App selbst ab.
- **Finder:** Rechtsklick auf Datei oder Ordner, „Schnellaktionen“ oder „Dienste“ > „Mit Abu Cleaner ansehen“. Oder ins Fenster ziehen.
- **Spotlight:** nach „Abu Cleaner“ oder einer Aktion wie „Große Dateien finden“ suchen.
- **Widget:** Schreibtisch > Widgets bearbeiten > Abu Cleaner.
- **Kurzbefehle:** Aktion „URL öffnen“ mit einer dieser Adressen. Sie öffnen nur Bereiche oder starten die Untersuchung; entfernen können sie nichts.

  `abucleaner://untersuchen`, `abucleaner://speicher`, `abucleaner://grosse`, `abucleaner://aufraeumen`, `abucleaner://doppeltes`, `abucleaner://fotos`, `abucleaner://programme`, `abucleaner://autostart`, `abucleaner://papierkorb`, `abucleaner://verlauf`

## Sicherheitsregeln

- Vor jedem Entfernen steht eine Liste mit Pfaden, Größen und Risiko, die du bestätigst.
- Entferntes kommt in den Papierkorb. Endgültig gelöscht wird nur, wenn du unter „Wartung“ den Papierkorb leerst oder es beim Bereinigen ausdrücklich bestätigst, und dann genau das, was die Liste gezeigt hat.
- Erlaubt ist nur, was `Sources/Core/SafetyPolicy.swift` ausdrücklich zulässt. Systemdateien, Schlüsselbund, Mediatheken und Apple-Programme sind gesperrt.
- Unmittelbar vorher wird jedes Objekt erneut geprüft. Hat es sich verändert, bleibt es liegen. Gleiche Dateien werden Byte für Byte verglichen.
- Dienste hält Abu Cleaner über den von macOS vorgesehenen Schalter an (`launchctl disable`). Das wirkt ab der nächsten Anmeldung und ist umkehrbar.
- Die App fragt nie nach einem Passwort und führt nichts mit Administratorrechten aus.

## Berechtigungen

- **Festplattenvollzugriff:** macht Messung, Restesuche und Papierkorb vollständig. Die Einführung und die Einstellungen zeigen, wie es geht.
- **Dateien und Ordner:** Ohne Vollzugriff fragt macOS bei der ersten Suche einzeln.
- **App-Verwaltung:** macOS fragt, wenn du das erste Programm entfernst.
- **Mitteilungen:** nur, wenn du sie einschaltest.

macOS verrät Apps nicht, ob der Festplattenvollzugriff an ist. Abu Cleaner prüft deshalb, ob sich einer von mehreren geschützten Orten öffnen lässt (`DiskAccess` in `Sources/Core/Volume.swift`): beim Start, bei jedem Wechsel zur App, beim Öffnen des Menüs und laufend, solange die Anleitung zu sehen ist.

Die Freigabe hängt an der Signatur der App. `Scripts/sign.sh` signiert jede Fassung mit demselben eigenen Zertifikat, damit sie Updates übersteht. Es entsteht beim ersten Bauen im Ordner `Signatur/` neben `Mac/`: nicht weitergeben, nicht löschen, nicht hochladen. Wer selbst baut, bekommt ein eigenes. **Einmalig beim Wechsel von 2.0 auf 2.1** muss der Zugriff neu erteilt werden, weil 2.0 noch kein festes Zertifikat hatte: alten Eintrag mit „–“ entfernen, App neu hinzufügen.

## Gestaltung

Das Zeichen ist der Lichtkern: ein heller Punkt in einer offenen Bahn. `Sources/Shared/LightCore.swift` zeichnet ihn für App-Symbol, Oberfläche, Menüleiste und Widget. Farben stehen in `Sources/App/Theme.swift`, Verläufe und Bewegungen in `Sources/App/Brand.swift`. Ist in macOS „Bewegung reduzieren“ eingeschaltet, blendet die App nur noch kurz über.

Hinter dem ganzen Fenster liegt ein bewegter Lichtraum: Die Seitenleiste ist Nacht, der Inhalt Tag, dazwischen ein weicher Horizont. Große Zahlen und laufende Arbeit stehen auf einer Bühne, einem Fenster in die Nacht mit klarem Rand (`nightStage()`); Titel, Umschalter und Seitenleiste behalten dadurch in jedem Bereich ihren Platz. `Sources/App/LightShader.swift` rechnet ihn auf dem Grafikchip und wird beim Start übersetzt, `Sources/App/LightField.swift` steuert ihn. Er pausiert, sobald Abu Cleaner nicht vorn ist, und steht bei „Bewegung reduzieren“ still. Ohne passenden Grafikchip zeigt die App ruhende Verläufe.

Der Lichtspeicher ist ein Glasgefäß in diesem Raum: oben Nachthimmel für freien Platz, darunter leuchtende Schichten für belegten, auf der Oberfläche schwimmt der Lichtkern. Die Höhen sind maßstabsgetreu, die Wellen verlaufen parallel und verfälschen sie nicht. Ist kaum noch etwas frei, färbt sich die Oberfläche korallenrot. `Sources/App/VesselView.swift` ordnet die Schichten, gezeichnet werden sie im Shader.

## Bekannte Grenzen

- Eigene Bausteine in der Kurzbefehle-App und direkte Spotlight-Aktionen brauchen App Intents. Deren Metadaten erzeugt nur das vollständige Xcode. Bis dahin gibt es die Adressen oben und Spotlight-Einträge.
- Ähnliche Fotos: Zwei Verfahren müssen übereinstimmen. Stark beschnittene oder gedrehte Fassungen werden deshalb übersehen. Die Mediathek der Fotos-App bleibt außen vor.
- Welche Programme beim Anmelden aufgehen, gibt macOS anderen Apps nicht preis. Abu Cleaner öffnet dafür die Systemeinstellungen.
- Wozu ein Hintergrunddienst dient, schätzt Abu Cleaner aus seinem Namen. Deshalb steht „vermutlich“ dabei.
- Reste bereits gelöschter Programme werden nicht gesucht, nur verwaiste Autostart-Einträge.
- Die Wirkung der RAM-Bereinigung ist vorübergehend: Programme holen sich Speicher zurück, wenn sie ihn brauchen. Dauerhaft hilft nur, Programme zu beenden.
- GPU-Auslastung zeigt der Monitor nicht. macOS dokumentiert keinen Wert dafür, und der interne Zähler lag im Test weit daneben (16 % echte GPU-Zeit, gemeldet 79 %).
- RAM zählt Programme, fest reservierten und komprimierten Speicher. Zwischengespeicherte Dateien zählen nicht, weil macOS sie sofort freigibt.
- Netzwerk zählt WLAN und Ethernet.
- Der Netzwerktest nutzt `networkQuality` von macOS mit Apples Servern. Er überträgt je nach Leitung einige hundert MB, im Hotspot fragt er deshalb vorher. Die Antwortzeit gilt bis zu Apples nächstem Server und zählt nicht ins Urteil.
- „macOS und Übriges“ ist der Rest der Rechnung und lässt sich nicht aufschlüsseln.
- Nur in iCloud liegende Dateien werden übersprungen und nie heruntergeladen.
- Es gibt keine automatischen Updates und keine geplanten Läufe.

## Entwickeln

Es genügen die Command Line Tools (`xcode-select --install`), Xcode ist nicht nötig. Ergebnisse landen in `dist/` neben `Mac/`.

```bash
Scripts/build.sh --zip
```

Installationspaket aus der fertigen App, ohne neu zu bauen:

```bash
Scripts/package.sh
```

Schnelle Fassung nur für diesen Mac:

```bash
Scripts/build.sh --probe
```

```bash
Scripts/test.sh
```

```bash
Scripts/demo.sh --start
```

`demo.sh` startet die App mit künstlichen Dateien in `build/demo`. Echte Dateien bleiben dabei unberührt.
