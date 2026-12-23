; One-file Windows installer for 松手记 (HoldToRemind). Built by build.sh, needs NSIS 3.
; Every text is shown in Chinese and English together, so there is no language to choose.
Unicode true
!ifdef FAST ; for trying out changes
    SetCompressor zlib
!else
    SetCompressor /SOLID lzma
!endif
!include MUI2.nsh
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
SetFont "Microsoft YaHei UI" 9
ManifestDPIAware true
ShowInstDetails nevershow
ShowUninstDetails nevershow
InstallButtonText "安装 Install"
UninstallButtonText "卸载 Uninstall"
MiscButtonText "上一步 Back" "下一步 Next" "取消 Cancel" "关闭 Close"

VIProductVersion "${VERSION}.0.0"
VIAddVersionKey /LANG=0 "ProductName" "松手记 HoldToRemind"
VIAddVersionKey /LANG=0 "FileDescription" "松手记 HoldToRemind 安装程序 Setup"
VIAddVersionKey /LANG=0 "FileVersion" "${VERSION}"
VIAddVersionKey /LANG=0 "ProductVersion" "${VERSION}"
VIAddVersionKey /LANG=0 "LegalCopyright" "MIT License"

!define MUI_ICON "${SOURCE}/app.ico"
!define MUI_UNICON "${SOURCE}/app.ico"
!define MUI_WELCOMEFINISHPAGE_BITMAP "${SOURCE}/installer/side.bmp"

!define MUI_WELCOMEPAGE_TITLE "松手记 HoldToRemind"
!define MUI_WELCOMEPAGE_TEXT "按住左侧 Alt 说出时间和事情，松开自动保存，提前 10 分钟弹窗提醒。$\r$\nHold left Alt, say what and when in Chinese, release. A popup reminds you 10 minutes before.$\r$\n$\r$\n• 不需要联网，不需要管理员权限$\r$\n   No internet or administrator rights needed$\r$\n• 开机自动启动，需要约 270 MB 硬盘空间$\r$\n   Starts with Windows, uses about 270 MB$\r$\n• 旧版本会被更新，已保存的提醒会保留$\r$\n   Updates an older version and keeps your reminders$\r$\n$\r$\n点“安装”开始。Click Install to start."
!insertmacro MUI_PAGE_WELCOME

!define MUI_PAGE_HEADER_TEXT "正在安装 Installing"
!define MUI_PAGE_HEADER_SUBTEXT "语音模型较大，请稍等。The speech model is large, please wait."
!define MUI_INSTFILESPAGE_FINISHHEADER_TEXT "安装完成 Installed"
!define MUI_INSTFILESPAGE_FINISHHEADER_SUBTEXT " "
!define MUI_INSTFILESPAGE_ABORTHEADER_TEXT "安装没有完成 Not installed"
!define MUI_INSTFILESPAGE_ABORTHEADER_SUBTEXT "请重新运行安装程序。Please run the installer again."
!insertmacro MUI_PAGE_INSTFILES

!define MUI_FINISHPAGE_TITLE "安装完成 Installed"
!define MUI_FINISHPAGE_TEXT "松手记已经在运行，图标在屏幕右下角。$\r$\nIt is running now, see the icon at the bottom right of the screen.$\r$\n$\r$\n现在就试试：按住键盘左侧的 Alt，看到“正在听”后说$\r$\n“明天下午三点开会”，然后松开。$\r$\n$\r$\nTry it: hold left Alt, wait for “正在听”, say the time and the task in Chinese, then release.$\r$\n$\r$\n卸载：Windows 设置 > 应用$\r$\nTo uninstall: Windows Settings > Apps"
!define MUI_FINISHPAGE_BUTTON "完成 Finish"
!insertmacro MUI_PAGE_FINISH

!define MUI_PAGE_HEADER_TEXT "卸载 Uninstall"
!define MUI_PAGE_HEADER_SUBTEXT "从这台电脑上删除松手记。Remove HoldToRemind from this computer."
!define MUI_UNCONFIRMPAGE_TEXT_TOP "点“卸载”开始。Click Uninstall to start."
!define MUI_UNCONFIRMPAGE_TEXT_LOCATION "位置 Folder:"
!insertmacro MUI_UNPAGE_CONFIRM
!define MUI_PAGE_HEADER_TEXT "正在卸载 Uninstalling"
!define MUI_PAGE_HEADER_SUBTEXT " "
!define MUI_INSTFILESPAGE_FINISHHEADER_TEXT "已卸载 Uninstalled"
!define MUI_INSTFILESPAGE_FINISHHEADER_SUBTEXT " "
!insertmacro MUI_UNPAGE_INSTFILES

!insertmacro MUI_LANGUAGE "SimpChinese"

!macro Status text
    SetDetailsPrint textonly
    DetailPrint "${text}"
    SetDetailsPrint none
!macroend

