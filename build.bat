@echo off
rem Reopen in the classic console: Windows Terminal does not let a script change its font size
if not "%~1"=="run" (
  rem /k keeps the new window open if the script stops on an error
  start "Unified Mod Bar - Build" conhost.exe cmd.exe /k call "%~f0" run
  if not errorlevel 1 exit /b
)
title Unified Mod Bar - Build
cd /d "%~dp0"

rem ---- Larger font and window ----
powershell -NoProfile -Command "$s='[StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] public struct F{public uint cb;public uint n;public short x;public short y;public int fam;public int weight;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)]public string name;} [DllImport(\"kernel32.dll\")] public static extern IntPtr GetStdHandle(int h); [DllImport(\"kernel32.dll\",CharSet=CharSet.Unicode)] public static extern bool SetCurrentConsoleFontEx(IntPtr h,bool m,ref F f);'; Add-Type -MemberDefinition $s -Name C -Namespace W; $f=New-Object 'W.C+F'; $f.cb=[Runtime.InteropServices.Marshal]::SizeOf($f); $f.y=22; $f.fam=54; $f.weight=400; $f.name='Consolas'; $null=[W.C]::SetCurrentConsoleFontEx([W.C]::GetStdHandle(-11),$false,[ref]$f)" >nul 2>nul
mode con cols=100 lines=32
rem "mode" also cuts the history to the window height: make it long again so you can scroll up
powershell -NoProfile -Command "$u=$Host.UI.RawUI; $b=$u.BufferSize; $b.Height=5000; $u.BufferSize=$b" 2>nul

rem ---- Colours ----
for /f %%a in ('echo prompt $E^| cmd') do set "E=%%a"
set "CYAN=%E%[96m"
set "PINK=%E%[95m"
set "YELLOW=%E%[93m"
set "BLUE=%E%[94m"
set "GREEN=%E%[92m"
set "RED=%E%[91m"
set "WHITE=%E%[97m"

set "MOD_NAME=Unified Mod Bar"
set "BUILD=%~dp0Build"
set "MOD_OUT=%BUILD%\%MOD_NAME%"
set "SAVED=%~dp0gamedir.txt"
set "GAME_NAME=Citystate Metropolis"
set "GAME="

echo.
echo %CYAN%=== [1/4] Finding %GAME_NAME% ===%WHITE%

rem Folder chosen last time, then the default Steam folder
if exist "%SAVED%" for /f "usebackq delims=" %%a in ("%SAVED%") do call :try "%%a"
call :try "%ProgramFiles(x86)%\Steam\steamapps\common\%GAME_NAME%"

rem Then wherever Steam is installed, and its other libraries
set "STEAM="
for /f "tokens=2,*" %%a in ('reg query "HKCU\Software\Valve\Steam" /v SteamPath 2^>nul') do set "STEAM=%%b"
if not defined STEAM goto :searched
set "STEAM=%STEAM:/=\%"
call :try "%STEAM%\steamapps\common\%GAME_NAME%"
if exist "%STEAM%\steamapps\libraryfolders.vdf" for /f "usebackq tokens=1,*" %%a in ("%STEAM%\steamapps\libraryfolders.vdf") do if /i "%%~a"=="path" call :trylib "%%~b"

:searched
if defined GAME goto :found

:browse
echo %YELLOW%Game not found. Choose its folder in the window that opens...%WHITE%
set "PICK="
for /f "usebackq delims=" %%a in (`powershell -NoProfile -STA -Command "Add-Type -AssemblyName System.Windows.Forms; $d=New-Object System.Windows.Forms.FolderBrowserDialog; $d.Description='Select the Citystate Metropolis game folder'; $d.ShowNewFolderButton=$false; if($d.ShowDialog() -eq 'OK'){$d.SelectedPath}"`) do set "PICK=%%a"
if not defined PICK (
  echo %RED%No folder chosen. Build cancelled.%WHITE%
  goto :end
)
call :try "%PICK%"
if defined GAME goto :found
echo %RED%That folder does not contain the game.%WHITE%
goto :browse

:found
echo %GREEN%Found:%WHITE% "%GAME%"
>"%SAVED%" echo %GAME%

echo.
echo %PINK%=== [2/4] Checking the .NET SDK ===%WHITE%
where dotnet >nul 2>nul
if errorlevel 1 (
  echo %RED%.NET SDK not found. Install it from https://dotnet.microsoft.com/download%WHITE%
  goto :end
)
echo %GREEN%.NET SDK found.%WHITE%

echo.
echo %YELLOW%=== [3/4] Building %MOD_NAME% ===%WHITE%
if not exist "%MOD_OUT%" mkdir "%MOD_OUT%"
dotnet build "%MOD_NAME%.csproj" -c Release -p:Deploy=false "-p:GameDir=%GAME%" "-p:BaseOutputPath=%BUILD%/bin/" "-p:BaseIntermediateOutputPath=%BUILD%/obj/" "-p:MSBuildProjectExtensionsPath=%BUILD%/obj/"
if errorlevel 1 (
  echo.
  echo %RED%BUILD FAILED. Read the errors above.%WHITE%
  goto :end
)

echo.
echo %BLUE%=== [4/4] Copying the mod ===%WHITE%
set "DLL=%BUILD%\bin\Release\netstandard2.1\%MOD_NAME%.dll"
if not exist "%DLL%" (
  echo %RED%Built DLL not found:%WHITE% "%DLL%"
  goto :end
)
copy /y "%DLL%" "%MOD_OUT%\" >nul
if errorlevel 1 (
  echo %RED%Failed to copy the DLL to%WHITE% "%MOD_OUT%"
  goto :end
)
echo %GREEN%BUILD COMPLETE:%WHITE% "%MOD_OUT%\%MOD_NAME%.dll"

:end
echo.
pause
exit

:trylib
set "LIB=%~1"
set "LIB=%LIB:\\=\%"
call :try "%LIB%\steamapps\common\%GAME_NAME%"
exit /b

:try
if defined GAME exit /b
if exist "%~1\%GAME_NAME%_Data\Managed\Assembly-CSharp.dll" set "GAME=%~1"
exit /b