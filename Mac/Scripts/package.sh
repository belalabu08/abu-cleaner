#!/bin/zsh
# Packt dist/Abu Cleaner.app in dist/Abu Cleaner.pkg. Baut nicht neu: Verpackt wird genau die vorhandene, geprüfte App.
# Das Paket ersetzt die App in „Programme“ vollständig. Danach entfernt `postinstall` weitere, ältere Kopien.
# Eine neuere Fassung überschreibt es nicht.
set -euo pipefail
cd "$(dirname "$0")/.."
app="../dist/Abu Cleaner.app"; out="../dist/Abu Cleaner.pkg"; id="app.abucleaner.mac"
[[ -d "$app" ]] || { echo "Zuerst Scripts/build.sh ausführen."; exit 1; }
codesign --verify --strict --deep "$app"
# Ohne festes Zertifikat verliert jede neue Fassung den Festplattenvollzugriff.
codesign -d -r- "$PWD/$app" 2>&1 | grep -q "certificate leaf" || { echo "Die App hat keine feste Signatur. Zuerst Scripts/build.sh ausführen."; exit 1; }
version=$(plutil -extract CFBundleShortVersionString raw "$app/Contents/Info.plist")
minimum=$(plutil -extract LSMinimumSystemVersion raw "$app/Contents/Info.plist")

work=build/paket; rm -rf $work; mkdir -p $work/root $work/texte $work/skripte
leaf=$(codesign -d -r- "$PWD/$app" 2>&1 | sed -n 's/.*certificate leaf = H"\([0-9a-f]*\)".*/\1/p')
[[ ${#leaf} == 40 ]] || { echo "Signatur nicht lesbar."; exit 1; }
sed "s/@LEAF@/$leaf/" Scripts/postinstall > $work/skripte/postinstall; chmod 755 $work/skripte/postinstall
ditto --norsrc --noextattr --noqtn "$app" "$work/root/Abu Cleaner.app"
# Immer nach „Programme“: Sonst sucht der Installer eine vorhandene Kopie und ersetzt sie dort, wo sie gerade liegt.
pkgbuild --analyze --root $work/root $work/teile.plist > /dev/null
plutil -replace 0.BundleIsRelocatable -bool NO $work/teile.plist
# „upgrade“ tauscht die ganze App in einem Schritt aus, von der alten bleibt nichts liegen.
plutil -replace 0.BundleOverwriteAction -string upgrade $work/teile.plist
COPYFILE_DISABLE=1 pkgbuild --root $work/root --component-plist $work/teile.plist --scripts $work/skripte --install-location /Applications \
  --identifier "$id.pkg" --version "$version" --ownership recommended $work/app.pkg > /dev/null

# Der Installer nimmt den Ordner, der zur Sprache des Macs passt, sonst Englisch.
closing() {
  mkdir -p $work/texte/$1.lproj
  print -r -- "\"NEWER_TITLE\" = \"$4\"; \"NEWER_TEXT\" = \"$5\";" > $work/texte/$1.lproj/Localizable.strings
  print -r -- "<!DOCTYPE html><html lang=\"$1\"><head><meta charset=\"utf-8\"><style>body{font:13px -apple-system,sans-serif}</style></head>
<body><h3>$2</h3><p>$3</p></body></html>" > $work/texte/$1.lproj/ende.html
}
closing en "Abu Cleaner is installed" "You’ll find it in your Applications folder. An older version was replaced, and your settings are still there. The first time you open the app, it gives you a quick tour. You can switch to German in Settings." \
  "A newer version is already installed" "Your Mac already has a newer version of Abu Cleaner. Nothing was changed."
closing de "Abu Cleaner ist installiert" "Du findest die App in „Programme“. Eine ältere Version wurde ersetzt, deine Einstellungen sind noch da. Beim ersten Öffnen zeigt die App dir kurz, was sie kann. Sie startet auf Englisch. Deutsch stellst du in den Einstellungen ein." \
  "Eine neuere Version ist schon installiert" "Auf diesem Mac ist bereits eine neuere Version von Abu Cleaner. Es wurde nichts geändert."
cat > $work/verteilung.xml <<XML
<?xml version="1.0" encoding="utf-8"?>
<installer-gui-script minSpecVersion="2">
  <title>Abu Cleaner</title>
  <options customize="never" require-scripts="false" hostArchitectures="arm64,x86_64"/>
  <domains enable_localSystem="true" enable_currentUserHome="false" enable_anywhere="false"/>
  <script><![CDATA[
    function isNotOlder() {
      var found = system.files.bundleAtPath('/Applications/Abu Cleaner.app');
      if (!found || system.compareVersions(found.CFBundleShortVersionString, '$version') <= 0) return true;
      my.result.type = 'Fatal';
      my.result.title = system.localizedString('NEWER_TITLE');
      my.result.message = system.localizedString('NEWER_TEXT');
      return false;
    }
  ]]></script>
  <installation-check script="isNotOlder()"/>
  <volume-check><allowed-os-versions><os-version min="$minimum"/></allowed-os-versions></volume-check>
  <conclusion file="ende.html" mime-type="text/html"/>
  <choices-outline><line choice="app"/></choices-outline>
  <choice id="app" title="Abu Cleaner" visible="false"><pkg-ref id="$id.pkg"/></choice>
  <pkg-ref id="$id.pkg" version="$version" onConclusion="none"><must-close><app id="$id"/></must-close></pkg-ref>
  <pkg-ref id="$id.pkg">app.pkg</pkg-ref>
</installer-gui-script>
XML
productbuild --distribution $work/verteilung.xml --resources $work/texte --package-path $work $work/roh.pkg > /dev/null
# Neu verpacken, damit der Benutzername dieses Macs nicht in den Verwaltungsdaten steht.
mkdir $work/teile; xar -xf $work/roh.pkg -C $work/teile   # nicht `pkgutil --expand`, das packt auch die Skripte aus
rm -f "$out"
(cd $work/teile; xar --distribution --compression none -cf ../fertig.pkg *)
mv $work/fertig.pkg "$out"
installer -pkg "$out" -pkginfo > /dev/null   # lesbar für den Installer
rm -rf $work
echo "Fertig: $out"
