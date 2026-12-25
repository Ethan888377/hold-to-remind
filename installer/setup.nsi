; One-file Windows installer for 松手记 (HoldToRemind). Built by build.sh, needs NSIS 3.
; Every text is shown in Chinese and English together, so there is no language to choose.
; This program has no window. The pages are drawn by the program itself (Setup.cs), from a copy in a temporary folder.
Unicode true
!ifdef FAST ; for trying out changes
    SetCompressor zlib
!else
    ; Not SOLID: that would unpack everything to a temporary file first, and the progress could not be seen
    SetCompressor lzma
!endif
!include LogicLib.nsh
!include x64.nsh
!include WinVer.nsh
!include FileFunc.nsh

!define EXE "hold-to-remind.exe"
!define UNINSTALL_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\hold-to-remind"

Name "松手记 HoldToRemind"
Caption "松手记 HoldToRemind ${VERSION} 安装 / Setup"
UninstallCaption "松手记 HoldToRemind 卸载 / Uninstall"
BrandingText "松手记 HoldToRemind ${VERSION}"
OutFile "${OUT}"
InstallDir "$LOCALAPPDATA\hold-to-remind"
; Current user only, so no administrator password
RequestExecutionLevel user
ManifestDPIAware true
Icon "${SOURCE}/app.ico"
UninstallIcon "${SOURCE}/app.ico"
LoadLanguageFile "${NSISDIR}/Contrib/Language files/SimpChinese.nlf"

VIProductVersion "${VERSION}.0.0"
VIAddVersionKey /LANG=0 "ProductName" "松手记 HoldToRemind"
VIAddVersionKey /LANG=0 "FileDescription" "松手记 HoldToRemind 安装程序 Setup"
VIAddVersionKey /LANG=0 "FileVersion" "${VERSION}"
VIAddVersionKey /LANG=0 "ProductVersion" "${VERSION}"
VIAddVersionKey /LANG=0 "LegalCopyright" "Copyright (C) 2026 Ethan, GNU GPL 3.0"

Var Glass   ; 1 while the window of Setup.cs is used, 2 when plain message boxes have to do, 0 for a silent run

!macro Tell name
    ${If} $Glass = 1
        FileOpen $9 "$PLUGINSDIR\${name}" w
        FileClose $9
    ${EndIf}
!macroend

; Opens the window and waits for the click on its main button. The file "alive" is there as long as the window is.
!macro Ask kind size question
    System::Call 'kernel32::GetCurrentProcessId() i .r0'
    StrCpy $Glass 2
    ClearErrors
    Exec '"$PLUGINSDIR\setup-window.exe" /${kind} "$PLUGINSDIR" $0 ${size}'
    ${IfNot} ${Errors}
        ${For} $1 1 200
            ${If} ${FileExists} "$PLUGINSDIR\alive"
                StrCpy $Glass 1
                ${ExitFor}
            ${EndIf}
            Sleep 100
        ${Next}
    ${EndIf}
    ${If} $Glass = 1
        ${DoUntil} ${FileExists} "$PLUGINSDIR\go"
            ${IfNot} ${FileExists} "$PLUGINSDIR\alive"
                Sleep 300
                Quit
            ${EndIf}
            Sleep 100
        ${Loop}
    ${Else}
        MessageBox MB_OKCANCEL|MB_ICONQUESTION "${question}" IDOK +2
        Quit
    ${EndIf}
!macroend

; The temporary folder can only be deleted after the window is closed
!macro WaitForWindow
    ${If} $Glass = 1
        ${DoWhile} ${FileExists} "$PLUGINSDIR\alive"
            Sleep 200
        ${Loop}
        Sleep 500
    ${EndIf}
!macroend

; Stops with a reason: "running" or "failed"
!macro GiveUp reason text
    !insertmacro Tell "${reason}"
    ${If} $Glass = 2
        MessageBox MB_ICONSTOP "${text}"
    ${EndIf}
    !insertmacro WaitForWindow
    SetErrorLevel 2
    Quit
!macroend

