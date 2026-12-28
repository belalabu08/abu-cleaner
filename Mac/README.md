# Abu Cleaner für Mac

*Technical notes, in German. The English guide is on the [front page](../README.md).*

Nativ in SwiftUI, ohne fremde Bibliotheken, ab macOS 14 auf Apple-Chips und Intel. Ins Internet geht nur der Netzwerktest, und nur auf Klick. Dazu holt macOS im Bereich „iCloud“ Vorschaubilder deiner Fotos aus iCloud, wenn sie auf dem Mac fehlen.

**Nur benutzen?** Download und Schritt-für-Schritt-Anleitung stehen auf der [Startseite](../README.de.md#mac-installieren-und-starten). Hier geht es um Einzelheiten und ums Selberbauen. Alle Befehle laufen in diesem Ordner.

Beim ersten Start zeigt ein kurzer Rundgang die Bereiche Bereinigen, Speicher, Doppeltes, iCloud, Programme und Wartung. Er lässt sich überspringen. Noch einmal ansehen: Einstellungen > „Einführung“.

## Was sie kann

| Bereich | Funktion |
| --- | --- |
| Übersicht | Mac untersuchen, belegten und freien Platz im Lichtspeicher sehen, begründete Vorschläge mit Risiko |
| Bereinigen | Geführt in wenigen Klicks, als „Schnell“ oder „Gründlich“ |
| Speicher | Der Lichtspeicher zeigt links den ganzen Mac (oben frei, unten belegt), rechts den geöffneten Ordner in Schichten: je höher, desto mehr Platz. Daneben dieselben Einträge der Größe nach, ein Klick öffnet die nächste Ebene. Dazu Dateitypen und große Dateien |
| Bereinigen, Ansicht „Einzeln“ | Zwischenspeicher, Protokolle, Temporäres, abgebrochene Downloads, alte Installationsdateien, Entwicklerdaten |
| Doppeltes | Gleiche Dateien und ähnliche Fotos vergleichen; mindestens eine Fassung bleibt immer |
| iCloud | Foto-Kopien und Video-Kopien in der Fotos-Mediathek finden; alle Fotos und Videos nach Art und Jahr filtern, nach Größe, Datum, Länge oder Auflösung sortieren und überall löschen; Dateien in iCloud Drive nur vom Mac entfernen oder überall löschen |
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

**Sprache:** Die App startet auf Englisch, egal welche Sprache der Mac hat. In den Einstellungen schaltest du auf Deutsch um. Im Code steht jeder Text als Paar, `L("English", "Deutsch")` für sofort Angezeigtes und `P(…)` für alles, was gespeichert oder später gezeigt wird (`Sources/Shared/Language.swift`). `python3 Scripts/check-language.py` im Hauptordner meldet Texte, die nur in einer Sprache da sind. Der Verlauf auf der Festplatte behält sein bisheriges Format.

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
- Abu Cleaner selbst fragt nie nach einem Passwort und führt nichts mit Administratorrechten aus. Braucht ein Programm das Administrator-Passwort, verschiebt es der Finder und fragt selbst danach (siehe unten).

## Berechtigungen

- **Festplattenvollzugriff:** macht Messung, Restesuche und Papierkorb vollständig. Die Einführung und die Einstellungen zeigen, wie es geht.
- **Dateien und Ordner:** Ohne Vollzugriff fragt macOS bei der ersten Suche einzeln.
- **Fotos:** macOS fragt, wenn du den Bereich „iCloud“ zum ersten Mal nutzt, und noch einmal vor jedem Löschen.
- **iCloud Drive:** Ohne Vollzugriff fragt macOS, wenn du die Ansicht „Dateien“ zum ersten Mal nutzt.
- **App-Verwaltung:** macOS fragt, wenn du das erste Programm entfernst.
- **Automation > Finder:** macOS fragt, wenn du das erste Programm entfernst, das ein Administrator-Passwort braucht.
- **Mitteilungen:** nur, wenn du sie einschaltest.

macOS verrät Apps nicht, ob der Festplattenvollzugriff an ist. Abu Cleaner prüft deshalb, ob sich einer von mehreren geschützten Orten öffnen lässt (`DiskAccess` in `Sources/Core/Volume.swift`): beim Start, bei jedem Wechsel zur App, beim Öffnen des Menüs und laufend, solange die Anleitung zu sehen ist.

Die Freigabe hängt an der Signatur der App. `Scripts/sign.sh` signiert jede Fassung mit demselben eigenen Zertifikat, damit sie Updates übersteht. Es entsteht beim ersten Bauen im Ordner `Signatur/` neben `Mac/`: nicht weitergeben, nicht löschen, nicht hochladen. Wer selbst baut, bekommt ein eigenes. **Einmalig beim Wechsel von 2.0 auf 2.1** muss der Zugriff neu erteilt werden, weil 2.0 noch kein festes Zertifikat hatte: alten Eintrag mit „–“ entfernen, App neu hinzufügen.

### Programme löschen

Zwei Hürden sehen für eine App gleich aus („keine Rechte“), brauchen aber Verschiedenes:

| Programm | Hürde | Lösung |
| --- | --- | --- |
| selbst in „Programme“ gezogen | App-Verwaltung | Schalter in den Systemeinstellungen |
| aus dem App Store oder von einem Installer, gehört `root` oder einem anderen Benutzer | Dateirechte | Administrator-Passwort. Die App-Verwaltung ändert daran nichts. |

`Sources/Core/Obstacle.swift` sieht am Programm nach, welche Hürde es ist. Im zweiten Fall beauftragt `Sources/Core/FinderMover.swift` den Finder per Apple Event, wie beim Ziehen in den Papierkorb. `NSWorkspace.recycle` genügt nicht: Es arbeitet mit den Rechten der eigenen App und scheitert genauso. „Zurückholen“ geht denselben Weg. Dafür braucht die signierte App die Berechtigung in `Resources/App.entitlements` und `NSAppleEventsUsageDescription`.

## Gestaltung

Das Zeichen ist der Lichtkern: ein heller Punkt in einer offenen Bahn. `Sources/Shared/LightCore.swift` zeichnet ihn für App-Symbol, Oberfläche, Menüleiste und Widget. Farben stehen in `Sources/App/Theme.swift`, Verläufe und Bewegungen in `Sources/App/Brand.swift`. Ist in macOS „Bewegung reduzieren“ eingeschaltet, blendet die App nur noch kurz über.

Hinter dem ganzen Fenster liegt ein bewegter Lichtraum: Die Seitenleiste ist Nacht, der Inhalt Tag, dazwischen ein weicher Horizont. Große Zahlen und laufende Arbeit stehen auf einer Bühne, einem Fenster in die Nacht mit klarem Rand (`nightStage()`); Titel, Umschalter und Seitenleiste behalten dadurch in jedem Bereich ihren Platz. `Sources/App/LightShader.swift` rechnet ihn auf dem Grafikchip und wird beim Start übersetzt, `Sources/App/LightField.swift` steuert ihn. Er pausiert, sobald Abu Cleaner nicht vorn ist, und steht bei „Bewegung reduzieren“ still. Ohne passenden Grafikchip zeigt die App ruhende Verläufe.

Der Lichtspeicher ist ein Glasgefäß in diesem Raum: oben Nachthimmel für freien Platz, darunter leuchtende Schichten für belegten, auf der Oberfläche schwimmt der Lichtkern. Die Höhen sind maßstabsgetreu, die Wellen verlaufen parallel und verfälschen sie nicht. Ist kaum noch etwas frei, färbt sich die Oberfläche korallenrot. `Sources/App/VesselView.swift` ordnet die Schichten, gezeichnet werden sie im Shader.

## Bekannte Grenzen

- Eigene Bausteine in der Kurzbefehle-App und direkte Spotlight-Aktionen brauchen App Intents. Deren Metadaten erzeugt nur das vollständige Xcode. Bis dahin gibt es die Adressen oben und Spotlight-Einträge.
- Ähnliche Fotos: Zwei Verfahren müssen übereinstimmen. Stark beschnittene oder gedrehte Fassungen werden deshalb übersehen. Die Mediathek der Fotos-App hat dafür den Bereich „iCloud“; Videos und Bildschirmfotos vergleicht er nicht.
- Größen in der Mediathek: Ab macOS 27 nennt Apple sie offiziell (`PHAssetResource.dataSize`), davor liest Abu Cleaner einen undokumentierten Wert. Fehlt er, steht das Objekt beim Sortieren am Ende und zählt nicht zur Summe. Gemeint ist die Größe samt Live-Film und Bearbeitungen.
- Video-Kopien erkennt die App an Vorschaubild, Länge (höchstens 0,1 Sekunden Unterschied) und Aufnahmezeit. Den ganzen Film vergleicht sie nicht. Gekürzte Fassungen gelten nicht als Kopie, bloß ähnliche Videos werden nie von selbst ausgewählt.
- iCloud Drive: Gezeigt werden Dateien ab 1 MB aus iCloud Drive, aus „Schreibtisch & Dokumente“ (falls abgeglichen) und aus Pages, Numbers, Keynote, Vorschau, TextEdit und QuickTime. Daten anderer Programme, Pakete wie Mediatheken und geteilte Dateien, die anderen gehören, bleiben außen vor. Ordner, deren Inhalt dieser Mac noch nicht kennt, werden gezählt, aber nicht geladen.
- Welche Programme beim Anmelden aufgehen, gibt macOS anderen Apps nicht preis. Abu Cleaner öffnet dafür die Systemeinstellungen.
- Wozu ein Hintergrunddienst dient, schätzt Abu Cleaner aus seinem Namen. Deshalb steht „vermutlich“ dabei.
- Reste bereits gelöschter Programme werden nicht gesucht, nur verwaiste Autostart-Einträge.
- Die Wirkung der RAM-Bereinigung ist vorübergehend: Programme holen sich Speicher zurück, wenn sie ihn brauchen. Dauerhaft hilft nur, Programme zu beenden.
- GPU-Auslastung zeigt der Monitor nicht. macOS dokumentiert keinen Wert dafür, und der interne Zähler lag im Test weit daneben (16 % echte GPU-Zeit, gemeldet 79 %).
- RAM zählt Programme, fest reservierten und komprimierten Speicher. Zwischengespeicherte Dateien zählen nicht, weil macOS sie sofort freigibt.
- Netzwerk zählt WLAN und Ethernet.
- Der Netzwerktest nutzt `networkQuality` von macOS mit Apples Servern. Er überträgt je nach Leitung einige hundert MB, im Hotspot fragt er deshalb vorher. Die Antwortzeit gilt bis zu Apples nächstem Server und zählt nicht ins Urteil.
- „macOS und Übriges“ ist der Rest der Rechnung und lässt sich nicht aufschlüsseln.
- Nur in iCloud liegende Dateien werden nie heruntergeladen. Außerhalb des Bereichs „iCloud“ werden sie übersprungen. Bei Fotos kommen höchstens Vorschaubilder aus iCloud.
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

Das Paket ersetzt die App in „Programme“ in einem Schritt. Danach entfernt [`Scripts/postinstall`](Scripts/postinstall) weitere, gleich alte oder ältere Kopien in `/Applications` und `~/Applications`, erkannt an Kennung und Signatur. Über eine neuere Fassung installiert es nicht. Für jede Veröffentlichung müssen deshalb Versions- und Buildnummer in beiden `Info.plist` steigen.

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
