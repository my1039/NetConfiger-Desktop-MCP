Unicode true
Name "NetConfiger Desktop MCP"
OutFile "..\dist\NetConfiger-Desktop-MCP-Setup-1.1.0-x64.exe"
InstallDir "$LOCALAPPDATA\Programs\NetConfiger Desktop MCP"
RequestExecutionLevel user
SetCompressor zlib
Icon "..\assets\netconfiger.ico"
UninstallIcon "..\assets\netconfiger.ico"
VIProductVersion "1.1.0.0"
VIAddVersionKey "ProductName" "NetConfiger Desktop MCP"
VIAddVersionKey "CompanyName" "NetConfiger"
VIAddVersionKey "FileDescription" "NetConfiger Desktop MCP Installer"
VIAddVersionKey "FileVersion" "1.1.0"
VIAddVersionKey "LegalCopyright" "NetConfiger"
!include "MUI2.nsh"
!define MUI_ABORTWARNING
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "SimpChinese"
Function .onInit
 InitPluginsDir
 SetOutPath "$PLUGINSDIR"
 File "register-task.ps1"
 nsExec::ExecToStack '"$SYSDIR\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File "$PLUGINSDIR\register-task.ps1" -Mode locate -InstallPath ""'
 Pop $0
 Pop $1
 StrCmp $0 "0" 0 done
 StrCmp $1 "" done
 StrCpy $INSTDIR $1
 done:
FunctionEnd
Section "NetConfiger Desktop MCP"
 SetShellVarContext current
 nsExec::ExecToStack '"$SYSDIR\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File "$PLUGINSDIR\register-task.ps1" -Mode check -InstallPath "$INSTDIR"'
 Pop $0
 Pop $1
 StrCmp $0 "0" install
 MessageBox MB_ICONSTOP "请先停止现有连接并完全退出管理界面。若已有旧版，请选择原安装目录。错误编号：$0" /SD IDOK
 SetErrorLevel 1
 Abort
 install:
 SetOutPath "$INSTDIR"
 File "..\build\NetConfiger-Desktop-MCP.exe"
 File "..\build\tunnel-client-runtime.exe"
 File "..\LICENSE"
 File "..\NOTICE"
 File "..\third-party\tunnel-client-runtime-v0.0.22-windows-amd64-licenses.txt"
 File "..\third-party\tunnel-client-runtime-v0.0.22-windows-amd64.spdx.json"
 File "..\third-party\dotnet-LICENSE.txt"
 File "..\third-party\dotnet-THIRD-PARTY-NOTICES.txt"
 File "..\third-party\MCP-SDK-LICENSE.txt"
 File "..\third-party\MCP-SDK-THIRD-PARTY-NOTICES.txt"
 File "..\third-party\native-nuget-notices.json"
 SetOutPath "$INSTDIR\managed-runtime"
 File "..\build\SupervisorHost.exe"
 File "..\build\native-engine\NetConfiger.Mcp.exe"
 File /oname=supervisor.ps1 "..\managed-runtime\supervisor.ps1"
 File "..\build\ApprovalPrompt.exe"
 File "register-task.ps1"
 SetOutPath "$INSTDIR"
 nsExec::ExecToStack '"$SYSDIR\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File "$INSTDIR\managed-runtime\register-task.ps1" -Mode install -InstallPath "$INSTDIR"'
 Pop $0
 Pop $1
 StrCmp $0 "0" registered
 MessageBox MB_ICONSTOP "后台任务注册失败。错误编号：$0。请勿启动客户端，检查后重新安装。" /SD IDOK
 SetErrorLevel 1
 Abort
 registered:
 WriteUninstaller "$INSTDIR\Uninstall.exe"
 WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\NetConfigerDesktopMCP" "DisplayName" "NetConfiger Desktop MCP"
 WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\NetConfigerDesktopMCP" "Publisher" "NetConfiger"
 WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\NetConfigerDesktopMCP" "URLInfoAbout" "https://netconfiger.com"
 WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\NetConfigerDesktopMCP" "DisplayVersion" "1.1.0-dev"
 WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\NetConfigerDesktopMCP" "DisplayIcon" "$INSTDIR\NetConfiger-Desktop-MCP.exe"
 WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\NetConfigerDesktopMCP" "InstallLocation" "$INSTDIR"
 WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\NetConfigerDesktopMCP" "UninstallString" '"$INSTDIR\Uninstall.exe"'
 CreateDirectory "$SMPROGRAMS\NetConfiger Desktop MCP"
 CreateShortcut "$SMPROGRAMS\NetConfiger Desktop MCP\NetConfiger Desktop MCP.lnk" "$INSTDIR\NetConfiger-Desktop-MCP.exe"
 CreateShortcut "$DESKTOP\NetConfiger Desktop MCP.lnk" "$INSTDIR\NetConfiger-Desktop-MCP.exe"
 WriteINIStr "$SMPROGRAMS\NetConfiger Desktop MCP\NetConfiger.url" "InternetShortcut" "URL" "https://netconfiger.com"
