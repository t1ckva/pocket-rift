@echo off
chcp 65001 >nul
setlocal EnableExtensions
title Pocket Rift - установка на Quest

set "PKG=com.t1ckva.pocketrift"
set "APK=%~dp0PocketRift.apk"

echo.
echo ===============================================
echo   Pocket Rift - установка на Meta Quest
echo ===============================================
echo.

if not exist "%APK%" (
    echo [ОШИБКА] Рядом с этим файлом нет PocketRift.apk
    echo          Положите APK в ту же папку, что и install_on_quest.bat
    goto :fail
)

rem ---------- поиск adb ----------
set "ADB="
if exist "%~dp0platform-tools\adb.exe" set "ADB=%~dp0platform-tools\adb.exe"
if not defined ADB for %%I in (adb.exe) do if not "%%~$PATH:I"=="" set "ADB=%%~$PATH:I"
if not defined ADB if exist "%LOCALAPPDATA%\Android\Sdk\platform-tools\adb.exe" set "ADB=%LOCALAPPDATA%\Android\Sdk\platform-tools\adb.exe"
if not defined ADB if exist "%ProgramFiles%\Meta Quest Developer Hub\resources\bin\adb.exe" set "ADB=%ProgramFiles%\Meta Quest Developer Hub\resources\bin\adb.exe"
if not defined ADB if exist "%LOCALAPPDATA%\Programs\meta-quest-developer-hub\resources\bin\adb.exe" set "ADB=%LOCALAPPDATA%\Programs\meta-quest-developer-hub\resources\bin\adb.exe"
if not defined ADB for /d %%U in ("%ProgramFiles%\Unity\Hub\Editor\*") do if exist "%%~U\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools\adb.exe" set "ADB=%%~U\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools\adb.exe"

if not defined ADB (
    echo [ОШИБКА] Не найден adb.exe
    echo   1. Скачайте "SDK Platform-Tools for Windows":
    echo      https://developer.android.com/tools/releases/platform-tools
    echo   2. Распакуйте архив В ЭТУ ПАПКУ, чтобы получилось platform-tools\adb.exe
    echo   3. Запустите этот файл снова.
    echo   Либо установите APK через Meta Quest Developer Hub - см. инструкцию.
    goto :fail
)
echo adb: %ADB%
echo.

rem ---------- проверка очков ----------
"%ADB%" start-server >nul 2>&1
set "STATE="
for /f "skip=1 tokens=1,2" %%a in ('"%ADB%" devices') do (
    if "%%b"=="device" set "STATE=ok"
    if "%%b"=="unauthorized" if not defined STATE set "STATE=unauthorized"
)
if "%STATE%"=="unauthorized" (
    echo [!] Очки найдены, но не разрешили отладку.
    echo     Наденьте очки: в окне "Разрешить отладку по USB?" отметьте
    echo     "Всегда разрешать с этого компьютера" и нажмите "Разрешить".
    echo     Потом запустите этот файл снова.
    goto :fail
)
if not "%STATE%"=="ok" (
    echo [!] Очки не найдены. Проверьте:
    echo     - кабель USB-C передаёт данные (не только зарядка^)
    echo     - очки включены, режим разработчика включён
    echo     - в очках появилось окно "Разрешить отладку по USB?" - нажмите "Разрешить"
    goto :fail
)
echo Очки подключены.
echo.

rem ---------- установка ----------
echo Устанавливаю PocketRift.apk ... (может занять до минуты^)
"%ADB%" install -r -g "%APK%"
if errorlevel 1 (
    echo.
    echo [!] Установка не удалась. Если выше написано INSTALL_FAILED_UPDATE_INCOMPATIBLE,
    echo     на очках стоит версия с другой подписью. Удалите её: uninstall_from_quest.bat
    echo     и запустите установку снова.
    goto :fail
)

echo.
echo Запускаю игру на очках...
"%ADB%" shell monkey -p %PKG% 1 >nul 2>&1
echo.
echo ГОТОВО. Наденьте очки. Если игра не запустилась сама:
echo   Библиотека - фильтр "Неизвестные источники" - Pocket Rift
echo.
pause
exit /b 0

:fail
echo.
pause
exit /b 1
