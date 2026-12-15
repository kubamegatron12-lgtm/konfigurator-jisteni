; Instalátor Konfigurátoru jištění a kabeláže 2.x (Rust/Dioxus) pro Windows – NSIS 3, Modern UI 2, čeština.
; Sestavuje packaging/windows/build.sh ze složky se spustitelným souborem a WebView2Loader.dll.
; Odinstalátor vytváří až instalace (WriteUninstaller), sestavení proto nepotřebuje Wine.
; Instaluje se pro aktuálního uživatele – nepotřebuje práva správce. Uživatelská data (%APPDATA%) jsou shodná s verzí 1.6.
; Definice z příkazové řádky: VERSION, VERSION4, SRC (složka s obsahem), OUT (výstupní .exe), ICON

Unicode true
ManifestDPIAware true
SetCompressor /SOLID lzma
SetCompressorDictSize 32

!define APPNAME "Konfigurátor jištění a kabeláže"
!define EXENAME "Konfigurátor jištění a kabeláže.exe"
!define APPID "cz.konfigurator.jisteni"
!define UNINSTKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\${APPID}"
!define WV2KEY "Software\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}"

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

!define MUI_ICON "${ICON}"
!define MUI_UNICON "${ICON}"
!define MUI_ABORTWARNING
!define MUI_WELCOMEPAGE_TITLE "Instalace – ${APPNAME} ${VERSION}"
!define MUI_WELCOMEPAGE_TEXT "Průvodce nainstaluje aplikaci pro návrh jištění, proudových chráničů a kabelů podle ČSN / IEC.$\r$\n$\r$\nInstalace probíhá jen pro aktuálního uživatele a nevyžaduje práva správce. Rozpracované zakázky a nastavení z verze 1.x zůstanou zachovány.$\r$\n$\r$\nPokračujte klepnutím na Další."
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

Function .onInit
  ${IfNot} ${RunningX64}
    MessageBox MB_OK|MB_ICONSTOP "${APPNAME} ${VERSION} vyžaduje 64bitový Windows 10 nebo 11."
    Abort
  ${EndIf}
FunctionEnd

; Microsoft Edge WebView2 Runtime (Evergreen): kontrola podle dokumentace Microsoftu
; „Detect if a WebView2 Runtime is already installed“ – hodnota pv v HKLM (32bitový pohled) nebo HKCU, > 0.0.0.0.
Function CheckWebView2
  SetRegView 32
  ReadRegStr $0 HKLM "${WV2KEY}" "pv"
  StrCmp $0 "" 0 +2
  ReadRegStr $0 HKCU "${WV2KEY}" "pv"
  StrCmp $0 "" missing
  StrCmp $0 "0.0.0.0" missing
  Return
  missing:
  MessageBox MB_YESNO|MB_ICONEXCLAMATION "Aplikace ke svému běhu potřebuje Microsoft Edge WebView2 Runtime, který na tomto počítači nebyl nalezen (ve Windows 11 bývá součástí systému).$\r$\n$\r$\nOtevřít stránku Microsoftu ke stažení (Evergreen Bootstrapper)?" IDNO +2
  ExecShell "open" "https://developer.microsoft.com/microsoft-edge/webview2/"
FunctionEnd

Section "Aplikace (povinné)" SecApp
  SectionIn RO
  !insertmacro CHECK_RUNNING
  SetOutPath "$INSTDIR"
  ; přechod z verze 1.x (Electron): odstranit soubory běhového prostředí Electronu, uživatelská data zůstávají v %APPDATA%
  IfFileExists "$INSTDIR\resources\app.asar" 0 noelectron
  RMDir /r "$INSTDIR\resources"
  RMDir /r "$INSTDIR\locales"
  Delete "$INSTDIR\*.pak"
  Delete "$INSTDIR\*.bin"
  Delete "$INSTDIR\icudtl.dat"
  Delete "$INSTDIR\ffmpeg.dll"
  Delete "$INSTDIR\d3dcompiler_47.dll"
  Delete "$INSTDIR\libEGL.dll"
  Delete "$INSTDIR\libGLESv2.dll"
  Delete "$INSTDIR\vk_swiftshader.dll"
  Delete "$INSTDIR\vk_swiftshader_icd.json"
  Delete "$INSTDIR\vulkan-1.dll"
  Delete "$INSTDIR\LICENSE.electron.txt"
  Delete "$INSTDIR\LICENSES.chromium.html"
  noelectron:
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
  Call CheckWebView2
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
  ; mezipaměť WebView2 (ne uživatelská data – ta jsou v %APPDATA%\${APPNAME})
  RMDir /r "$LOCALAPPDATA\KonfiguratorJisteni"
  ; mazat celou složku jen tehdy, je-li to opravdu složka aplikace
  IfFileExists "$INSTDIR\${EXENAME}" 0 +3
  RMDir /r "$INSTDIR"
  Goto +2
  Delete "$INSTDIR\Odinstalovat.exe"
SectionEnd
