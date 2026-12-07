; NWOPC Windows Installer Script (NSIS Modern UI 2)
; Default Language: English

!include "MUI2.nsh"

!ifndef APP_VERSION
  !define APP_VERSION "0.7.2"
!endif

!ifndef STAGING_DIR
  !define STAGING_DIR "src\obj\publish_staging"
!endif

!define APP_NAME "NWOPC"
!define APP_PUBLISHER "Ismail Lowkey"
!define APP_EXE "NWOPC.exe"
!define UNINSTALL_REG_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\${APP_NAME}"

Name "${APP_NAME} v${APP_VERSION}"
OutFile "publish\SetupNWOPC_v${APP_VERSION}_x86.exe"
InstallDir "$PROGRAMFILES\${APP_NAME}"
InstallDirRegKey HKLM "Software\${APP_NAME}" "Install_Dir"
RequestExecutionLevel admin
SetCompressor /SOLID lzma

; Icon for Installer & Uninstaller
!define MUI_ICON "src\picture\app.ico"
!define MUI_UNICON "src\picture\app.ico"
!define MUI_ABORTWARNING

; Installer Pages (English)
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_RUN "$INSTDIR\${APP_EXE}"
!define MUI_FINISHPAGE_RUN_TEXT "Launch ${APP_NAME}"
!insertmacro MUI_PAGE_FINISH

; Uninstaller Pages (English)
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_UNPAGE_FINISH

; Default Language: English
!insertmacro MUI_LANGUAGE "English"

; Version Info metadata on Setup EXE
VIProductVersion "${APP_VERSION}.0"
VIAddVersionKey /LANG=${LANG_ENGLISH} "ProductName" "${APP_NAME}"
VIAddVersionKey /LANG=${LANG_ENGLISH} "CompanyName" "${APP_PUBLISHER}"
VIAddVersionKey /LANG=${LANG_ENGLISH} "FileDescription" "${APP_NAME} Setup Installer"
VIAddVersionKey /LANG=${LANG_ENGLISH} "FileVersion" "${APP_VERSION}"
VIAddVersionKey /LANG=${LANG_ENGLISH} "ProductVersion" "${APP_VERSION}"
VIAddVersionKey /LANG=${LANG_ENGLISH} "LegalCopyright" "Copyright (c) ${APP_PUBLISHER}"

Section "Install ${APP_NAME}" SecMain
  SectionIn RO

  ; Stop NWOPCService cleanly if it is installed/running
  DetailPrint "Checking NWOPCService status..."
  nsExec::Exec 'cmd /c sc query NWOPCService'
  Pop $R1
  nsExec::Exec 'cmd /c sc query NWOPCService | findstr /I "RUNNING"'
  Pop $R0
  nsExec::ExecToLog 'sc stop NWOPCService'
  Sleep 1500

  ; Stop running instance before updating binaries
  DetailPrint "Stopping any running ${APP_NAME} process..."
  nsExec::ExecToLog 'taskkill /F /IM "${APP_EXE}"'
  Sleep 500

  SetOutPath "$INSTDIR"

  ; Copy application files ONLY - strictly exclude any SQLite database or data folder
  ; so existing user databases are never bundled or overwritten during updates
  File /r /x "data" /x "*.db" /x "*.sqlite" /x "*.sqlite3" /x "*.db-shm" /x "*.db-wal" "${STAGING_DIR}\*.*"

  ; Create writable data folder in install directory (without overwriting any existing db)
  CreateDirectory "$INSTDIR\data"
  nsExec::ExecToLog 'icacls "$INSTDIR\data" /grant *S-1-5-32-545:(OI)(CI)M /T'

  ; Save installation path
  WriteRegStr HKLM "Software\${APP_NAME}" "Install_Dir" "$INSTDIR"

  ; Write Uninstaller
  WriteUninstaller "$INSTDIR\Uninstall.exe"

  ; Register in Windows Add/Remove Programs
  WriteRegStr HKLM "${UNINSTALL_REG_KEY}" "DisplayName" "${APP_NAME}"
  WriteRegStr HKLM "${UNINSTALL_REG_KEY}" "DisplayVersion" "${APP_VERSION}"
  WriteRegStr HKLM "${UNINSTALL_REG_KEY}" "Publisher" "${APP_PUBLISHER}"
  WriteRegStr HKLM "${UNINSTALL_REG_KEY}" "DisplayIcon" "$INSTDIR\${APP_EXE}"
  WriteRegStr HKLM "${UNINSTALL_REG_KEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKLM "${UNINSTALL_REG_KEY}" "InstallLocation" "$INSTDIR"
  WriteRegDWORD HKLM "${UNINSTALL_REG_KEY}" "NoModify" 1
  WriteRegDWORD HKLM "${UNINSTALL_REG_KEY}" "NoRepair" 1

  ; Start Menu folder: NWOPC -> NWOPC & Uninstall NWOPC
  SetShellVarContext all
  CreateDirectory "$SMPROGRAMS\${APP_NAME}"
  CreateShortcut "$SMPROGRAMS\${APP_NAME}\${APP_NAME}.lnk" "$INSTDIR\${APP_EXE}" "" "$INSTDIR\${APP_EXE}" 0
  CreateShortcut "$SMPROGRAMS\${APP_NAME}\Uninstall ${APP_NAME}.lnk" "$INSTDIR\Uninstall.exe" "" "$INSTDIR\Uninstall.exe" 0

  ; Desktop Shortcut
  CreateShortcut "$DESKTOP\${APP_NAME}.lnk" "$INSTDIR\${APP_EXE}" "" "$INSTDIR\${APP_EXE}" 0

  ; Update NWOPCService binPath if service is installed, and restart if it was running
  IntCmp $R1 0 0 skip_svc_config skip_svc_config
    DetailPrint "Updating NWOPCService binary path..."
    nsExec::ExecToLog 'sc config NWOPCService binPath= "\"$INSTDIR\${APP_EXE}\" --service"'
  skip_svc_config:

  IntCmp $R0 0 0 skip_svc_restart skip_svc_restart
    DetailPrint "Restarting NWOPCService..."
    nsExec::ExecToLog 'sc start NWOPCService'
  skip_svc_restart:
