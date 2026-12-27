; Installer für Abu Cleaner. Nur für den angemeldeten Benutzer, ohne Administratorrechte.
; Scripts/build.sh gibt vor: APP (Ordner mit dem fertigen Programm), BILDER, LISTE, AUSGABE, VERSION, GROESSE (KB)
Unicode true
ManifestDPIAware true
SetCompressor /SOLID lzma
RequestExecutionLevel user

!include "MUI2.nsh"
!include "x64.nsh"
!include "WinVer.nsh"
!include "FileFunc.nsh"

!define NAME "Abu Cleaner"
!define EXE "Abu Cleaner.exe"
!define EINTRAG "Software\Microsoft\Windows\CurrentVersion\Uninstall\AbuCleaner"
!define KLASSEN "Software\Classes"

Name "${NAME}"
OutFile "${AUSGABE}"
InstallDir "$LOCALAPPDATA\Programs\Abu Cleaner"
InstallDirRegKey HKCU "${EINTRAG}" "InstallLocation"
BrandingText " "

VIProductVersion "${VERSION}.0"
VIAddVersionKey /LANG=1033 "ProductName" "${NAME}"
VIAddVersionKey /LANG=1033 "FileDescription" "${NAME} Setup"
VIAddVersionKey /LANG=1033 "FileVersion" "${VERSION}"
VIAddVersionKey /LANG=1033 "ProductVersion" "${VERSION}"
VIAddVersionKey /LANG=1033 "LegalCopyright" ""

!define MUI_ICON "${BILDER}/AbuCleaner.ico"
!define MUI_UNICON "${BILDER}/AbuCleaner.ico"
!define MUI_WELCOMEFINISHPAGE_BITMAP "${BILDER}/Seite.bmp"
!define MUI_WELCOMEFINISHPAGE_BITMAP_STRETCH AspectFitHeight
!define MUI_ABORTWARNING

!define MUI_WELCOMEPAGE_TITLE "Abu Cleaner"
!define MUI_WELCOMEPAGE_TEXT "$(Willkommen)"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_TITLE "$(Fertig)"
!define MUI_FINISHPAGE_TEXT "$(Installiert)"
!define MUI_FINISHPAGE_RUN "$INSTDIR\${EXE}"
!define MUI_FINISHPAGE_RUN_TEXT "$(Oeffnen)"
!define MUI_FINISHPAGE_SHOWREADME ""
!define MUI_FINISHPAGE_SHOWREADME_TEXT "$(Desktop)"
!define MUI_FINISHPAGE_SHOWREADME_NOTCHECKED
!define MUI_FINISHPAGE_SHOWREADME_FUNCTION AufDenDesktop
!insertmacro MUI_PAGE_FINISH

!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
; Englisch steht zuerst und gilt damit überall, wo Windows nicht auf Deutsch läuft.
!insertmacro MUI_LANGUAGE "English"
!insertmacro MUI_LANGUAGE "German"
LangString Willkommen 1033 "More space on your PC.$\r$\n$\r$\nInstalling needs no administrator rights and applies only to you. Abu Cleaner never deletes anything you haven’t seen and confirmed first."
LangString Willkommen 1031 "Mehr Platz auf deinem PC.$\r$\n$\r$\nDie Installation braucht keine Administratorrechte und gilt nur für dich. Abu Cleaner löscht nichts, was du nicht vorher gesehen und bestätigt hast."
LangString Fertig 1033 "Done"
LangString Fertig 1031 "Fertig"
LangString Installiert 1033 "Abu Cleaner is installed. You’ll find it in the Start menu."
LangString Installiert 1031 "Abu Cleaner ist installiert. Du findest es im Startmenü."
LangString Oeffnen 1033 "Open Abu Cleaner"
LangString Oeffnen 1031 "Abu Cleaner öffnen"
LangString Desktop 1033 "Add an icon to the desktop"
LangString Desktop 1031 "Symbol auf dem Desktop"
LangString Laeuft 1033 "Abu Cleaner is still running.$\r$\n$\r$\nClick its icon next to the clock, then the power button at the bottom right. After that, setup continues here."
LangString Laeuft 1031 "Abu Cleaner läuft noch.$\r$\n$\r$\nKlicke neben der Uhr auf das Symbol, dann unten rechts auf den Ausschalter. Danach geht es hier weiter."
LangString System 1033 "Abu Cleaner needs 64-bit Windows 10 or 11."
LangString System 1031 "Abu Cleaner braucht Windows 10 oder 11 mit 64 Bit."
LangString Gesperrt 1033 "This folder can’t be written to:$\r$\n$INSTDIR"
LangString Gesperrt 1031 "In diesen Ordner lässt sich nichts schreiben:$\r$\n$INSTDIR"
LangString Ansehen 1033 "Inspect with Abu Cleaner"
LangString Ansehen 1031 "Mit Abu Cleaner ansehen"
LangString Auch 1033 "Also delete Abu Cleaner’s history and settings?$\r$\n$\r$\nYour own files and the Recycle Bin stay as they are either way."
LangString Auch 1031 "Auch Verlauf und Einstellungen von Abu Cleaner löschen?$\r$\n$\r$\nDeine eigenen Dateien und der Papierkorb bleiben in jedem Fall, wie sie sind."

