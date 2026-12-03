@echo off
rem keep the window open whatever happens
if not "%SPE_INNER%"=="1" (
    set "SPE_INNER=1"
    cmd /k ""%~f0""
    exit /b
)
rem ============================================================
rem  Simple Planet Editor (SPE) - build and install into KSP
rem  If KSP is not in the default Steam folder, edit KSPDIR below.
rem ============================================================
cd /d "%~dp0"
echo [SPE] build started > build_log.txt

echo [SPE] step 1: folder ok >> build_log.txt
set "KSPDIR=C:\Program Files (x86)\Steam\steamapps\common\Kerbal Space Program"

if not exist "%KSPDIR%\KSP_x64.exe" goto nokspdir

echo [SPE] step 2: KSP found >> build_log.txt
where dotnet >> build_log.txt 2>&1
if errorlevel 1 (
    echo [SPE] .NET SDK not found. Install it from https://dotnet.microsoft.com/download
    echo [SPE] dotnet not found >> build_log.txt
    pause
    exit /b 1
)

echo [SPE] step 3: dotnet found >> build_log.txt
dotnet --list-sdks >> build_log.txt 2>&1
echo [SPE] Building the mod, please wait...
dotnet build SimplePlanetEditor.csproj -c Release "-p:KSPDIR=%KSPDIR%" >> build_log.txt 2>&1
if errorlevel 1 goto failed

echo [SPE] Copying the mod into KSP\GameData...
xcopy "GameData\SimplePlanetEditor" "%KSPDIR%\GameData\SimplePlanetEditor\" /E /I /Y >nul
if errorlevel 1 goto copyfailed

echo [SPE] INSTALLED OK >> build_log.txt
echo.
echo [SPE] Done! You can start KSP now.
pause
exit /b 0

:failed
type build_log.txt
echo.
echo [SPE] BUILD FAILED. Tell Claude "done" - it will read build_log.txt.
echo [SPE] BUILD FAILED >> build_log.txt
pause
exit /b 1

:copyfailed
echo [SPE] Could not copy the mod into the KSP folder.
echo [SPE] COPY FAILED >> build_log.txt
pause
exit /b 1

:nokspdir
echo [SPE] KSP not found in the folder written in build.bat
echo [SPE] KSP not found >> build_log.txt
echo Open build.bat in Notepad and fix the KSPDIR path.
pause
exit /b 1