SectionEnd
Section "Uninstall"
 SetShellVarContext current
 nsExec::ExecToStack '"$SYSDIR\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File "$INSTDIR\managed-runtime\register-task.ps1" -Mode uninstall -InstallPath "$INSTDIR"'
 Pop $0
 Pop $1
 StrCmp $0 "0" remove
 MessageBox MB_ICONSTOP "请先停止连接并完全退出管理界面。错误编号：$0" /SD IDOK
 SetErrorLevel 1
 Abort
 remove:
 Delete "$DESKTOP\NetConfiger Desktop MCP.lnk"
 Delete "$SMPROGRAMS\NetConfiger Desktop MCP\NetConfiger Desktop MCP.lnk"
 Delete "$SMPROGRAMS\NetConfiger Desktop MCP\NetConfiger.url"
 RMDir "$SMPROGRAMS\NetConfiger Desktop MCP"
 DeleteRegKey HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\NetConfigerDesktopMCP"
 Delete "$INSTDIR\NetConfiger-Desktop-MCP.exe"
 Delete "$INSTDIR\LocalDesktopMCP.exe"
 Delete "$INSTDIR\tunnel-client-runtime.exe"
 Delete "$INSTDIR\node.exe"
 Delete "$INSTDIR\Node-LICENSE.txt"
 Delete "$INSTDIR\LICENSE"
 Delete "$INSTDIR\NOTICE"
 Delete "$INSTDIR\dotnet-LICENSE.txt"
 Delete "$INSTDIR\dotnet-THIRD-PARTY-NOTICES.txt"
 Delete "$INSTDIR\MCP-SDK-LICENSE.txt"
 Delete "$INSTDIR\MCP-SDK-THIRD-PARTY-NOTICES.txt"
 Delete "$INSTDIR\native-nuget-notices.json"
 Delete "$INSTDIR\package.json"
 Delete "$INSTDIR\package-lock.json"
 Delete "$INSTDIR\tunnel-client-runtime-v0.0.22-windows-amd64-licenses.txt"
 Delete "$INSTDIR\tunnel-client-runtime-v0.0.22-windows-amd64.spdx.json"
 RMDir /r "$INSTDIR\node_modules"
 Delete "$INSTDIR\managed-runtime\SupervisorHost.exe"
 Delete "$INSTDIR\managed-runtime\NetConfiger.Mcp.exe"
 Delete "$INSTDIR\managed-runtime\supervisor.ps1"
 Delete "$INSTDIR\managed-runtime\mcp-guard.mjs"
 Delete "$INSTDIR\managed-runtime\authorization-policy.mjs"
 Delete "$INSTDIR\managed-runtime\ApprovalPrompt.exe"
 Delete "$INSTDIR\managed-runtime\socks-bridge.mjs"
 Delete "$INSTDIR\managed-runtime\register-task.ps1"
 RMDir "$INSTDIR\managed-runtime"
 Delete "$INSTDIR\Uninstall.exe"
 RMDir "$INSTDIR"
SectionEnd
