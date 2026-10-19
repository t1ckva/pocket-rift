@echo off
chcp 65001 >nul
setlocal EnableExtensions
title Pocket Rift - удаление с Quest

set "PKG=com.t1ckva.pocketrift"

set "ADB="
if exist "%~dp0platform-tools\adb.exe" set "ADB=%~dp0platform-tools\adb.exe"
if not defined ADB for %%I in (adb.exe) do if not "%%~$PATH:I"=="" set "ADB=%%~$PATH:I"
if not defined ADB if exist "%ProgramFiles%\Meta Quest Developer Hub\resources\bin\adb.exe" set "ADB=%ProgramFiles%\Meta Quest Developer Hub\resources\bin\adb.exe"
if not defined ADB if exist "%LOCALAPPDATA%\Programs\meta-quest-developer-hub\resources\bin\adb.exe" set "ADB=%LOCALAPPDATA%\Programs\meta-quest-developer-hub\resources\bin\adb.exe"
if not defined ADB for /d %%U in ("%ProgramFiles%\Unity\Hub\Editor\*") do if exist "%%~U\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools\adb.exe" set "ADB=%%~U\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools\adb.exe"
if not defined ADB (
    echo [ОШИБКА] Не найден adb.exe - см. install_on_quest.bat / инструкцию.
    pause
    exit /b 1
)

echo Удаляю Pocket Rift (%PKG%) с подключённых очков...
"%ADB%" uninstall %PKG%
echo.
pause
