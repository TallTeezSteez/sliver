@echo off
rem build.cmd            builds build\Sliver.new.exe and build\Layouts\*.exe
rem build.cmd install    also puts the new Sliver next to the one you use. A running Sliver 3.3 or later switches to it by itself.
rem Uses the C# compiler that comes with Windows. Nothing to install.
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" echo The C# compiler that comes with Windows is missing.& exit /b 1
set "OPT=/nologo /target:winexe /optimize+ /codepage:65001 /nowarn:108,219 /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll"
if not exist build\Layouts mkdir build\Layouts
"%CSC%" %OPT% /win32icon:assets\logo.ico /resource:assets\logo.ico,logo.ico /out:build\Sliver.new.exe src\Sliver.cs || exit /b 1
for %%f in (assets\layouts\*.ico) do "%CSC%" %OPT% "/win32icon:%%f" "/out:build\Layouts\%%~nf.exe" src\Layouts.cs || exit /b 1
echo Built build\Sliver.new.exe
if /i not "%~1"=="install" exit /b 0

if not defined SLIVER_DIR set "SLIVER_DIR=%USERPROFILE%\Developer\Tools\Sliver"
if not exist "%SLIVER_DIR%" mkdir "%SLIVER_DIR%"
copy /y build\Sliver.new.exe "%SLIVER_DIR%\Sliver.new.exe" >nul || exit /b 1
if not exist "%SLIVER_DIR%\Sliver.exe" start "" "%SLIVER_DIR%\Sliver.new.exe"
echo Put it in %SLIVER_DIR%
echo Sliver switches to it within a few seconds. If Sliver.new.exe is still there after that, double-click it.