!macro Say what text
    InitPluginsDir
    File "/oname=$PLUGINSDIR\setup-window.exe" "${BUILD}/${EXE}"
    ClearErrors
    ExecWait '"$PLUGINSDIR\setup-window.exe" /message ${what}' $0
    ${If} ${Errors}
    ${OrIf} $0 <> 0
        MessageBox MB_ICONINFORMATION "${text}"
    ${EndIf}
!macroend

; Unpacked first, so that the window comes quickly
ReserveFile "${BUILD}/${EXE}"

Function .onInit
    StrCpy $Glass 0
    ${IfNot} ${RunningX64}
    ${OrIfNot} ${AtLeastWin10}
        ; The program itself cannot run here, so not its window either
        MessageBox MB_ICONSTOP "需要 64 位的 Windows 10 或 11。$\r$\n64-bit Windows 10 or 11 is required." /SD IDOK
        Abort
    ${EndIf}
    System::Call 'kernel32::CreateMutex(p 0, i 0, t "Local\hold-to-remind-setup") p .r0 ?e'
    Pop $0
    ${If} $0 = 183 ; ERROR_ALREADY_EXISTS
        ${IfNot} ${Silent}
            !insertmacro Say open "安装程序已经打开了。$\r$\nSetup is already open."
        ${EndIf}
        Abort
    ${EndIf}
    System::Call 'kernel32::GetDiskFreeSpaceEx(t "$LOCALAPPDATA", *l .r0, p 0, p 0) i .r1'
    System::Int64Op $0 / 1048576
    Pop $0
    ${If} $1 <> 0
    ${AndIf} $0 < 320
        ${IfNot} ${Silent}
            !insertmacro Say space "硬盘空间不足，还需要约 320 MB。$\r$\nNot enough disk space, about 320 MB is needed."
        ${EndIf}
        Abort
    ${EndIf}
    ${IfNot} ${Silent}
        SetSilent silent
        InitPluginsDir
        File "/oname=$PLUGINSDIR\setup-window.exe" "${BUILD}/${EXE}"
        !insertmacro Ask setup ${TOTAL} "安装松手记 ${VERSION}？$\r$\nInstall HoldToRemind ${VERSION}?"
    ${EndIf}
FunctionEnd

Function un.onInit
    StrCpy $Glass 0
    ${IfNot} ${Silent}
        SetSilent silent
        InitPluginsDir
        CopyFiles /SILENT "$INSTDIR\${EXE}" "$PLUGINSDIR\setup-window.exe"
        !insertmacro Ask uninstall 0 "卸载松手记？已保存的提醒会保留。$\r$\nUninstall HoldToRemind? Your reminders are kept."
    ${EndIf}
FunctionEnd

; Ends the program and waits until its file is free
!macro StopProgram
    ${If} ${FileExists} "$INSTDIR\${EXE}"
        nsExec::Exec 'taskkill /F /IM "${EXE}"'
        Pop $0
        ${For} $1 1 25
            ClearErrors
            Delete "$INSTDIR\${EXE}"
            ${IfNot} ${Errors}
                ${ExitFor}
            ${EndIf}
            Sleep 200
        ${Next}
    ${EndIf}
!macroend

