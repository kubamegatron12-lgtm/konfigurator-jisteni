; Instalátor Konfigurátoru jištění a kabeláže pro Windows (NSIS 3, Modern UI 2, čeština)
; Sestavuje build/make-setup.js z obsahu dist/win-unpacked. Odinstalátor vytváří až instalace (WriteUninstaller),
; proto sestavení nepotřebuje Wine. Instaluje se pro aktuálního uživatele – nepotřebuje práva správce.
; Definice z příkazové řádky: VERSION, VERSION4, SRC (složka win-unpacked), OUT (výstupní .exe), ICON

Unicode true
ManifestDPIAware true
SetCompressor /SOLID lzma
SetCompressorDictSize 64

!define APPNAME "Konfigurátor jištění a kabeláže"
!define EXENAME "Konfigurátor jištění a kabeláže.exe"
!define APPID "cz.konfigurator.jisteni"
!define UNINSTKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\${APPID}"

Name "${APPNAME} ${VERSION}"
OutFile "${OUT}"
InstallDir "$LOCALAPPDATA\Programs\Konfigurator jisteni"
InstallDirRegKey HKCU "Software\${APPID}" "InstallLocation"
RequestExecutionLevel user
BrandingText "${APPNAME} ${VERSION}"

VIProductVersion "${VERSION4}"
VIAddVersionKey /LANG=1029 "ProductName" "${APPNAME}"
VIAddVersionKey /LANG=1029 "FileDescription" "Instalátor – ${APPNAME}"
VIAddVersionKey /LANG=1029 "FileVersion" "${VERSION}"
VIAddVersionKey /LANG=1029 "ProductVersion" "${VERSION}"
VIAddVersionKey /LANG=1029 "CompanyName" "Konfigurátor"
VIAddVersionKey /LANG=1029 "LegalCopyright" "Konfigurátor"

!include "MUI2.nsh"
!include "FileFunc.nsh"

!define MUI_ICON "${ICON}"
!define MUI_UNICON "${ICON}"
!define MUI_ABORTWARNING
!define MUI_WELCOMEPAGE_TITLE "Instalace – ${APPNAME} ${VERSION}"
!define MUI_WELCOMEPAGE_TEXT "Průvodce nainstaluje aplikaci pro návrh jištění, proudových chráničů a kabelů podle ČSN / IEC.$\r$\n$\r$\nInstalace probíhá jen pro aktuálního uživatele a nevyžaduje práva správce. Rozpracované zakázky a nastavení z dřívější verze zůstanou zachovány.$\r$\n$\r$\nPokračujte klepnutím na Další."
!define MUI_FINISHPAGE_RUN "$INSTDIR\${EXENAME}"
!define MUI_FINISHPAGE_RUN_TEXT "Spustit ${APPNAME}"
!define MUI_COMPONENTSPAGE_NODESC

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "Czech"

; běžící aplikaci nelze přepsat – požádá uživatele o její zavření
!macro CHECK_RUNNING
  retry:
  ClearErrors
  IfFileExists "$INSTDIR\${EXENAME}" 0 done
  FileOpen $0 "$INSTDIR\${EXENAME}" a
  IfErrors 0 closed
  MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "Aplikace ${APPNAME} je spuštěná. Zavřete ji a klepněte na Opakovat." IDRETRY retry
  Abort
  closed:
  FileClose $0
  done:
!macroend

Section "Aplikace (povinné)" SecApp
  SectionIn RO
  !insertmacro CHECK_RUNNING
  SetOutPath "$INSTDIR"
  ; starší verze: odstranit zbylé soubory aplikace (ne uživatelská data – ta jsou v %APPDATA%)
  RMDir /r "$INSTDIR\resources"
  RMDir /r "$INSTDIR\locales"
  File /r "${SRC}\*.*"
  WriteUninstaller "$INSTDIR\Odinstalovat.exe"
  CreateShortCut "$SMPROGRAMS\${APPNAME}.lnk" "$INSTDIR\${EXENAME}" "" "$INSTDIR\${EXENAME}" 0
  WriteRegStr HKCU "Software\${APPID}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINSTKEY}" "DisplayName" "${APPNAME} ${VERSION}"
  WriteRegStr HKCU "${UNINSTKEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${UNINSTKEY}" "Publisher" "Konfigurátor"
  WriteRegStr HKCU "${UNINSTKEY}" "DisplayIcon" "$INSTDIR\${EXENAME},0"
  WriteRegStr HKCU "${UNINSTKEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINSTKEY}" "UninstallString" '"$INSTDIR\Odinstalovat.exe"'
  WriteRegStr HKCU "${UNINSTKEY}" "QuietUninstallString" '"$INSTDIR\Odinstalovat.exe" /S'
  WriteRegDWORD HKCU "${UNINSTKEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINSTKEY}" "NoRepair" 1
  ${GetSize} "$INSTDIR" "/S=0K" $0 $1 $2
  IntFmt $0 "0x%08X" $0
  WriteRegDWORD HKCU "${UNINSTKEY}" "EstimatedSize" "$0"
SectionEnd

Section "Zástupce na ploše" SecDesk
  CreateShortCut "$DESKTOP\${APPNAME}.lnk" "$INSTDIR\${EXENAME}" "" "$INSTDIR\${EXENAME}" 0
SectionEnd

Section "Uninstall"
  !insertmacro CHECK_RUNNING
  Delete "$DESKTOP\${APPNAME}.lnk"
  Delete "$SMPROGRAMS\${APPNAME}.lnk"
  DeleteRegKey HKCU "${UNINSTKEY}"
  DeleteRegKey HKCU "Software\${APPID}"
  ; mazat celou složku jen tehdy, je-li to opravdu složka aplikace
  IfFileExists "$INSTDIR\${EXENAME}" 0 +3
  RMDir /r "$INSTDIR"
  Goto +2
  Delete "$INSTDIR\Odinstalovat.exe"
SectionEnd
