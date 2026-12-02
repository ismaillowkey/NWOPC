@echo off
setlocal
cd /d "%~dp0"

:MENU
cls
echo =======================================================
echo   NWOPC Launcher, Publisher, and Installer Builder
echo =======================================================
echo.
echo   [1] Run NWOPC
echo   [2] Publish NWOPC (Release)
echo   [3] Create Windows Installer (NSIS)
echo   [0] Exit
echo.
set "CHOICE="
set /p "CHOICE=Select option [1/2/3/0]: "

if "%CHOICE%"=="1" goto :RUN_APP
if "%CHOICE%"=="2" goto :PUBLISH_APP
if "%CHOICE%"=="3" goto :CREATE_INSTALLER
if "%CHOICE%"=="0" goto :EXIT_CLEAN

echo.
echo [ERROR] Invalid selection "%CHOICE%". Please enter 1, 2, 3, or 0.
echo.
pause
goto :MENU

:RUN_APP
echo.
echo =======================================================
echo   Building and Running NWOPC (Run as Administrator)...
echo =======================================================
echo.
dotnet build src\NWOPC.csproj -c Debug
if %ERRORLEVEL% NEQ 0 goto :RUN_FAILED

set "DEBUG_EXE=%~dp0src\bin\Debug\net472\NWOPC.exe"
if not exist "%DEBUG_EXE%" goto :MISSING_EXE

echo.
echo [INFO] Launching NWOPC with Administrator privileges (UAC prompt)...
powershell -NoProfile -Command "Start-Process -FilePath '%DEBUG_EXE%' -Verb RunAs"
if %ERRORLEVEL% NEQ 0 goto :RUN_FAILED
echo.
echo [INFO] NWOPC launched successfully.
goto :END_OK

:PUBLISH_APP
echo.
echo =======================================================
echo   Publishing NWOPC (Release)...
echo   Output: publish\NWOPC
echo =======================================================
echo.
set "PUBLISH_DIR=publish\NWOPC"
if exist "%PUBLISH_DIR%" rmdir /s /q "%PUBLISH_DIR%"
if not exist "publish" mkdir "publish"

dotnet publish src\NWOPC.csproj -c Release -o "%PUBLISH_DIR%"
if %ERRORLEVEL% NEQ 0 goto :PUBLISH_FAILED

if not exist "%PUBLISH_DIR%\NWOPC.exe" goto :MISSING_EXE

:: Ensure no SQLite data files are left in publish output
if exist "%PUBLISH_DIR%\data" rmdir /s /q "%PUBLISH_DIR%\data"
del /q "%PUBLISH_DIR%\*.db" >nul 2>nul
del /q "%PUBLISH_DIR%\*.sqlite" >nul 2>nul
del /q "%PUBLISH_DIR%\*.sqlite3" >nul 2>nul

echo.
echo =======================================================
echo   [SUCCESS] NWOPC published successfully!
echo   Output Path: %~dp0%PUBLISH_DIR%\NWOPC.exe
echo =======================================================
goto :END_OK

:CREATE_INSTALLER
echo.
echo =======================================================
echo   NWOPC Windows Installer Builder (NSIS)
echo =======================================================
echo.

:: Read Version from csproj
set "APP_VERSION=0.4.2"
for /f "usebackq delims=" %%V in (`powershell -NoProfile -Command "[xml]$x = Get-Content 'src\NWOPC.csproj'; $x.Project.PropertyGroup.Version | Select-Object -First 1"`) do (
    set "APP_VERSION=%%V"
)

echo [INFO] Detected Version: %APP_VERSION%
echo.

set "STAGING_DIR=src\obj\publish_staging"
if exist "%STAGING_DIR%" rmdir /s /q "%STAGING_DIR%"
if not exist "publish" mkdir "publish"

echo [1/3] Publishing Release binaries to staging folder...
echo.
dotnet publish src\NWOPC.csproj -c Release -o "%STAGING_DIR%"
if %ERRORLEVEL% NEQ 0 goto :PUBLISH_FAILED

if not exist "%STAGING_DIR%\NWOPC.exe" goto :MISSING_EXE

:: Strictly remove any SQLite data folder or database files before NSIS packaging
if exist "%STAGING_DIR%\data" rmdir /s /q "%STAGING_DIR%\data"
del /q /s "%STAGING_DIR%\*.db" >nul 2>nul
del /q /s "%STAGING_DIR%\*.sqlite" >nul 2>nul
del /q /s "%STAGING_DIR%\*.sqlite3" >nul 2>nul
del /q /s "%STAGING_DIR%\*.db-shm" >nul 2>nul
del /q /s "%STAGING_DIR%\*.db-wal" >nul 2>nul

echo [2/3] Locating NSIS compiler (makensis)...
set "MAKENSIS="
if exist "C:\Program Files (x86)\NSIS\makensis.exe" set "MAKENSIS=C:\Program Files (x86)\NSIS\makensis.exe"
if exist "C:\Program Files\NSIS\makensis.exe" set "MAKENSIS=C:\Program Files\NSIS\makensis.exe"

if defined MAKENSIS goto :FOUND_NSIS
where makensis >nul 2>nul
if %ERRORLEVEL% EQU 0 set "MAKENSIS=makensis"

:FOUND_NSIS
if not defined MAKENSIS goto :MISSING_NSIS

echo [3/3] Compiling installer.nsi with NSIS...
echo.
"%MAKENSIS%" /DAPP_VERSION=%APP_VERSION% /DSTAGING_DIR="%STAGING_DIR%" installer.nsi
if %ERRORLEVEL% NEQ 0 goto :NSIS_FAILED

:: Clean up staging folder after successful compile
if exist "%STAGING_DIR%" rmdir /s /q "%STAGING_DIR%"

echo.
echo =======================================================
echo   [SUCCESS] NWOPC Installer Created Successfully!
echo   File: publish\SetupNWOPC_v%APP_VERSION%_x86.exe
echo =======================================================
goto :END_OK

:RUN_FAILED
echo.
echo =======================================================
echo   [ERROR] Failed to run NWOPC (exit code %ERRORLEVEL%).
echo =======================================================
goto :END_ERR

:PUBLISH_FAILED
echo.
echo =======================================================
echo   [ERROR] dotnet publish failed (exit code %ERRORLEVEL%).
echo =======================================================
goto :END_ERR

:MISSING_EXE
echo.
echo =======================================================
echo   [ERROR] NWOPC.exe was not found in output folder.
echo =======================================================
goto :END_ERR

:MISSING_NSIS
echo.
echo =======================================================
echo   [ERROR] NSIS (makensis.exe) was not found.
echo   Please install NSIS from https://nsis.sourceforge.io
echo =======================================================
goto :END_ERR

:NSIS_FAILED
echo.
echo =======================================================
echo   [ERROR] NSIS compilation failed (exit code %ERRORLEVEL%).
echo =======================================================
goto :END_ERR

:END_OK
echo.
pause
exit /b 0

:END_ERR
echo.
pause
exit /b 1

:EXIT_CLEAN
echo.
echo Exiting...
pause
exit /b 0