SectionEnd

Section "Uninstall"
  ; Stop and remove Windows Service if installed
  DetailPrint "Stopping and removing NWOPCService..."
  nsExec::ExecToLog 'sc stop NWOPCService'
  Sleep 2000
  nsExec::ExecToLog 'sc delete NWOPCService'

  ; Stop all running NWOPC processes (GUI, tray, and isolated client windows)
  DetailPrint "Stopping any running ${APP_NAME} processes..."
  nsExec::ExecToLog 'taskkill /F /T /IM "${APP_EXE}"'
  Sleep 1000

  ; Clean up OPC DA COM registration from HKCU and HKLM (32-bit & 64-bit)
  DetailPrint "Cleaning up OPC DA COM registration..."
  DeleteRegKey HKCU "Software\Classes\NWOPC.DAServer"
  DeleteRegKey HKCU "Software\Classes\CLSID\{7E9C4B12-6A38-4D5F-A1E2-8C4F0B7D3E91}"
  DeleteRegKey HKCU "Software\Classes\AppID\{7E9C4B12-6A38-4D5F-A1E2-8C4F0B7D3E91}"
  DeleteRegKey HKCU "Software\Classes\AppID\${APP_EXE}"

  SetRegView 32
  DeleteRegKey HKLM "Software\Classes\NWOPC.DAServer"
  DeleteRegKey HKLM "Software\Classes\CLSID\{7E9C4B12-6A38-4D5F-A1E2-8C4F0B7D3E91}"
  DeleteRegKey HKLM "Software\Classes\AppID\{7E9C4B12-6A38-4D5F-A1E2-8C4F0B7D3E91}"
  DeleteRegKey HKLM "Software\Classes\AppID\${APP_EXE}"

  SetRegView 64
  DeleteRegKey HKLM "Software\Classes\NWOPC.DAServer"
  DeleteRegKey HKLM "Software\Classes\CLSID\{7E9C4B12-6A38-4D5F-A1E2-8C4F0B7D3E91}"
  DeleteRegKey HKLM "Software\Classes\AppID\{7E9C4B12-6A38-4D5F-A1E2-8C4F0B7D3E91}"
  DeleteRegKey HKLM "Software\Classes\AppID\${APP_EXE}"
  SetRegView lastused

  ; Remove Start Menu folder and Desktop shortcut
  SetShellVarContext all
  Delete "$SMPROGRAMS\${APP_NAME}\${APP_NAME}.lnk"
  Delete "$SMPROGRAMS\${APP_NAME}\Uninstall ${APP_NAME}.lnk"
  RMDir "$SMPROGRAMS\${APP_NAME}"
  Delete "$DESKTOP\${APP_NAME}.lnk"

  ; Remove application binaries (preserve user data folder and ProgramData backup)
  Delete "$INSTDIR\${APP_EXE}"
  Delete "$INSTDIR\*.dll"
  Delete "$INSTDIR\*.pdb"
  Delete "$INSTDIR\*.xml"
  Delete "$INSTDIR\*.config"
  Delete "$INSTDIR\*.json"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir /r "$INSTDIR\x86"
  RMDir /r "$INSTDIR\x64"
  RMDir "$INSTDIR"

  ; Remove Add/Remove Programs registry entries
  DeleteRegKey HKLM "${UNINSTALL_REG_KEY}"
  DeleteRegKey HKLM "Software\${APP_NAME}"
SectionEnd
