Unicode true
!include "MUI2.nsh"
Name "BLINDSPOT 0.3.0 Public Beta 6"
OutFile "..\build\BlindSpot-0.3.0-Setup.exe"
RequestExecutionLevel user
!ifdef BLINDSPOT_SIGN
  ; makensis runs relative to this script. Fail compilation on any signing error.
  !uninstfinalize 'pwsh.exe -NoProfile -NonInteractive -File "authenticode.ps1" -Thumbprint "${BLINDSPOT_SIGN}" -FilePath "%1"' = 0
!endif
InstallDir "$LOCALAPPDATA\Programs\OlympusBlindSpot"
SetCompressor /SOLID lzma
ShowInstDetails show
VIProductVersion "0.3.0.6"
VIAddVersionKey "ProductName" "BLINDSPOT"
VIAddVersionKey "FileDescription" "BLINDSPOT 0.3.0 Public Beta 6 x64 Setup"
VIAddVersionKey "FileVersion" "0.3.0.6"
VIAddVersionKey "LegalCopyright" "OLYMPUS.AM"
!define MUI_ICON "..\build\olympus.ico"
!define MUI_UNICON "..\build\olympus.ico"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_RUN "$INSTDIR\BlindSpot.exe"
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"
!insertmacro MUI_LANGUAGE "Russian"
!insertmacro MUI_LANGUAGE "Armenian"
!include "x64.nsh"

; A per-user console and agent can both be in the tray. Each holds its
; profile lease with FileShare.None for the lifetime of the process.
Var receiverGuard
Var senderGuard
LangString CloseFirst ${LANG_ENGLISH} "Close BLINDSPOT and BLINDSPOT Agent, including tray windows. Check access to your local profile, then try again. No program files have changed."
LangString CloseFirst ${LANG_RUSSIAN} "Закройте BLINDSPOT и BLINDSPOT Agent, в том числе в трее. Проверьте доступ к локальному профилю и повторите попытку. Файлы программы не изменены."
LangString CloseFirst ${LANG_ARMENIAN} "Փակեք BLINDSPOT-ը և BLINDSPOT Agent-ը, այդ թվում՝ ծանուցումների գոտում։ Ստուգեք տեղային պրոֆիլի հասանելիությունը և կրկին փորձեք։ Ծրագրի ֆայլերը չեն փոխվել։"

!macro CheckProfile
  StrCpy $receiverGuard ""
  StrCpy $senderGuard ""
  ; Open existing leases read-only. A stale empty file from a clean exit
  ; should never prevent a repair. Do not open any private audit data.
  ${If} ${FileExists} "$LOCALAPPDATA\OlympusBlindSpot\Private\receiver.lock"
    ClearErrors
    FileOpen $receiverGuard "$LOCALAPPDATA\OlympusBlindSpot\Private\receiver.lock" r
    IfErrors profileInUse
  ${EndIf}
  ${If} ${FileExists} "$LOCALAPPDATA\OlympusBlindSpot\Private\sender.lock"
    ClearErrors
    FileOpen $senderGuard "$LOCALAPPDATA\OlympusBlindSpot\Private\sender.lock" r
    IfErrors profileInUse
  ${EndIf}
  Goto profileReady
  profileInUse:
    MessageBox MB_OK|MB_ICONEXCLAMATION "$(CloseFirst)" /SD IDOK
    SetErrorLevel 3
    Quit
  profileReady:
!macroend

!macro ReleaseProfile
  ${If} $receiverGuard != ""
    FileClose $receiverGuard
  ${EndIf}
  ${If} $senderGuard != ""
    FileClose $senderGuard
  ${EndIf}
!macroend


Function .onInit
  ${IfNot} ${RunningX64}
    MessageBox MB_ICONSTOP "Windows x64 required."
    Abort
  ${EndIf}
FunctionEnd

!define KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\OlympusBlindSpot"
Section
  SetShellVarContext current
  !insertmacro CheckProfile
  SetOutPath "$INSTDIR"
  ReadRegStr $0 HKCU "${KEY}" "DisplayVersion"
  ${If} $0 == "0.1.0"
    Delete "$INSTDIR\Olympus.exe"
    Delete "$SMPROGRAMS\OLYMPUS BLINDSPOT.lnk"
    Delete "$DESKTOP\OLYMPUS BLINDSPOT.lnk"
  ${EndIf}
  File "..\build\app\BlindSpot.exe"
  File "..\build\app\BlindSpotAgent.exe"
  File "..\build\app\Snapshot.exe"
  File "..\build\app\Microsoft.Web.WebView2.Core.dll"
  File "..\build\app\Microsoft.Web.WebView2.WinForms.dll"
  File "..\build\app\WebView2Loader.dll"
  File "..\build\app\WebView2-LICENSE.txt"
  File "..\build\app\WebView2-NOTICE.txt"
  File "..\build\app\Viewer.html"
  File "..\build\app\START.txt"
  File "..\build\app\LICENSE"
  File "..\build\app\NOTICE"
  CreateShortcut "$SMPROGRAMS\BLINDSPOT Agent.lnk" "$INSTDIR\BlindSpotAgent.exe"
  CreateShortcut "$SMPROGRAMS\BLINDSPOT.lnk" "$INSTDIR\BlindSpot.exe"
  CreateShortcut "$DESKTOP\BLINDSPOT.lnk" "$INSTDIR\BlindSpot.exe"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  WriteRegStr HKCU "${KEY}" "DisplayName" "BLINDSPOT"
  WriteRegStr HKCU "${KEY}" "Publisher" "OLYMPUS"
  WriteRegStr HKCU "${KEY}" "DisplayVersion" "0.3.0"
  WriteRegStr HKCU "${KEY}" "DisplayIcon" "$INSTDIR\BlindSpot.exe"
  WriteRegStr HKCU "${KEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegDWORD HKCU "${KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${KEY}" "NoRepair" 1
  !insertmacro ReleaseProfile
SectionEnd
Section "Uninstall"
  SetShellVarContext current
  !insertmacro CheckProfile
  Delete "$SMPROGRAMS\BLINDSPOT.lnk"
  Delete "$DESKTOP\BLINDSPOT.lnk"
  ; Keep other installations, other startup entries and all audit data.
  SetRegView 64
  ReadRegStr $1 HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "OLYMPUS.AM BLINDSPOT Agent"
  ${If} $1 == '"$INSTDIR\BlindSpotAgent.exe" --sign-in'
    DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "OLYMPUS.AM BLINDSPOT Agent"
    Delete "$LOCALAPPDATA\OlympusBlindSpot\Private\agent-sign-in"
  ${EndIf}
  SetRegView 32
  Delete "$INSTDIR\BlindSpot.exe"
  Delete "$INSTDIR\BlindSpotAgent.exe"
  Delete "$SMPROGRAMS\BLINDSPOT Agent.lnk"
  Delete "$INSTDIR\Snapshot.exe"
  Delete "$INSTDIR\Microsoft.Web.WebView2.Core.dll"
  Delete "$INSTDIR\Microsoft.Web.WebView2.WinForms.dll"
  Delete "$INSTDIR\WebView2Loader.dll"
  Delete "$INSTDIR\WebView2-LICENSE.txt"
  Delete "$INSTDIR\WebView2-NOTICE.txt"
  Delete "$INSTDIR\Viewer.html"
  Delete "$INSTDIR\START.txt"
  Delete "$INSTDIR\LICENSE"
  Delete "$INSTDIR\NOTICE"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  DeleteRegKey HKCU "${KEY}"
  !insertmacro ReleaseProfile
SectionEnd