Function .onInit
    ${IfNot} ${RunningX64}
    ${OrIfNot} ${AtLeastWin10}
        MessageBox MB_ICONSTOP "需要 64 位的 Windows 10 或 11。$\r$\n64-bit Windows 10 or 11 is required." /SD IDOK
        Abort
    ${EndIf}
    System::Call 'kernel32::CreateMutex(p 0, i 0, t "Local\hold-to-remind-setup") p .r0 ?e'
    Pop $0
    ${If} $0 = 183 ; ERROR_ALREADY_EXISTS
        MessageBox MB_ICONINFORMATION "安装程序已经打开了。$\r$\nSetup is already open." /SD IDOK
        Abort
    ${EndIf}
    System::Call 'kernel32::GetDiskFreeSpaceEx(t "$LOCALAPPDATA", *l .r0, p 0, p 0) i .r1'
    System::Int64Op $0 / 1048576
    Pop $0
    ${If} $1 <> 0
    ${AndIf} $0 < 300
        MessageBox MB_ICONSTOP "硬盘空间不足，还需要约 300 MB。$\r$\nNot enough disk space, about 300 MB is needed." /SD IDOK
        Abort
    ${EndIf}
FunctionEnd

; Ends the program and waits until its file is free
!macro StopProgram folder exe
    ${If} ${FileExists} "${folder}\${exe}"
        nsExec::Exec 'taskkill /F /IM "${exe}"'
        Pop $0
        ${For} $1 1 25
            ClearErrors
            Delete "${folder}\${exe}"
            ${IfNot} ${Errors}
                ${ExitFor}
            ${EndIf}
            Sleep 200
        ${Next}
    ${EndIf}
!macroend

; Up to 0.4 this program was called voice-reminder. Take over its reminders and the chosen key.
!macro TakeOver name
    ${If} ${FileExists} "$LOCALAPPDATA\voice-reminder\${name}"
    ${AndIfNot} ${FileExists} "$INSTDIR\${name}"
        Rename "$LOCALAPPDATA\voice-reminder\${name}" "$INSTDIR\${name}"
    ${EndIf}
!macroend

Section
    !insertmacro Status "正在准备 Preparing..."
    SetOutPath "$INSTDIR"
    !insertmacro StopProgram "$INSTDIR" "${EXE}"
    ${If} ${FileExists} "$INSTDIR\${EXE}"
        MessageBox MB_ICONSTOP "松手记还在运行，无法更新。请右键屏幕右下角的麦克风图标，点“退出”，再重新安装。$\r$\nHoldToRemind is still running. Exit it from its icon at the bottom right, then run setup again." /SD IDOK
        Abort
    ${EndIf}

    !insertmacro StopProgram "$LOCALAPPDATA\voice-reminder" "voice-reminder.exe"
    Delete "$SMPROGRAMS\语音提醒.lnk"
    Delete "$SMSTARTUP\语音提醒.lnk"
    !insertmacro TakeOver "reminders.txt"
    !insertmacro TakeOver "hold-key.txt"
    !define OLD "$LOCALAPPDATA\voice-reminder"
    Delete "${OLD}\new.exe"
    Delete "${OLD}\model.int8.onnx"
    Delete "${OLD}\tokens.txt"
    Delete "${OLD}\sherpa-onnx-c-api.dll"
    Delete "${OLD}\onnxruntime.dll"
    Delete "${OLD}\reminders.txt.tmp"
    Delete "${OLD}\key.txt"
    Delete "${OLD}\hotkey.txt"
    Delete "${OLD}\error.log"
    ; Only when nothing is left in it
    RMDir "${OLD}"

    !insertmacro Status "正在安装语音模型 Installing the speech model..."
    File "${BUILD}/model.int8.onnx"
    File "${SOURCE}/engine/tokens.txt"
    File "${SOURCE}/engine/sherpa-onnx-c-api.dll"
    File "${SOURCE}/engine/onnxruntime.dll"
    File /r "${SOURCE}/engine/licenses"
    File "${SOURCE}/LICENSE"
    File "${BUILD}/${EXE}"
    WriteUninstaller "$INSTDIR\uninstall.exe"

    !insertmacro Status "正在创建快捷方式 Creating shortcuts..."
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
    !insertmacro Status "完成 Done"
SectionEnd

Section Uninstall
    !insertmacro Status "正在卸载 Uninstalling..."
    !insertmacro StopProgram "$INSTDIR" "${EXE}"
    Delete "$SMPROGRAMS\松手记.lnk"
    Delete "$SMSTARTUP\松手记.lnk"
    Delete "$INSTDIR\new.exe"
    Delete "$INSTDIR\model.int8.onnx"
    Delete "$INSTDIR\tokens.txt"
    Delete "$INSTDIR\sherpa-onnx-c-api.dll"
    Delete "$INSTDIR\onnxruntime.dll"
    Delete "$INSTDIR\LICENSE"
    Delete "$INSTDIR\error.log"
    Delete "$INSTDIR\reminders.txt.tmp"
    RMDir /r "$INSTDIR\licenses"
    ${If} ${FileExists} "$INSTDIR\reminders.txt"
        MessageBox MB_YESNO|MB_ICONQUESTION|MB_DEFBUTTON2 "同时删除已保存的提醒吗？以后还会重新安装的话，请选“否”。$\r$\nAlso delete your saved reminders? Choose No if you may install it again." /SD IDNO IDNO keep
        Delete "$INSTDIR\reminders.txt"
        Delete "$INSTDIR\hold-key.txt"
        keep:
    ${Else}
        Delete "$INSTDIR\hold-key.txt"
    ${EndIf}
    Delete "$INSTDIR\uninstall.exe"
    RMDir "$INSTDIR"
    DeleteRegKey HKCU "${UNINSTALL_KEY}"
    !insertmacro Status "完成 Done"
SectionEnd
