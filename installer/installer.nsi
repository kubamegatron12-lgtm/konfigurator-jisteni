; Instalátor Konfigurátoru jištění a kabeláže pro Windows 10/11 x64 (NSIS 3, Modern UI 2, čeština)
; Sestavuje build.sh / build.ps1 ze složky dist/app (dotnet publish, nativní aplikace WPF, self-contained .NET).
; Instaluje se pro aktuálního uživatele – nepotřebuje práva správce. Data uživatele (%APPDATA%) zůstávají zachována.
; Definice z příkazové řádky: VERSION, VERSION4, SRC (složka aplikace), OUT (výstupní .exe), ICON

Unicode true
ManifestDPIAware true
SetCompressor /SOLID lzma
SetCompressorDictSize 64

!define APPNAME "Konfigurátor jištění a kabeláže"
!define EXENAME "Konfigurator.exe"
!define OLDEXE "Konfigurátor jištění a kabeláže.exe"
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
!include "x64.nsh"
!include "WinVer.nsh"

!define MUI_ICON "${ICON}"
!define MUI_UNICON "${ICON}"
!define MUI_ABORTWARNING
!define MUI_WELCOMEPAGE_TITLE "Instalace – ${APPNAME} ${VERSION}"
!define MUI_WELCOMEPAGE_TEXT "Průvodce nainstaluje nativní aplikaci pro Windows pro návrh jištění, proudových chráničů a kabelů podle ČSN / IEC.$\r$\n$\r$\nInstalace probíhá jen pro aktuálního uživatele a nevyžaduje práva správce. Aplikace obsahuje vlastní běhové prostředí .NET, nic dalšího se neinstaluje. Rozpracované zakázky a nastavení z dřívější verze zůstanou zachovány.$\r$\n$\r$\nPokračujte klepnutím na Další."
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

Function .onInit
  ${IfNot} ${RunningX64}
    MessageBox MB_ICONSTOP "Aplikace vyžaduje 64bitová Windows 10 nebo 11."
    Abort
  ${EndIf}
  ${IfNot} ${AtLeastWin10}
    MessageBox MB_ICONSTOP "Aplikace vyžaduje Windows 10 nebo 11."
    Abort
  ${EndIf}
FunctionEnd

; běžící aplikaci nelze přepsat – požádá uživatele o její zavření
!macro CHECK_RUNNING EXE ID
  retry_${ID}:
  ClearErrors
  IfFileExists "$INSTDIR\${EXE}" 0 done_${ID}
  FileOpen $0 "$INSTDIR\${EXE}" a
  IfErrors 0 closed_${ID}
  MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "Aplikace ${APPNAME} je spuštěná. Zavřete ji a klepněte na Opakovat." IDRETRY retry_${ID}
  Abort
  closed_${ID}:
  FileClose $0
  done_${ID}:
!macroend

Section "Aplikace (povinné)" SecApp
  SectionIn RO
  !insertmacro CHECK_RUNNING "${EXENAME}" a
  !insertmacro CHECK_RUNNING "${OLDEXE}" b
  ; předchozí verze: odstranit soubory aplikace (jen pokud jde opravdu o složku aplikace; data uživatele jsou v %APPDATA%)
  IfFileExists "$INSTDIR\${OLDEXE}" 0 +2
  RMDir /r "$INSTDIR"
  IfFileExists "$INSTDIR\${EXENAME}" 0 +2
  RMDir /r "$INSTDIR"
  SetOutPath "$INSTDIR"
  File /r "${SRC}\*.*"
  WriteUninstaller "$INSTDIR\Odinstalovat.exe"
  Delete "$SMPROGRAMS\${APPNAME}.lnk"
  CreateShortCut "$SMPROGRAMS\${APPNAME}.lnk" "$INSTDIR\${EXENAME}" "" "$INSTDIR\${EXENAME}" 0
  ; zástupce z verze 1.x na ploše přesměrovat na novou aplikaci
  IfFileExists "$DESKTOP\${APPNAME}.lnk" 0 +2
  CreateShortCut "$DESKTOP\${APPNAME}.lnk" "$INSTDIR\${EXENAME}" "" "$INSTDIR\${EXENAME}" 0
  WriteRegStr HKCU "Software\${APPID}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINSTKEY}" "DisplayName" "${APPNAME}"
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

Section "Otevírat soubory .kjz a .kjp touto aplikací" SecAssoc
  WriteRegStr HKCU "Software\Classes\.kjz" "" "KonfiguratorJisteni.Zakazka"
  WriteRegStr HKCU "Software\Classes\.kjp" "" "KonfiguratorJisteni.Projekt"
  WriteRegStr HKCU "Software\Classes\KonfiguratorJisteni.Zakazka" "" "Zakázka konfigurátoru jištění"
  WriteRegStr HKCU "Software\Classes\KonfiguratorJisteni.Zakazka\DefaultIcon" "" "$INSTDIR\${EXENAME},0"
  WriteRegStr HKCU "Software\Classes\KonfiguratorJisteni.Zakazka\shell\open\command" "" '"$INSTDIR\${EXENAME}" "%1"'
  WriteRegStr HKCU "Software\Classes\KonfiguratorJisteni.Projekt" "" "Projekt konfigurátoru jištění"
  WriteRegStr HKCU "Software\Classes\KonfiguratorJisteni.Projekt\DefaultIcon" "" "$INSTDIR\${EXENAME},0"
  WriteRegStr HKCU "Software\Classes\KonfiguratorJisteni.Projekt\shell\open\command" "" '"$INSTDIR\${EXENAME}" "%1"'
  System::Call 'shell32::SHChangeNotify(i 0x08000000, i 0, p 0, p 0)'
SectionEnd

Section "Zástupce na ploše" SecDesk
  CreateShortCut "$DESKTOP\${APPNAME}.lnk" "$INSTDIR\${EXENAME}" "" "$INSTDIR\${EXENAME}" 0
SectionEnd

Section "Uninstall"
  !insertmacro CHECK_RUNNING "${EXENAME}" u
  Delete "$DESKTOP\${APPNAME}.lnk"
  Delete "$SMPROGRAMS\${APPNAME}.lnk"
  DeleteRegKey HKCU "${UNINSTKEY}"
  DeleteRegKey HKCU "Software\${APPID}"
  ReadRegStr $0 HKCU "Software\Classes\.kjz" ""
  StrCmp $0 "KonfiguratorJisteni.Zakazka" 0 +2
  DeleteRegKey HKCU "Software\Classes\.kjz"
  ReadRegStr $0 HKCU "Software\Classes\.kjp" ""
  StrCmp $0 "KonfiguratorJisteni.Projekt" 0 +2
  DeleteRegKey HKCU "Software\Classes\.kjp"
  DeleteRegKey HKCU "Software\Classes\KonfiguratorJisteni.Zakazka"
  DeleteRegKey HKCU "Software\Classes\KonfiguratorJisteni.Projekt"
  System::Call 'shell32::SHChangeNotify(i 0x08000000, i 0, p 0, p 0)'
  ; mazat celou složku jen tehdy, je-li to opravdu složka aplikace
  IfFileExists "$INSTDIR\${EXENAME}" 0 +3
  RMDir /r "$INSTDIR"
  Goto +2
  Delete "$INSTDIR\Odinstalovat.exe"
SectionEnd
