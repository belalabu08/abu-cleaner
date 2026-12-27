#!/bin/zsh
# Baut die Windows-Fassung auf einem Mac oder unter Linux:
#   dist/Abu Cleaner Setup.exe        Installer
#   dist/Abu Cleaner Pruefung.zip     Prüfprogramm für einen echten Windows-PC
# Braucht: .NET SDK 10 (dotnet) und NSIS 3 (makensis). Jeder Lauf nimmt einen frischen Ordner in $ABU_BUILD
# oder im Wegwerfordner des Systems. Das Skript löscht nichts.
set -eu; setopt extendedglob
export LC_ALL=de_DE.UTF-8 # sonst liest makensis keine Umlaute
cd "${0:A:h}/.."
dist="${0:A:h:h:h}/dist"; version=1.2.0
export ABU_BUILD="${ABU_BUILD:-$(mktemp -d)}"
mkdir -p "$ABU_BUILD" "$dist"; work="$(mktemp -d "$ABU_BUILD/paket.XXXXXX")"

echo "Symbole zeichnen"
dotnet build UiTests -c Debug -v quiet --nologo
dotnet "$ABU_BUILD/bin/AbuCleaner.UiTests/Debug/net10.0/Abu Cleaner Bilder.dll" --symbole "$work/bilder"

echo "Programm bauen"
export ABU_ICON="$work/bilder/AbuCleaner.ico"
flags=(-c Release -r win-x64 --self-contained -v quiet --nologo -p:PublishSingleFile=true -p:PublishTrimmed=true -p:TrimmerRemoveSymbols=true)
dotnet publish App $flags -p:PublishReadyToRun=true -o "$work/app"
dotnet publish Tests $flags -p:PublishReadyToRun=true -o "$work/Abu Cleaner Pruefung"

echo "Installer packen"
# Der Entferner löscht genau diese Dateien und sonst nichts.
for file in "$work/app"/^*.pdb; do print -r -- 'Delete "$INSTDIR\'"${file:t}\""; done > "$work/liste.nsh"
makensis -V2 -INPUTCHARSET UTF8 -DAPP="$work/app" -DBILDER="$work/bilder" -DLISTE="$work/liste.nsh" -DVERSION=$version \
  -DGROESSE=$(du -ck "$work/app"/^*.pdb | tail -1 | cut -f1) -DAUSGABE="$work/Abu Cleaner Setup.exe" Installer/AbuCleaner.nsi

cp Installer/Anleitung.txt "$work/Abu Cleaner Pruefung/"
(cd "$work"; zip -qrX pruefung.zip "Abu Cleaner Pruefung" -x "*.pdb")
mv -f "$work/Abu Cleaner Setup.exe" "$dist/"; mv -f "$work/pruefung.zip" "$dist/Abu Cleaner Pruefung.zip"
echo "Fertig:"; ls -lh "$dist/Abu Cleaner Setup.exe" "$dist/Abu Cleaner Pruefung.zip" | awk '{print $5, $9, $10, $11, $12}'