; Läuft die App noch, wäre sie gesperrt oder mitten im Aufräumen. Sie wird nie von hier aus beendet.
!macro WARTE_AUF_ENDE UN
Function ${UN}WarteAufEnde
  nochmal:
  System::Call 'kernel32::OpenMutexW(i 0x100000, i 0, w "Local\AbuCleaner.Fenster") p .r0'
  ${If} $0 P= 0
    Return
  ${EndIf}
  System::Call 'kernel32::CloseHandle(p r0)'
  MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "$(Laeuft)" /SD IDCANCEL IDRETRY nochmal
  SetErrorLevel 2
  Quit
FunctionEnd
!macroend
!insertmacro WARTE_AUF_ENDE ""
!insertmacro WARTE_AUF_ENDE "un."

Function .onInit
  ${IfNot} ${RunningX64}
  ${OrIfNot} ${AtLeastWin10}
    MessageBox MB_ICONSTOP "$(System)" /SD IDOK
    SetErrorLevel 3
    Quit
  ${EndIf}
  Call WarteAufEnde
FunctionEnd

Function un.onInit
  Call un.WarteAufEnde
FunctionEnd

Function AufDenDesktop
  CreateShortcut "$DESKTOP\${NAME}.lnk" "$INSTDIR\${EXE}"
FunctionEnd

Section "Abu Cleaner"
  ; Immer ein eigener Ordner, damit beim Entfernen nichts Fremdes danebenliegt.
  ${GetFileName} "$INSTDIR" $0
  ${If} $0 != "${NAME}"
    StrCpy $INSTDIR "$INSTDIR\${NAME}"
  ${EndIf}
  SetOutPath "$INSTDIR"
  ClearErrors
  File /x "*.pdb" "${APP}/*.*"
  ${If} ${Errors}
    MessageBox MB_ICONSTOP "$(Gesperrt)" /SD IDOK
    SetErrorLevel 4
    Abort
  ${EndIf}
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  Delete "$INSTDIR\Entfernen.exe" ; so hieß er bis Fassung 1.1
  CreateShortcut "$SMPROGRAMS\${NAME}.lnk" "$INSTDIR\${EXE}"

  WriteRegStr HKCU "${EINTRAG}" "DisplayName" "${NAME}"
  WriteRegStr HKCU "${EINTRAG}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${EINTRAG}" "DisplayIcon" "$INSTDIR\${EXE}"
  WriteRegStr HKCU "${EINTRAG}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${EINTRAG}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKCU "${EINTRAG}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
  WriteRegDWORD HKCU "${EINTRAG}" "EstimatedSize" ${GROESSE}
  WriteRegDWORD HKCU "${EINTRAG}" "NoModify" 1
  WriteRegDWORD HKCU "${EINTRAG}" "NoRepair" 1

  ; Rechtsklick im Explorer, wie der Finder-Dienst auf dem Mac
  WriteRegStr HKCU "${KLASSEN}\Directory\shell\AbuCleaner" "" "$(Ansehen)"
  WriteRegStr HKCU "${KLASSEN}\Directory\shell\AbuCleaner" "Icon" "$INSTDIR\${EXE}"
  WriteRegStr HKCU "${KLASSEN}\Directory\shell\AbuCleaner\command" "" '"$INSTDIR\${EXE}" --ansehen "%1"'
  WriteRegStr HKCU "${KLASSEN}\*\shell\AbuCleaner" "" "$(Ansehen)"
  WriteRegStr HKCU "${KLASSEN}\*\shell\AbuCleaner" "Icon" "$INSTDIR\${EXE}"
  WriteRegStr HKCU "${KLASSEN}\*\shell\AbuCleaner\command" "" '"$INSTDIR\${EXE}" --ansehen "%1"'
  ; Kurzbefehle: abucleaner://…
  WriteRegStr HKCU "${KLASSEN}\abucleaner" "" "URL:Abu Cleaner"
  WriteRegStr HKCU "${KLASSEN}\abucleaner" "URL Protocol" ""
  WriteRegStr HKCU "${KLASSEN}\abucleaner\shell\open\command" "" '"$INSTDIR\${EXE}" "%1"'
SectionEnd

Section "Uninstall"
  ; Nur die Dateien, die der Installer selbst angelegt hat. Ordner verschwinden nur, wenn sie leer sind.
  !include "${LISTE}"
  Delete "$INSTDIR\Uninstall.exe"
  SetOutPath "$TEMP"
  RMDir "$INSTDIR"
  Delete "$SMPROGRAMS\${NAME}.lnk"
  Delete "$DESKTOP\${NAME}.lnk"
  DeleteRegKey HKCU "${KLASSEN}\Directory\shell\AbuCleaner"
  DeleteRegKey HKCU "${KLASSEN}\*\shell\AbuCleaner"
  DeleteRegKey HKCU "${KLASSEN}\abucleaner"
  DeleteRegKey HKCU "${EINTRAG}"
  MessageBox MB_YESNO|MB_ICONQUESTION|MB_DEFBUTTON2 "$(Auch)" /SD IDNO IDNO behalten
  Delete "$LOCALAPPDATA\Abu Cleaner\einstellungen.json"
  Delete "$LOCALAPPDATA\Abu Cleaner\verlauf.json"
  Delete "$LOCALAPPDATA\Abu Cleaner\speicherverlauf.json"
  RMDir "$LOCALAPPDATA\Abu Cleaner"
  behalten:
SectionEnd
