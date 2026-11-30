Unicode true
ManifestDPIAware true
RequestExecutionLevel user
SetCompressor /SOLID lzma

!include "MUI2.nsh"
!include "FileFunc.nsh"
!include "LogicLib.nsh"

!define APPNAME "Digisensus Recorder"
!define EXENAME "DigisensusRecorder.exe"
!define HELPERNAME "recorder.exe"
!define HELPERQUIT "DigisensusRecorder.HelperQuit"
!define UNINSTALLKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\DigisensusRecorder"

Name "${APPNAME}"
OutFile "${OUTPUT}"
InstallDir "$LOCALAPPDATA\Programs\${APPNAME}"
InstallDirRegKey HKCU "Software\Digisensus\Recorder" "InstallDir"
VIProductVersion "${VERSION}.0"
VIAddVersionKey "ProductName" "${APPNAME}"
VIAddVersionKey "CompanyName" "Digisensus"
VIAddVersionKey "FileDescription" "${APPNAME} Setup"
VIAddVersionKey "FileVersion" "${VERSION}"
VIAddVersionKey "ProductVersion" "${VERSION}"
VIAddVersionKey "LegalCopyright" "Digisensus"

!define MUI_ICON "${ICON}"
!define MUI_UNICON "${ICON}"
!define MUI_FINISHPAGE_RUN "$INSTDIR\${EXENAME}"

!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!ifndef UNINSTALLER_INCLUDED
  !insertmacro MUI_UNPAGE_CONFIRM
  !insertmacro MUI_UNPAGE_INSTFILES
!endif
!insertmacro MUI_LANGUAGE "English"

!macro StopRunningCopies
  StrCpy $1 0
  ${DoWhile} ${FileExists} "$INSTDIR\${EXENAME}"
    ClearErrors
    FileOpen $0 "$INSTDIR\${EXENAME}" a
    ${IfNot} ${Errors}
      FileClose $0
      ${ExitDo}
    ${EndIf}
    IntOp $1 $1 + 1
    ${If} $1 > 12
      nsExec::Exec 'taskkill /IM ${EXENAME} /F'
      Pop $0
      Sleep 800
      ${ExitDo}
    ${EndIf}
    Sleep 250
  ${Loop}
  System::Call 'kernel32::OpenEventW(i 0x0002, i 0, w "${HELPERQUIT}") p .r0'
  ${If} $0 <> 0
    System::Call 'kernel32::SetEvent(p r0)'
    System::Call 'kernel32::CloseHandle(p r0)'
    StrCpy $1 0
    ${DoWhile} ${FileExists} "$INSTDIR\${HELPERNAME}"
      ClearErrors
      FileOpen $0 "$INSTDIR\${HELPERNAME}" a
      ${IfNot} ${Errors}
        FileClose $0
        ${ExitDo}
      ${EndIf}
      IntOp $1 $1 + 1
      ${If} $1 > 12
        ${ExitDo}
      ${EndIf}
      Sleep 250
    ${Loop}
  ${EndIf}
!macroend

Function .onVerifyInstDir
  ${If} ${FileExists} "$INSTDIR\${EXENAME}"
    Return
  ${EndIf}
  ${DirState} "$INSTDIR" $0
  ${If} $0 == 1
    Abort
  ${EndIf}
FunctionEnd

!ifdef UNINSTALLER_TO
Function .onInit
  WriteUninstaller "${UNINSTALLER_TO}"
  SetErrorLevel 0
  Quit
FunctionEnd

Section "Install"
SectionEnd
!else
Section "Install"
  !insertmacro StopRunningCopies
  SetOutPath "$INSTDIR"
  File /r "${STAGE}\*.*"
!ifndef UNINSTALLER_INCLUDED
  WriteUninstaller "$INSTDIR\Uninstall.exe"
!endif
  CreateShortcut "$SMPROGRAMS\${APPNAME}.lnk" "$INSTDIR\${EXENAME}"
  WriteRegStr HKCU "Software\Digisensus\Recorder" "InstallDir" "$INSTDIR"
  WriteRegStr HKCU "${UNINSTALLKEY}" "DisplayName" "${APPNAME}"
  WriteRegStr HKCU "${UNINSTALLKEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${UNINSTALLKEY}" "Publisher" "Digisensus"
  WriteRegStr HKCU "${UNINSTALLKEY}" "DisplayIcon" "$INSTDIR\${EXENAME}"
  WriteRegStr HKCU "${UNINSTALLKEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINSTALLKEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKCU "${UNINSTALLKEY}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
  WriteRegDWORD HKCU "${UNINSTALLKEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINSTALLKEY}" "NoRepair" 1
  ${GetSize} "$INSTDIR" "/S=0K" $0 $1 $2
  IntFmt $0 "0x%08X" $0
  WriteRegDWORD HKCU "${UNINSTALLKEY}" "EstimatedSize" "$0"
SectionEnd

Function .onInstSuccess
  ${If} ${Silent}
    Exec '"$INSTDIR\${EXENAME}" --after-update'
  ${EndIf}
FunctionEnd
!endif

!ifndef UNINSTALLER_INCLUDED
Section "Uninstall"
  !insertmacro StopRunningCopies
  Delete "$SMPROGRAMS\${APPNAME}.lnk"
  DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "${APPNAME}"
  DeleteRegKey HKCU "${UNINSTALLKEY}"
  DeleteRegKey HKCU "Software\Digisensus\Recorder"
  ${If} ${FileExists} "$INSTDIR\${EXENAME}"
    RMDir /r "$INSTDIR"
  ${EndIf}
SectionEnd
!endif