Section
    SetOutPath "$INSTDIR"
    !insertmacro StopProgram
    ${If} ${FileExists} "$INSTDIR\${EXE}"
        !insertmacro GiveUp running "松手记还在运行，无法更新。请右键屏幕右下角的松手记图标，点“退出”，再重新安装。$\r$\nHoldToRemind is still running. Exit it from its icon at the bottom right, then run setup again."
    ${EndIf}

    ; The old files go first: the window shows how much is there
    Delete "$INSTDIR\model.int8.onnx"
    Delete "$INSTDIR\sherpa-onnx-c-api.dll"
    Delete "$INSTDIR\onnxruntime.dll"
    !insertmacro Tell begin
    ClearErrors
    File "${BUILD}/model.int8.onnx"
    File "${SOURCE}/engine/tokens.txt"
    File "${SOURCE}/engine/sherpa-onnx-c-api.dll"
    File "${SOURCE}/engine/onnxruntime.dll"
    File /r "${SOURCE}/engine/licenses"
    File "/oname=licenses\font-OFL.txt" "${SOURCE}/fonts/OFL.txt"
    File "/oname=licenses\sounds.md" "${SOURCE}/sounds/LICENSES.md"
    File "${SOURCE}/LICENSE"
    File "${SOURCE}/NOTICE.md"
    File "${BUILD}/${EXE}"
    WriteUninstaller "$INSTDIR\uninstall.exe"

    ${If} ${Errors}
        !insertmacro GiveUp failed "安装没有完成，请重新运行安装程序。$\r$\nNot installed. Please run setup again."
    ${EndIf}

    !insertmacro Tell last
    CreateShortcut "$SMPROGRAMS\松手记.lnk" "$INSTDIR\${EXE}"
    CreateShortcut "$SMSTARTUP\松手记.lnk" "$INSTDIR\${EXE}" "--background"

    WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayName" "松手记 HoldToRemind"
    WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayVersion" "${VERSION}"
    WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayIcon" "$INSTDIR\${EXE}"
    WriteRegStr HKCU "${UNINSTALL_KEY}" "URLInfoAbout" "https://github.com/Ethan888377/hold-to-remind"
    WriteRegStr HKCU "${UNINSTALL_KEY}" "UninstallString" '"$INSTDIR\uninstall.exe"'
    WriteRegStr HKCU "${UNINSTALL_KEY}" "QuietUninstallString" '"$INSTDIR\uninstall.exe" /S'
    WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoModify" 1
    WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoRepair" 1
    ${GetSize} "$INSTDIR" "/S=0K" $0 $1 $2
    WriteRegDWORD HKCU "${UNINSTALL_KEY}" "EstimatedSize" $0

    Exec '"$INSTDIR\${EXE}" --background'
    !insertmacro Tell done
    ${If} $Glass = 2
        MessageBox MB_ICONINFORMATION "安装完成，图标在屏幕右下角。$\r$\nInstalled, see the icon at the bottom right of the screen."
    ${EndIf}
    !insertmacro WaitForWindow
SectionEnd

Section Uninstall
    !insertmacro Tell begin
    !insertmacro StopProgram
    ${If} ${FileExists} "$INSTDIR\${EXE}"
        !insertmacro GiveUp running "松手记还在运行，无法卸载。请右键屏幕右下角的松手记图标，点“退出”，再重新卸载。$\r$\nHoldToRemind is still running. Exit it from its icon at the bottom right, then uninstall again."
    ${EndIf}
    Delete "$SMPROGRAMS\松手记.lnk"
    Delete "$SMSTARTUP\松手记.lnk"
    Delete "$INSTDIR\new.exe"
    Delete "$INSTDIR\model.int8.onnx"
    Delete "$INSTDIR\tokens.txt"
    Delete "$INSTDIR\sherpa-onnx-c-api.dll"
    Delete "$INSTDIR\onnxruntime.dll"
    Delete "$INSTDIR\LICENSE"
    Delete "$INSTDIR\NOTICE.md"
    Delete "$INSTDIR\error.log"
    Delete "$INSTDIR\reminders.txt.tmp"
    RMDir /r "$INSTDIR\licenses"
    !insertmacro Tell last
    ; Kept unless the user turned that off in the window. Without reminders the settings are not worth keeping.
    ${If} ${FileExists} "$PLUGINSDIR\forget"
    ${OrIfNot} ${FileExists} "$INSTDIR\reminders.txt"
        Delete "$INSTDIR\reminders.txt"
        Delete "$INSTDIR\hold-key.txt"
        Delete "$INSTDIR\sounds.txt"
    ${EndIf}
    Delete "$INSTDIR\uninstall.exe"
    RMDir "$INSTDIR"
    DeleteRegKey HKCU "${UNINSTALL_KEY}"
    !insertmacro Tell done
    ${If} $Glass = 2
        MessageBox MB_ICONINFORMATION "已卸载。$\r$\nUninstalled."
    ${EndIf}
    !insertmacro WaitForWindow
SectionEnd
