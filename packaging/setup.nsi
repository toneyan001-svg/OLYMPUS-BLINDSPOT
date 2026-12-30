Unicode true
!include "MUI2.nsh"
Name "BLINDSPOT"
OutFile "..\build\BlindSpot-0.2.0-Setup.exe"
RequestExecutionLevel user
InstallDir "$LOCALAPPDATA\Programs\OlympusBlindSpot"
SetCompressor /SOLID lzma
ShowInstDetails show
VIProductVersion "0.2.0.0"
VIAddVersionKey "ProductName" "BLINDSPOT"
VIAddVersionKey "FileDescription" "BLINDSPOT x64 Setup"
VIAddVersionKey "FileVersion" "0.2.0"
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

Function .onInit
  ${IfNot} ${RunningX64}
    MessageBox MB_ICONSTOP "Windows x64 required."
    Abort
  ${EndIf}
FunctionEnd

!define KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\OlympusBlindSpot"
Section
  SetShellVarContext current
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
  CreateShortcut "$SMPROGRAMS\BLINDSPOT Agent.lnk" "$INSTDIR\BlindSpotAgent.exe"
  CreateShortcut "$SMPROGRAMS\BLINDSPOT.lnk" "$INSTDIR\BlindSpot.exe"
  CreateShortcut "$DESKTOP\BLINDSPOT.lnk" "$INSTDIR\BlindSpot.exe"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  WriteRegStr HKCU "${KEY}" "DisplayName" "BLINDSPOT"
  WriteRegStr HKCU "${KEY}" "Publisher" "OLYMPUS.AM"
  WriteRegStr HKCU "${KEY}" "DisplayVersion" "0.2.0"
  WriteRegStr HKCU "${KEY}" "DisplayIcon" "$INSTDIR\BlindSpot.exe"
  WriteRegStr HKCU "${KEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegDWORD HKCU "${KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${KEY}" "NoRepair" 1
SectionEnd
Section "Uninstall"
  SetShellVarContext current
  Delete "$SMPROGRAMS\BLINDSPOT.lnk"
  Delete "$DESKTOP\BLINDSPOT.lnk"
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
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  DeleteRegKey HKCU "${KEY}"
SectionEnd
